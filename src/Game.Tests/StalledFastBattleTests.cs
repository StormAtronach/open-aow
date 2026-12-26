using System.Globalization;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Xunit.Abstractions;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 635: a quick battle ends when no unit can change its outcome any more (deviations.md section 143).
/// The units are those of the installed game.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class StalledFastBattleTests(ITestOutputHelper output)
{
    // Far above the last round of every battle here. A battle without an end stops the test here.
    private const int RoundLimit = 1_100;

    private sealed record FoughtBattle(CombatResult Result, int Rounds, bool HasEnded, int DefenderHitPointsLost, int LoggedRounds, int WebCount);

    private sealed class Field : IDisposable
    {
        private readonly InvariantFlowTests.InstalledSession _session = new();
        private readonly MapField _attackerField;
        private readonly MapField _defenderField;

        public Field()
        {
            try
            {
                (_attackerField, _defenderField) = FindOpenPair();
                foreach (PlayerId player in new[] { PlayerId.Player1, PlayerId.Player2 })
                {
                    Map.Players.GetPlayers(player).Status = PlayerStatus.Playing;
                }

                Map.Players.SetDiplomaticRelation(PlayerId.Player1, otherPlayer: PlayerId.Player2, relation: DiplomaticRelation.War);
                Map.SynchronizeBegin();
            }
            catch
            {
                ConstructionUndo.Call(Dispose);
                throw;
            }
        }

        public StrategicMap Map => _session.Map;

        public void Dispose() => _session.Dispose();

        public Unit NewUnit(string name)
        {
            UnitResourceList resources = Map.GetEngine().GamePack.UnitResources;
            for (int i = 0; i < resources.Count; i++)
            {
                if (resources.GetUnitResource(i) is { } resource)
                {
                    Unit unit = new(null) { Holder = Map.GetEngine() };
                    unit.SetUnitResource(resource);
                    if (unit.GetName() == name)
                    {
                        return unit;
                    }
                }
            }

            throw new InvalidOperationException($"The game has no unit named {name}.");
        }

        // Rounds by hand, so a battle without an end stops at the limit.
        public FoughtBattle Fight(IReadOnlyList<Unit> attackers, IReadOnlyList<Unit> defenders, int seed, Action<FastBattle>? afterRound = null)
        {
            ArmyHexSprite attacker = Place(PlayerId.Player1, field: _attackerField, units: attackers);
            ArmyHexSprite defender = Place(PlayerId.Player2, field: _defenderField, units: defenders);
            int hitPoints = defenders.Sum(static unit => unit.GetHitPoints());
            FastBattle battle = (FastBattle)Map.CreateCombat(FastBattle.ClassId);
            _ = battle.Setup(
                1,
                attackerRelation: 0,
                attackerX: _attackerField.HexX,
                attackerY: _attackerField.HexY,
                attackerL: _attackerField.HexLevel,
                defenderPlayer: 2,
                defenderRelation: 0,
                x: _defenderField.HexX,
                y: _defenderField.HexY,
                L: _defenderField.HexLevel,
                logActions: true);
            battle.InitializeDefaultArmies(attacker.Army, _attackerField.HexX, _attackerField.HexY, L: _attackerField.HexLevel);
            battle.Initialize();
            battle.Activate();
            Map.GetEngine().Random.Seed = seed;
            while (!battle.Terminated && battle.Round < RoundLimit)
            {
                battle.ExecuteCombatRound();
                battle.CheckTerminate();
                afterRound?.Invoke(battle);
            }

            bool hasEnded = battle.Terminated;
            battle.UpdateStatus();
            int loggedRounds = battle.Logbook.Actions.Actions.Count(static action => action is Combat.Actions.NewCombatRoundCombatAction);
            int webCount = battle.Logbook.Actions.Actions.Count(static action => action is Combat.Actions.WebCombatAction);
            int hitPointsLeft = 0;
            for (int i = 0; i < battle.CombatData.GetCount(); i++)
            {
                if (battle.CombatData.GetObjects(i) is CombatUnit { Side: CombatSideIndex.Defender } unit && unit.GetEnabled())
                {
                    hitPointsLeft += unit.HitPoints;
                }
            }

            FoughtBattle fought = new(battle.CombatResult, Rounds: battle.Round, HasEnded: hasEnded, DefenderHitPointsLost: hitPoints - hitPointsLeft, LoggedRounds: loggedRounds, WebCount: webCount);
            battle.Deactivate();
            battle.Finalize();
            Map.DestroyCombat();
            _attackerField.GetArmyHexSprite()?.Dispose();
            _defenderField.GetArmyHexSprite()?.Dispose();
            return fought;
        }

        private ArmyHexSprite Place(PlayerId player, MapField field, IReadOnlyList<Unit> units)
        {
            ArmyHexSprite sprite = new(null) { Holder = Map.GetEngine() };
            sprite.Army.SetPlayer(player);
            foreach (Unit unit in units)
            {
                Assert.True(sprite.Army.AddUnit(unit));
                unit.SetMovePoints(unit.Moves);
            }

            sprite.SetOwnerWithoutNotify(field);
            _ = field.AddHexSprite(sprite, hexNumber: 0);
            field.UpdateMapField();
            return sprite;
        }

        // Two neighboring grass hexes with no army and no structure within two hexes.
        private (MapField Attacker, MapField Defender) FindOpenPair()
        {
            MapLevel level = Map.MapContainer.GetMapLevel(0);
            for (int y = 8; y < level.Height - 8; y++)
            {
                for (int x = 8; x < level.Width - 8; x++)
                {
                    bool isOpen = true;
                    for (int dy = -3; dy <= 3 && isOpen; dy++)
                    {
                        for (int dx = -3; dx <= 3 && isOpen; dx++)
                        {
                            MapField field = level.GetField(x + dx, y + dy);
                            isOpen = field.GetArmyHexSprite() is null && field.GetPlayer() is null && field.TryGetTerrain(out TerrainType terrain) && terrain == TerrainType.Grass;
                        }
                    }

                    if (isOpen)
                    {
                        return (level.GetField(x, y), level.GetField(x, y - 1));
                    }
                }
            }

            throw new InvalidOperationException("The map has no open pair.");
        }
    }

    // Each attacker holds a machine in every round and never strikes it, because the machines have many hit points
    // and a low resistance. The original webs on without end.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData("Spider Queen", "Battering Ram")]
    [InlineData("Black Spider", "Battering Ram")]
    public void ALoneHolderAgainstMachinesCannotInflictDamage(string attacker, string defender)
    {
        using Field field = new();
        for (int seed = 1; seed <= 5; seed++)
        {
            FoughtBattle fought = field.Fight([field.NewUnit(attacker)], defenders: [field.NewUnit(defender), field.NewUnit(defender), field.NewUnit(defender)], seed: seed);

            output.WriteLine(string.Create(CultureInfo.InvariantCulture, handler: $"seed {seed}: {fought}"));
            Assert.True(fought.HasEnded);
            Assert.Equal(CombatResult.CannotInflictDamage, fought.Result);
            Assert.Equal(0, fought.DefenderHitPointsLost);
            Assert.InRange(fought.Rounds, low: 1_000, high: 1_010);
        }
    }

    // Each player who sees the battle keeps the log, and a save writes it. Five rounds from each end of the rounds
    // that changed nothing stay, with one header for the others between them.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(1, 3)]
    [InlineData(2, 8)]
    public void TheLogOfAStalledBattleLeavesOutTheRoundsInTheMiddle(int queenCount, int ramCount)
    {
        using Field field = new();
        CombatLogbook? logbook = null;

        FoughtBattle fought = field.Fight(
            [.. Enumerable.Range(0, count: queenCount).Select(_ => field.NewUnit("Spider Queen"))],
            defenders: [.. Enumerable.Range(0, count: ramCount).Select(_ => field.NewUnit("Battering Ram"))],
            seed: 1,
            afterRound: battle =>
            {
                if (battle.Terminated)
                {
                    logbook = battle.Logbook;
                    _ = logbook.AddRef();
                }
            });

        Assert.NotNull(logbook);
        List<string> headers = [.. logbook.Actions.Actions.OfType<Combat.Actions.UpdateHeaderCombatAction>().Select(static action => action.Header)];
        int leftOut = headers.FindIndex(static header => header.Contains(" - ", comparisonType: StringComparison.Ordinal));
        string[] ends = headers[leftOut].Split([": ", " - "], options: StringSplitOptions.None);
        int first = int.Parse(ends[1], provider: CultureInfo.InvariantCulture);
        int last = int.Parse(ends[2], provider: CultureInfo.InvariantCulture);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, handler: $"{fought}, {logbook.Actions.Count} actions, {headers[leftOut]}"));
        // One header a round, so the line stands at the place of the first round that it names.
        Assert.Equal(first - 1, actual: leftOut);
        Assert.Equal(fought.Rounds - 5, actual: last);
        Assert.EndsWith($": {first - 1}", actualString: headers[leftOut - 1], comparisonType: StringComparison.Ordinal);
        Assert.EndsWith($": {last + 1}", actualString: headers[leftOut + 1], comparisonType: StringComparison.Ordinal);
        Assert.True(logbook.Actions.Count < 200, userMessage: $"The log holds {logbook.Actions.Count} actions.");

        using CombatViewer viewer = new(field.Map);
        viewer.Initialize(logbook);
        viewer.Play();
        bool showsTheLine = false;
        for (int step = 0; step < 100_000 && viewer.Position != viewer.EndPosition; step++)
        {
            viewer.Update();
            showsTheLine |= viewer.Combat.CombatData.Header == headers[leftOut];
        }

        Assert.Equal(viewer.EndPosition, actual: viewer.Position);
        Assert.True(showsTheLine);
        Assert.Equal(logbook.FinalData.GetCount(), actual: viewer.Combat.CombatData.GetCount());
        viewer.Finalize();
        _ = logbook.Release();
    }

    [InstalledManifestFact(playedSave: true)]
    public void TheEmulationKeepsTheBattleWithoutAnEnd()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        using Field field = new();

        FoughtBattle fought = field.Fight(
            [field.NewUnit("Spider Queen")],
            defenders: [.. Enumerable.Range(0, count: 3).Select(_ => field.NewUnit("Battering Ram"))],
            seed: 1);

        Assert.False(fought.HasEnded);
        Assert.Equal(RoundLimit, actual: fought.Rounds);
    }

    // The queens strike only when no free ram is worth more than a hit. Runs of more than 100 rounds without a hit
    // occur with three queens, and the queens win.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(2, 5)]
    [InlineData(3, 7)]
    public void HoldersWinAgainstMoreMachinesThanTheyHold(int queenCount, int ramCount)
    {
        using Field field = new();
        for (int index = 1; index <= 40; index++)
        {
            Unit damaged = field.NewUnit("Battering Ram");
            damaged.SetHitPoints((sbyte)(damaged.GetHitPoints() - 2));
            // The multiplier spreads the seeds, so the battles share no stretch of the random stream.
            int seed = unchecked((int)((uint)index * 2_654_435_761u));

            FoughtBattle fought = field.Fight(
                [.. Enumerable.Range(0, count: queenCount).Select(_ => field.NewUnit("Spider Queen"))],
                defenders: [damaged, .. Enumerable.Range(0, count: ramCount - 1).Select(_ => field.NewUnit("Battering Ram"))],
                seed: seed);

            output.WriteLine(string.Create(CultureInfo.InvariantCulture, handler: $"battle {index}: {fought}"));
            Assert.True(fought.HasEnded);
            Assert.Equal(fought.Rounds, actual: fought.LoggedRounds);
            Assert.Equal(CombatResult.Victory, fought.Result);
        }
    }

    // The ram that lost four hit points is the least worthwhile one to web. While the other two are held the queen
    // strikes them, so she wins in the end. The rounds between her strikes are more than four.
    [InstalledManifestFact(playedSave: true)]
    public void AHolderWithADamagedMachineInFrontWins()
    {
        using Field field = new();
        for (int seed = 1; seed <= 20; seed++)
        {
            Unit damaged = field.NewUnit("Battering Ram");
            damaged.SetHitPoints((sbyte)(damaged.GetHitPoints() - 4));

            FoughtBattle fought = field.Fight([field.NewUnit("Spider Queen")], defenders: [damaged, field.NewUnit("Battering Ram"), field.NewUnit("Battering Ram")], seed: seed);

            output.WriteLine(string.Create(CultureInfo.InvariantCulture, handler: $"seed {seed}: {fought}"));
            Assert.True(fought.HasEnded);
            Assert.Equal(CombatResult.Victory, fought.Result);
        }
    }

    // A held swordsman gets free sooner or later and strikes, so this battle has an outcome.
    [InstalledManifestFact(playedSave: true)]
    public void AHolderAgainstUnitsThatFightBackIsDecided()
    {
        using Field field = new();
        for (int seed = 1; seed <= 20; seed++)
        {
            FoughtBattle fought = field.Fight([field.NewUnit("Spider Queen")], defenders: [field.NewUnit("Human Swordsman"), field.NewUnit("Human Swordsman"), field.NewUnit("Human Swordsman")], seed: seed);

            output.WriteLine(string.Create(CultureInfo.InvariantCulture, handler: $"seed {seed}: {fought}"));
            Assert.True(fought.HasEnded);
            Assert.True(fought.Result is CombatResult.Victory or CombatResult.Defeat, userMessage: fought.ToString());
        }
    }

    // Two units that hit with the least chance of 10%. Rounds without a hit follow each other, and the battle
    // goes on, because every strike can still hit.
    [InstalledManifestFact(playedSave: true)]
    public void ABattleOfRareHitsIsDecidedAfterMoreThanFourRoundsWithoutAHit()
    {
        using Field field = new();
        int longestQuiet = 0;
        for (int seed = 1; seed <= 20; seed++)
        {
            int quiet = 0;
            int hitPoints = 0;
            FoughtBattle fought = field.Fight([field.NewUnit("Leprechaun")], defenders: [field.NewUnit("Leprechaun")], seed: seed, afterRound: battle =>
            {
                int left = 0;
                for (int i = 0; i < battle.CombatData.GetCount(); i++)
                {
                    left += battle.CombatData.GetObjects(i).HitPoints;
                }

                quiet = left == hitPoints ? quiet + 1 : 0;
                hitPoints = left;
                longestQuiet = Math.Max(longestQuiet, val2: quiet);
            });

            Assert.True(fought.HasEnded);
            Assert.True(fought.Result is CombatResult.Victory or CombatResult.Defeat, userMessage: fought.ToString());
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, handler: $"longest run of rounds without a hit: {longestQuiet}"));
        Assert.True(longestQuiet > 4, userMessage: "No battle had more than four rounds without a hit.");
    }
}
