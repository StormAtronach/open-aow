using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Invariants;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Microsoft.Extensions.Logging;
using NetworkWorld = Aow.Game.Tests.NetworkTroopHoldTests.NetworkWorld;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 624, docs/specs/deviations.md section 213: a battle that fails with an exception leaves the map, and the next
/// battle starts. The failure here is the first question of a stage. <see cref="FailedBattleEnd685Tests"/> has the others.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class FailedBattle624Tests
{
    [Theory]
    [InlineData(BattleStage.Setup, true)]
    [InlineData(BattleStage.Setup, false)]
    [InlineData(BattleStage.Fight, true)]
    [InlineData(BattleStage.Fight, false)]
    [InlineData(BattleStage.End, true)]
    [InlineData(BattleStage.End, false)]
    public void ABattleThatFailsAtTheFirstQuestionOfAStageLeavesTheMap(BattleStage stage, bool isAttackerFailing)
    {
        using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1, currentPlayer: PlayerId.Player1);
        StrategicMap map = world.Map;
        FailingUnit unit = SetupArmies(world, stage: stage, isAttackerFailing: isAttackerFailing);
        Army attacker = world.Field(2, 2).GetArmyHexSprite()!.Army;
        Army defender = world.Field(3, 2).GetArmyHexSprite()!.Army;
        // The armies cannot harm each other, so both are there after each battle.
        int logCount = map.Players[PlayerId.Player1].EventLogbook.GetCount();

        Attack(world);

        Assert.True(unit.HasFailed);
        AssertArmiesStand(world, attacker, defender);

        Attack(world);

        Assert.Equal(logCount + 1, map.Players[PlayerId.Player1].EventLogbook.GetCount());
        AssertArmiesStand(world, attacker, defender);
    }

    // The stop of the attacker fails too. The log names the failure of the battle, and the next battle starts.
    [Fact]
    public void TheFailureOfTheBattleReachesTheLogWhenTheStopFailsToo()
    {
        using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1, currentPlayer: PlayerId.Player1);
        FailingUnit unit = SetupArmies(world, stage: BattleStage.Fight, isAttackerFailing: true);
        TokenEventFailureTests.ErrorList errors = new(minimum: LogLevel.Debug);
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(errors));
        using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);

        Attack(world, move: new FailingStop(null) { Holder = EngineFixture.Engine });

        Assert.True(unit.HasFailed);
        Assert.Equal("The unit failed in the stage Fight.", actual: ReportedFailure(errors));
        Assert.Contains(errors.Entries, static entry => entry.Error?.Message == FailingStop.Failure);
        Assert.Null(world.Map.Combat);
    }

    /// <summary>The message of the exception that the token executor logs for the event.</summary>
    internal static string? ReportedFailure(TokenEventFailureTests.ErrorList errors)
        => Assert.Single(errors.Entries, static entry => entry.Message.StartsWith("Exception occured during", comparisonType: StringComparison.Ordinal)).Error?.Message;

    private static FailingUnit SetupArmies(NetworkWorld world, BattleStage stage, bool isAttackerFailing)
    {
        StrategicMap map = world.Map;
        map.VictoryMode = 2;
        map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);
        (Army attacker, Unit attackingUnit) = world.PlaceArmy(x: 2, y: 2, player: PlayerId.Player1);
        (Army defender, _) = world.PlaceArmy(x: 3, y: 2, player: PlayerId.Player2);
        Army failing = isAttackerFailing ? attacker : defender;
        FailingUnit unit = new(map, stage) { Holder = EngineFixture.Engine, UnitResource = attackingUnit.UnitResource, Player = failing.Player, UnitId = 9_000, MoraleValue = 50 };
        unit.SetHitPoints(16);
        unit.SetMovePoints(40);
        world.Join(failing, troop: unit);
        return unit;
    }

    private static void AssertArmiesStand(NetworkWorld world, Army attacker, Army defender)
    {
        Assert.Null(world.Map.Combat);
        Assert.Same(attacker, world.Field(2, 2).GetArmyHexSprite()?.Army);
        Assert.Same(defender, world.Field(3, 2).GetArmyHexSprite()?.Army);
        Assert.False(attacker.Mode.Contains(ArmyModes.Moving));
        Assert.Equal(-1, world.Field(2, 2).GetArmyHexSprite()!.GetMoveStatus());
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    private static void Attack(NetworkWorld world) => Attack(world, move: new ArmyCombatMoveTokenEvent(null) { Holder = EngineFixture.Engine });

    private static void Attack(NetworkWorld world, ArmyCombatMoveTokenEvent move)
    {
        MovePath path = [];
        _ = path.AddMapCoordinate(3, 2, mapLevel: 0);
        _ = path.AddMapCoordinate(2, 2, mapLevel: 0);
        Assert.True(move.Setup(world.Field(2, 2).GetArmyHexSprite()!, selection: 0xFF, path: path, mode: ArmyMoveModes.None));
        MemberNames.Field(typeof(ArmyCombatMoveTokenEvent), name: "_combatType")!.SetValue(move, value: CombatType.Fast);
        ExecuteResult result = ExecuteResult.Retry;
        for (int step = 0; step < 200 && result == ExecuteResult.Retry; step++)
        {
            result = world.Map.TokenManager.TokenExecutor.ExecuteTokenEvent(move);
        }

        Assert.NotEqual(ExecuteResult.Retry, result);
        _ = move.Release();
    }

    /// <summary>
    /// <see cref="End"/> is the first question after the fight. <see cref="FailedBattleEnd685Tests"/> has the later ones
    /// (deviations.md section 260).
    /// </summary>
    public enum BattleStage
    {
        Setup, Fight, End
    }

    /// <summary>An attack whose army cannot stop.</summary>
    private sealed class FailingStop(CustomNode? owner) : ArmyCombatMoveTokenEvent(owner)
    {
        internal const string Failure = "The army does not stop.";

        public override void FinishMove() => throw new InvalidOperationException(Failure);
    }

    /// <summary>A unit that throws once, at the first question that a battle asks it in the chosen stage.</summary>
    private sealed class FailingUnit(StrategicMap map, BattleStage stage) : Unit(null)
    {
        private bool _isFighting;

        internal bool HasFailed { get; private set; }

        private void Fail()
        {
            if (map.Combat is not { } battle || HasFailed)
            {
                return;
            }

            BattleStage current = battle.Status.Contains(CombatStatuses.Activated) ? BattleStage.Fight : _isFighting ? BattleStage.End : BattleStage.Setup;
            _isFighting |= current == BattleStage.Fight;
            if (current == stage)
            {
                HasFailed = true;
                throw new InvalidOperationException($"The unit failed in the stage {stage}.");
            }
        }

        public override int Moves => 40;

        public override int GetMovePoints() => 40;

        public override int GetHitPoints()
        {
            Fail();
            return 16;
        }

        public override int GetHits() => 16;

        public override MoveTypes GetMoveTypes()
        {
            Fail();
            return MoveTypes.Walking;
        }

        public override int GetAbilityLevel(AbilityId abilityId)
        {
            Fail();
            return 0;
        }

        public override int GetRace() => -1;

        public override int GetUnitMoraleValue(PlayerId? player, int independentRelation) => 50;
    }
}
