using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 657: whole tactical battles in which the battle AI fails in one of its steps, and the hex from which a
/// hero looks for cover (deviations.md sections 150 and 151).
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class BattleAIFailureTests(ITestOutputHelper output)
{
    // Makes the first computer turn of a battle fail in one step, every time that step runs.
    private sealed class FailingTurn
    {
        private bool _isOver;

        public int FailureCount { get; private set; }

        // The combat player whose turn failed, and whether another player had a turn after it.
        public int? FailedPlayer { get; private set; }

        public bool HasNextPlayer { get; private set; }

        public BattleAI.AIStatus? StatusAfterFailure { get; private set; }

        public required int Step { get; init; }

        // Puts the failure into the state of the AI. It answers false when it is there already.
        public required Func<BattleAI, bool> Plant { get; init; }

        public void BeforeFrame(CombatMap combat)
        {
            BattleAI ai = combat.AI;
            if (FailedPlayer is { } player)
            {
                StatusAfterFailure ??= ai.Status;
                _isOver |= ai.Status != BattleAI.AIStatus.Busy || Step == 5;
                HasNextPlayer |= combat.CurrentCombatPlayer != player;
            }

            if (_isOver || !combat.EndTurnPending || !combat.GetEngine().StrategicMap.TokenManager.PlayerReady(combat.CurrentPlayer) || Field<int>(ai, name: "_currentMove") != Step || (Step != 0 && ai.Status != BattleAI.AIStatus.Busy))
            {
                return;
            }

            if (Plant(ai))
            {
                FailureCount++;
                FailedPlayer = combat.CurrentCombatPlayer;
            }

            // The unchanged port runs the same step again on every frame.
            Assert.True(FailureCount < 5, userMessage: $"The failed turn did not end: step {Step}, status {ai.Status}.");
        }
    }

    [InstalledManifestTheory(playedSave: true)]
    [InlineData(1, "Error during Create Move List")]
    [InlineData(2, "Error during Create WallCrush List")]
    [InlineData(3, "Error during Build Group Bonuses")]
    [InlineData(4, "Error during Add Group Bonuses")]
    public void AFailedPlanEndsTheTurnOnceAndTheBattleGoesOnToItsEnd(int step, string message)
    {
        FailingTurn turn = new()
        {
            Step = step,
            Plant = ai =>
            {
                // A missing unit or move fails at its first read.
                System.Collections.IList list = Field<System.Collections.IList>(ai, name: step < 3 ? "_units" : "_moves");
                list.Insert(0, value: null);
                return true;
            },
        };

        PlayFailedPlan(turn, message, beforeAttack: null);
    }

    // The debug message of the first step throws. A checked overflow takes the same end as any other failure.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void AFailedUnitListEndsTheTurnOnceAndTheBattleGoesOnToItsEnd(bool isOverflow)
    {
        bool isPlanted = false;
        FailingTurn turn = new()
        {
            Step = 0,
            Plant = _ => isPlanted = true,
        };

        PlayFailedPlan(turn, message: "Error during Create Unit List", beforeAttack: siege => siege.Map.GetEngine().DebugMessageWritten += (_, e) =>
        {
            if (isPlanted && e.Info.Text.StartsWith("AI found", comparisonType: StringComparison.Ordinal))
            {
                isPlanted = false;
                _ = isOverflow ? TacticalArithmetic.Multiply(int.MaxValue, right: 2, procedure: "TCAI.EvalBattle") : throw new InvalidOperationException("planted");
            }
        });
    }

    private void PlayFailedPlan(FailingTurn turn, string message, Action<SiegeBattleTests.Siege>? beforeAttack)
    {
        (SiegeBattleTests.SiegeOutcome outcome, List<DialogRequest> dialogs, List<TokenEventFailureTests.ErrorList.Entry> entries) = Play(turn.BeforeFrame, beforeAttack);
        output.WriteLine($"{outcome}, dialogs {dialogs.Count}, log entries {entries.Count}");

        Assert.Equal(1, actual: turn.FailureCount);
        Assert.Equal(BattleAI.AIStatus.Done, actual: turn.StatusAfterFailure);
        Assert.True(turn.HasNextPlayer, userMessage: "No other player had a turn after the failed one.");
        AssertOneReport(dialogs, entries, message);
        AssertPlayedToTheEnd(outcome);
    }

    // Two moves that fail stand before the good ones. Both are dropped with one message, and the turn goes on.
    // The move that goes off the map throws inside the path search, and the search of the good move still runs
    // (deviations.md section 154).
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(BattleAIMoveType.Touch)]
    [InlineData(BattleAIMoveType.Move)]
    public void AFailedMoveIsDroppedAndTheNextOneRuns(BattleAIMoveType moveType)
    {
        FailingTurn turn = new()
        {
            Step = 5,
            Plant = ai =>
            {
                List<BattleAIMove> moves = Field<List<BattleAIMove>>(ai, name: "_moves");
                Assert.NotEmpty(moves);
                BattleAIMove failing = FailingMove(moveType, unit: moves[0].UnitHexSprite);
                moves.InsertRange(0, collection: [failing, failing]);
                return true;
            },
        };

        (SiegeBattleTests.SiegeOutcome outcome, List<DialogRequest> dialogs, List<TokenEventFailureTests.ErrorList.Entry> entries) = Play(turn.BeforeFrame, beforeAttack: null);
        output.WriteLine($"{outcome}, dialogs {dialogs.Count}, log entries {entries.Count}");

        Assert.Equal(1, actual: turn.FailureCount);
        // The good move ran, so the AI plans the rest of the same turn.
        Assert.Equal(BattleAI.AIStatus.Busy, actual: turn.StatusAfterFailure);
        AssertOneReport(dialogs, entries, message: "Error during Pick Move");
        _ = Assert.Single(entries, static entry => entry.Level == LogLevel.Debug && entry.EventId == 35_522 && entry.Message == "Error during Pick Move");
        AssertPlayedToTheEnd(outcome);
    }

    // In round 1 the attacker keeps its units together and cuts the move points of a unit before the path search.
    [InstalledManifestFact(playedSave: true)]
    public void AMoveThatFailsBeforeItsEventKeepsTheMovePointsOfItsUnit()
    {
        TacticalBattleUnit? unit = null;
        int movePointsBefore = 0;
        int? movePointsAfter = null;
        FailingTurn turn = new()
        {
            Step = 5,
            Plant = ai =>
            {
                List<BattleAIMove> moves = Field<List<BattleAIMove>>(ai, name: "_moves");
                if (moves.Count == 0 || Field<CombatSideIndex>(ai, name: "_side") != CombatSideIndex.Attacker)
                {
                    return false;
                }

                BattleAIMove failing = FailingMove(BattleAIMoveType.Move, unit: moves[0].UnitHexSprite);
                moves.Clear();
                moves.Add(failing);
                unit = failing.UnitHexSprite.Unit;
                movePointsBefore = unit.MovePoints;
                Assert.Equal(1, actual: ai.Creator.GetEngine().CombatMap.Round);
                Assert.True(movePointsBefore > 1);
                MemberNames.Field(typeof(BattleAI), name: "_minMoves")!.SetValue(ai, value: 1);
                return true;
            },
        };

        (SiegeBattleTests.SiegeOutcome outcome, List<DialogRequest> dialogs, List<TokenEventFailureTests.ErrorList.Entry> entries) = Play(
            combat =>
            {
                movePointsAfter ??= unit?.MovePoints;
                turn.BeforeFrame(combat);
            },
            beforeAttack: null);
        output.WriteLine($"{outcome}, move points {movePointsBefore}, then {movePointsAfter}");

        Assert.Equal(1, actual: turn.FailureCount);
        Assert.Equal(movePointsBefore, actual: movePointsAfter);
        AssertOneReport(dialogs, entries, message: "Error during Pick Move");
        AssertPlayedToTheEnd(outcome);
    }

    // A touch with an ability that is not there, or a way to a hex off the map.
    private static BattleAIMove FailingMove(BattleAIMoveType moveType, TacticalBattleUnitHexSprite unit)
        => new() { MoveType = moveType, Ability = AbilityId.FromInt32(10_000), UnitHexSprite = unit, X = -5, Y = -5 };

    // The camera fails after the move sent its event. No second move starts beside that event.
    [InstalledManifestFact(playedSave: true)]
    public void AFailureAfterTheMoveWasSentLeavesTheRestOfTheTurnAlone()
    {
        bool hasFailed = false;
        FailingTurn turn = new()
        {
            Step = 5,
            Plant = ai =>
            {
                CombatMap combat = ai.Creator.GetEngine().CombatMap;
                Assert.NotEmpty(Field<List<BattleAIMove>>(ai, name: "_moves"));
                // The camera follows the units of the seated player.
                MemberNames.Field(typeof(CombatMap), name: "SeatedCombatPlayer")!.SetValue(combat, value: combat.CurrentCombatPlayer);
                combat.SetCenterViewHandler((_, _, _) =>
                {
                    combat.SetCenterViewHandler(null);
                    hasFailed = true;
                    Assert.False(combat.GetEngine().StrategicMap.TokenManager.PlayerReady(combat.CurrentPlayer));
                    throw new InvalidOperationException("planted");
                });
                return true;
            },
        };

        (SiegeBattleTests.SiegeOutcome outcome, List<DialogRequest> dialogs, List<TokenEventFailureTests.ErrorList.Entry> entries) = Play(turn.BeforeFrame, beforeAttack: null);
        output.WriteLine($"{outcome}, dialogs {dialogs.Count}, log entries {entries.Count}");

        Assert.True(hasFailed);
        Assert.Equal(BattleAI.AIStatus.Busy, actual: turn.StatusAfterFailure);
        AssertOneReport(dialogs, entries, message: "Error during Pick Move");
        AssertPlayedToTheEnd(outcome);
    }

    // Section 151. The hero stands alone and a friend stands where it is safer. The hero goes to the last hex of
    // its path before the friend. The original starts that path at (X, X).
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void AHeroLooksForCoverFromItsOwnHex(bool emulatesOriginalBugs)
    {
        using SiegeBattleTests.Siege siege = new() { BeforeFrame = combat => MeasureCover(combat, emulatesOriginalBugs) };
        Hero hero = siege.SpellOnlyHero();
        Unit friend = siege.NewUnit(SiegeBattleTests.IsMeleeOnly, preference: SiegeBattleTests.StrongestFirst);
        Unit defender = siege.NewUnit(SiegeBattleTests.IsMeleeOnly, preference: SiegeBattleTests.WeakestFirst);

        CoverMeasured measured = Assert.Throws<CoverMeasured>(() => siege.Attack([hero, friend], defender, melee: friend, shooter: null));
        output.WriteLine(measured.Message);

        Assert.NotEqual(measured.FromOwnHex, measured.FromOriginalHex);
        Assert.Equal(emulatesOriginalBugs ? measured.FromOriginalHex : measured.FromOwnHex, actual: measured.Chosen);
    }

    private sealed class CoverMeasured((int X, int Y) fromOwnHex, (int X, int Y)? fromOriginalHex, (int X, int Y)? chosen)
        : Exception($"From the own hex {fromOwnHex}, from (X, X) {fromOriginalHex}, chosen {chosen}.")
    {
        public (int X, int Y)? FromOwnHex { get; } = fromOwnHex;

        public (int X, int Y)? FromOriginalHex { get; } = fromOriginalHex;

        public (int X, int Y)? Chosen { get; } = chosen;
    }

    // Moves the friend to a hex where the two starts give different answers, runs step 4 and ends the battle.
    private static void MeasureCover(CombatMap combat, bool emulatesOriginalBugs)
    {
        BattleAI ai = combat.AI;
        List<TacticalBattleUnit> units = Field<List<TacticalBattleUnit>>(ai, name: "_units");
        if (ai.Status != BattleAI.AIStatus.Busy || Field<int>(ai, name: "_currentMove") != 4 || units.Find(static unit => unit.Troop is Hero) is not { } hero)
        {
            return;
        }

        TacticalBattleUnit friend = Assert.Single(units, unit => unit != hero);
        TacticalBattleUnitHexSprite heroSprite = hero.UnitHexSprite;
        MapLevel level = combat.MapContainer.MapLevels[0];
        for (int x = 8; x < 50; x++)
        {
            for (int y = 8; y < 50; y++)
            {
                if (level.GetField(x, y).GetPlayer() is not null || HexGeometry.DeltaHexToRadius(x, y, heroSprite.HexX, heroSprite.HexY) is < 4 or > 12)
                {
                    continue;
                }

                friend.UnitHexSprite.SetOwner(level.GetField(x, y));
                (int X, int Y)? fromOriginalHex = CoverHex(combat, hero, sourceY: heroSprite.HexX, friend);
                if (CoverHex(combat, hero, sourceY: heroSprite.HexY, friend) is not { } fromOwnHex || fromOriginalHex is null || fromOriginalHex == fromOwnHex)
                {
                    continue;
                }

                // Without enemies the hex of the friend is the safer one.
                Field<List<TacticalBattleUnit>>(ai, name: "_enemies").Clear();
                List<BattleAIMove> moves = Field<List<BattleAIMove>>(ai, name: "_moves");
                moves.Clear();
                MemberNames.Field(typeof(BattleAI), name: "_heroMoves")!.SetValue(ai, value: 0);
                friend.AddTarget(hero, combatValue: 0, wallCombatValue: 0, damageValue: 10);
                using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
                ai.ContinueTurn();
                BattleAIMove? cover = moves.Find(move => move.UnitHexSprite == heroSprite && move.Value < 100_000_000);
                throw new CoverMeasured(fromOwnHex, fromOriginalHex, chosen: cover is null ? null : (cover.X, cover.Y));
            }
        }

        Assert.Fail("No hex for the friend tells the two starts apart.");
    }

    // The last hex before the friend on the hero's path from the given row, as step 4 finds it.
    private static (int X, int Y)? CoverHex(CombatMap combat, TacticalBattleUnit hero, int sourceY, TacticalBattleUnit friend)
    {
        CombatMoveControlSettings settings = new(null) { Holder = combat.GetEngine() };
        try
        {
            settings.SetSourcePosition(hero.UnitHexSprite.HexX, sourceY, level: 0);
            settings.SetDestinationPosition(friend.UnitHexSprite.HexX, friend.UnitHexSprite.HexY, level: 0);
            settings.ArmyHexSprite = hero.UnitHexSprite;
            settings.MoveFlags = CombatMoveModes.Melee | CombatMoveModes.Move | CombatMoveModes.Wall;
            hero.Troop.CreateMovePointTable(out MovePointTable table);
            settings.MovePointTable = table;
            settings.Player = hero.GetPlayer();
            combat.MoveControl.ProcessMove(settings);
            return settings.Path.Count > 2 ? (settings.Path[1].Location.X, settings.Path[1].Location.Y) : null;
        }
        finally
        {
            _ = settings.Release();
        }
    }

    // A shooter attacks a weak defender behind a wall, and the battle AI plays both sides.
    private static (SiegeBattleTests.SiegeOutcome Outcome, List<DialogRequest> Dialogs, List<TokenEventFailureTests.ErrorList.Entry> Entries) Play(Action<CombatMap> beforeFrame, Action<SiegeBattleTests.Siege>? beforeAttack)
    {
        using SiegeBattleTests.Siege siege = new() { BeforeFrame = beforeFrame };
        beforeAttack?.Invoke(siege);
        Unit shooter = siege.NewUnit(SiegeBattleTests.IsShooter, preference: SiegeBattleTests.StrongestFirst);
        Unit defender = siege.NewUnit(SiegeBattleTests.IsMeleeOnly, preference: SiegeBattleTests.WeakestFirst);
        TokenEventFailureTests.RecordingDialogs dialogs = new();
        TokenEventFailureTests.ErrorList errors = new(minimum: LogLevel.Debug);
        IDialogService? previous = RtlHost.Dialogs;
        RtlHost.Dialogs = dialogs;
        try
        {
            using ILoggerFactory factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(errors));
            using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);
            SiegeBattleTests.SiegeOutcome outcome = siege.Attack([shooter], defender, melee: null, shooter: shooter);
            return (outcome, dialogs.Requests, errors.Entries);
        }
        finally
        {
            RtlHost.Dialogs = previous;
        }
    }

    private static void AssertOneReport(List<DialogRequest> dialogs, List<TokenEventFailureTests.ErrorList.Entry> entries, string message)
    {
        DialogRequest dialog = Assert.Single(dialogs);
        Assert.Equal(message, actual: dialog.Text);
        Assert.Equal("Error - TCAI", actual: dialog.Caption);
        TokenEventFailureTests.ErrorList.Entry entry = Assert.Single(entries, static entry => entry.Level >= LogLevel.Warning);
        Assert.Equal(LogLevel.Error, actual: entry.Level);
        Assert.Equal(35_521, actual: entry.EventId);
        Assert.Equal(message, actual: entry.Message);
        Assert.NotNull(entry.Error);
    }

    private static void AssertPlayedToTheEnd(SiegeBattleTests.SiegeOutcome outcome)
    {
        Assert.True(outcome.Frames < SiegeBattleTests.FrameLimit, userMessage: $"The battle did not end: {outcome}.");
        Assert.NotEqual(CombatResult.Busy, actual: outcome.Result);
        Assert.True(outcome.DefenderHitPointsLost > 0, userMessage: $"The shooter never hit the defender: {outcome}.");
    }

    private static T Field<T>(object target, string name) => (T)MemberNames.Field(target.GetType(), name: name)!.GetValue(target)!;
}
