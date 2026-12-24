using System.Reflection;
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;

namespace Aow.Game.Tests;

/// <summary>
/// Issues 409 and 415: an attack on a walled city that no unit can breach or pass. The battle AI
/// stays while it can shoot a defender over the wall and retreats otherwise. The strategic AI's
/// predictor counts only the wall passing a tactical battle has.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class SiegeAttackTests
{
    private sealed class Siege : IDisposable
    {
        private readonly IDisposable _previousCombatScope = EngineFixture.UseCombatMap(CombatMap.Current);
        private readonly TacticalBattle _combat = new(null) { Holder = EngineFixture.Engine };

        public Siege(int round)
        {
            _ = new CombatPlayer(_combat.CombatData.Players) { SideIndex = 0, Player = 1 };
            _ = new CombatPlayer(_combat.CombatData.Players) { SideIndex = 1, Player = 2 };
            _combat.CombatData.WallType = 1;
            Map.SetCombat(_combat);
            typeof(CombatMap).GetProperty(nameof(CombatMap.Round))!.SetValue(Map, value: round);
            Attacker = Unit(slot: 0);
            Defender = AddDefender(hitPoints: 10);
            Wall = new CombatWall(_combat.CombatData.CombatObjects) { Combat = _combat };
            Wall.Setup(3, wallType: 1, combatPlayerIndex: 1);
        }

        public CombatMap Map { get; } = new(null, holder: EngineFixture.Engine);

        public TacticalBattleUnit Attacker { get; }

        public TacticalBattleUnit Defender { get; }

        public CombatWall Wall { get; }

        public bool Stays => Map.AI.IsSiegeShooter(Attacker);

        public void Dispose()
        {
            Map.Dispose();
            _previousCombatScope.Dispose();
        }

        public void Plan(CombatObject target, int shotValue, bool isApproach)
            => Map.AI.NoteSiegeShooter(Attacker, target: target, shotValue: shotValue, isApproach: isApproach);

        // One attacker round of the termination guard, as phase 0 counts it (BattleAI.EvalBattle).
        public void CountRound(int round) => Map.AI.CountSiegeRound(round);

        public static void SetHitPoints(TacticalBattleUnit unit, int hitPoints) => ((FixedTroop)unit.Troop).HitPointsValue = hitPoints;

        public TacticalBattleUnit AddDefender(int hitPoints)
        {
            TacticalBattleUnit unit = Unit(slot: 1);
            unit.SetUnit(FixedTroop.With(hitPoints, abilities: []));
            return unit;
        }

        private TacticalBattleUnit Unit(byte slot)
        {
            TacticalBattleUnit unit = new(_combat.CombatData.CombatObjects) { Combat = _combat };
            unit.SetCombatPlayer(slot);
            return unit;
        }
    }

    // The unit-level rule. The full battles are in SiegeBattleTests.
    [Theory]
    [InlineData(1)]
    [InlineData(9)]
    public void AShotAtADefenderKeepsTheShooterInAnyRound(int round)
    {
        using Siege siege = new(round);

        siege.Plan(siege.Defender, shotValue: 5, isApproach: false);

        Assert.True(siege.Stays);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(3, true)]
    [InlineData(4, false)]
    public void AWalkIntoShootingRangeKeepsTheShooterOnlyInTheFirstRounds(int round, bool stays)
    {
        using Siege siege = new(round);

        siege.Plan(siege.Defender, shotValue: 5, isApproach: true);

        Assert.Equal(stays, actual: siege.Stays);
    }

    // A shot whose value the walls on its path reduce to nothing (EvalPath) keeps no shooter.
    [Theory]
    [InlineData(0)]
    [InlineData(-10_000)]
    public void AShotWithNoValueAfterThePathKeepsNoShooter(int shotValue)
    {
        using Siege siege = new(round: 1);

        siege.Plan(siege.Defender, shotValue: shotValue, isApproach: false);

        Assert.False(siege.Stays);
    }

    [Fact]
    public void AShotAtTheWallOrAnOwnUnitKeepsNoShooter()
    {
        using Siege siege = new(round: 1);

        siege.Plan(siege.Wall, shotValue: 5, isApproach: false);
        siege.Plan(siege.Attacker, shotValue: 5, isApproach: false);

        Assert.False(siege.Stays);
    }

    // The guard counts the defending units' hit points from the battle data, not from the battle AI's
    // visible enemies: a defender that leaves the explored fields lowers no count and is no damage.
    [Fact]
    public void ADefenderLeavingTheVisibleEnemiesIsNoDamage()
    {
        using Siege siege = new(round: 7);
        TacticalBattleUnit hidden = siege.AddDefender(hitPoints: 10);
        MemberNames.Field(typeof(BattleAI), name: "_side")!.SetValue(siege.Map.AI, value: CombatSideIndex.Attacker);
        List<TacticalBattleUnit> enemies = (List<TacticalBattleUnit>)MemberNames.Field(typeof(BattleAI), name: "_enemies")!.GetValue(siege.Map.AI)!;
        enemies.Add(siege.Defender);
        enemies.Add(hidden);
        for (int round = 1; round <= 7; round++)
        {
            if (round == 5)
            {
                // The second defender steps out of the explored fields (BattleAI.EvalBattle phase 0).
                _ = enemies.Remove(hidden);
            }

            siege.CountRound(round);
        }

        siege.Plan(siege.Defender, shotValue: 5, isApproach: false);

        Assert.False(siege.Stays);
    }

    // Under the gate's emulation switch the original's flee flag stands for every unit.
    [Fact]
    public void UnderEmulationAShotKeepsNoShooter()
    {
        using Siege siege = new(round: 1);
        using EmulatedOriginalBugs emulation = new(isOn: true);

        siege.Plan(siege.Defender, shotValue: 5, isApproach: false);

        Assert.False(siege.Stays);
    }

    // After the approach rounds 1 to 3, three consecutive attacker rounds that leave the defending units'
    // hit points as they were end every stay. A round with damage starts the count again.
    [Theory]
    [InlineData(new[] { 10, 10, 10, 10, 10, 10 }, false)]
    [InlineData(new[] { 10, 10, 10, 10, 10 }, true)]
    [InlineData(new[] { 10, 10, 10, 10, 10, 9 }, true)]
    [InlineData(new[] { 10, 10, 10, 10, 9, 9, 9, 9 }, false)]
    public void AStayEndsAfterThreeRoundsWithoutDamage(int[] enemyHitPoints, bool stays)
    {
        using Siege siege = new(round: enemyHitPoints.Length);
        for (int i = 0; i < enemyHitPoints.Length; i++)
        {
            Siege.SetHitPoints(siege.Defender, hitPoints: enemyHitPoints[i]);
            siege.CountRound(i + 1);
        }

        siege.Plan(siege.Defender, shotValue: 5, isApproach: false);

        Assert.Equal(stays, actual: siege.Stays);
    }

    // A heal on one defender (Remedy, Healing Water, High Prayer, Life Stealing) does not hide the
    // shooters' damage on another: a round counts as damage when any defending unit lost hit points.
    [Fact]
    public void AHealOnAnotherDefenderDoesNotHideTheDamage()
    {
        using Siege siege = new(round: 7);
        TacticalBattleUnit healed = siege.AddDefender(hitPoints: 1);
        for (int round = 1; round <= 7; round++)
        {
            Siege.SetHitPoints(siege.Defender, hitPoints: 30 - (3 * round));
            Siege.SetHitPoints(healed, hitPoints: 3 * round);
            siege.CountRound(round);
        }

        siege.Plan(siege.Defender, shotValue: 5, isApproach: false);

        Assert.True(siege.Stays);
    }

    private sealed class FixedTroop(CustomNode? owner) : Troop(owner)
    {
        // Settable so that a guard test changes a defender's hit points between rounds.
        public int HitPointsValue { get; set; } = 10;

        public DamageTypes ImmunityValue { get; init; } = DamageTypes.Wall;

        public override int GetHitPoints() => HitPointsValue;

        public override int GetHits() => HitPointsValue;

        public override DamageTypes GetImmunityTypes() => ImmunityValue;

        // The test pack registers no movement or strike ability, so a set ability is an enabled one.
        public override bool GetAbilityEnabled(AbilityId abilityId) => GetAbilitySet(abilityId);

        // Flying, Wind Walking and Floating give the flying move type (Ability.PAS:1886).
        public override MoveTypes GetMoveTypes()
            => GetAbilitySet(AbilityId.Flying) || GetAbilitySet(AbilityId.WindWalking) || GetAbilitySet(AbilityId.Floating)
                ? MoveTypes.Walking | MoveTypes.Flying
                : MoveTypes.Walking;

        internal static FixedTroop With(int hitPoints, params AbilityId[] abilities) => With(hitPoints, immunity: DamageTypes.Wall, abilities: abilities);

        internal static FixedTroop With(int hitPoints, DamageTypes immunity, params AbilityId[] abilities)
        {
            FixedTroop troop = new(null) { Holder = EngineFixture.Engine, HitPointsValue = hitPoints, ImmunityValue = immunity };
            foreach (AbilityId ability in abilities)
            {
                troop.SetAbilitySet(ability, value: 1);
            }

            return troop;
        }
    }

    private static CombatResult Predict(IEnumerable<Troop> attackers, IEnumerable<Troop> defenders, TerrainType? wallTerrain = null)
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        try
        {
            using CombatPredictor predictor = new(map);
            foreach (Troop attacker in attackers)
            {
                predictor.AddUnit(attacker);
            }

            foreach (Troop defender in defenders)
            {
                predictor.AddOpponent(defender, behindWall: 1);
            }

            predictor.AddWall(WallType.Wood);
            if (wallTerrain is { } terrain)
            {
                predictor.WallTerrain = (int)terrain;
            }

            return predictor.Execute();
        }
        finally
        {
            map.Dispose();
        }
    }

    // The predictor scores a target where only the wall stands as a victory for an attacker that
    // crosses the wall (CombatPredictor.pas:430-432). Wind Walking gives flying (Ability.PAS:1886), and a
    // flying move type crosses a standing wall in a tactical battle (CityWall.pas:155-195).
    [Theory]
    [InlineData(AbilityId.Values.WindWalking, CombatResult.Victory)]
    [InlineData(AbilityId.Values.Flying, CombatResult.Victory)]
    [InlineData(AbilityId.Values.WallClimbing, CombatResult.Victory)]
    [InlineData(AbilityId.Values.PassWall, CombatResult.Victory)]
    [InlineData(AbilityId.Values.Strike, CombatResult.CannotBreachWall)]
    [InlineData(AbilityId.Values.Floating, CombatResult.CannotBreachWall)]
    public void ThePredictorCountsTheWallPassingOfATacticalBattle(int ability, CombatResult expected)
        => Assert.Equal(expected, actual: Predict([FixedTroop.With(10, abilities: [AbilityId.FromInt32(ability)])], defenders: []));

    // The original counts every troop in the predictor's list (CombatPredictor.pas:398-412): a Flying
    // defender, and a Flying attacker the wall phase killed. Archers kill the defender over the wall,
    // so only the wall stands, and no living attacker crosses it.
    // The wall names Flying, Pass Wall and Wall Climbing before it refuses Floating, and only then reads
    // the flying move type (CityWall.pas:169-176). Floating refuses a Wind Walking unit, and Flying wins
    // over Floating.
    [Theory]
    [InlineData(AbilityId.Values.WindWalking, CombatResult.CannotBreachWall)]
    [InlineData(AbilityId.Values.Flying, CombatResult.Victory)]
    public void FloatingRefusesTheWallUnlessANamedAbilityCrossesIt(int ability, CombatResult expected)
        => Assert.Equal(expected, actual: Predict([FixedTroop.With(10, abilities: [AbilityId.Floating, AbilityId.FromInt32(ability)])], defenders: []));

    // The wall column of the move point table is filled for flying on terrains 0 to 5 only, so a Wind
    // Walking army crosses the wall of a city on grass and not of a city on Dirt, the underground floor
    // (CityWall.pas:155-176). Flying reads the no-overlay column and crosses on both.
    [Theory]
    [InlineData(AbilityId.Values.WindWalking, TerrainType.Grass, CombatResult.Victory)]
    [InlineData(AbilityId.Values.WindWalking, TerrainType.Dirt, CombatResult.CannotBreachWall)]
    [InlineData(AbilityId.Values.Flying, TerrainType.Dirt, CombatResult.Victory)]
    public void TheWallTerrainDecidesWhetherAFlyingMoveTypeCrosses(int ability, TerrainType terrain, CombatResult expected)
        => Assert.Equal(expected, actual: Predict([FixedTroop.With(10, abilities: [AbilityId.FromInt32(ability)])], defenders: [], wallTerrain: terrain));

    // Under the gate's emulation switch the original's reading stands, and the dead defender's Flying
    // scores a victory.
    [Theory]
    [InlineData(false, CombatResult.CannotBreachWall)]
    [InlineData(true, CombatResult.Victory)]
    public void AFlyingDefenderLetsNoAttackerOverTheWall(bool emulatesOriginalBugs, CombatResult expected)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        Assert.Equal(expected, actual: Predict([FixedTroop.With(10, abilities: [AbilityId.Archery])], defenders: [FixedTroop.With(2, abilities: [AbilityId.Flying])]));
    }

    // The defending archer can hurt only the flier, because the attacking archer is immune to its
    // arrows. The flier dies in the wall phase, then the attacking archer kills the defender.
    [Theory]
    [InlineData(false, CombatResult.CannotBreachWall)]
    [InlineData(true, CombatResult.Victory)]
    public void AFlyingAttackerThatDiesInTheWallPhaseLetsNoAttackerOverTheWall(bool emulatesOriginalBugs, CombatResult expected)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        FixedTroop flier = FixedTroop.With(1, abilities: [AbilityId.Flying]);
        FixedTroop archer = FixedTroop.With(10, immunity: DamageTypes.Physical | DamageTypes.Wall, abilities: [AbilityId.Archery]);
        FixedTroop defender = FixedTroop.With(2, abilities: [AbilityId.Archery]);

        Assert.Equal(expected, actual: Predict([flier, archer], defenders: [defender]));
    }
}

/// <summary>
/// Sets the gate's emulation switch (GateSwitches.EmulateOriginalBugs) for one test and restores it.
/// An engine builds the movement tables under the switch of its start (deviations.md section 145), so the
/// helper builds them again both times.
/// The switch is process-wide, and the predictor, fast combat and the invariant rules read it. A test
/// that uses this helper belongs to the "Engine" collection, which runs its tests one at a time, so no
/// other battle or predictor test reads the flipped value. A battle test in another collection breaks
/// that guarantee.
/// </summary>
internal sealed class EmulatedOriginalBugs : IDisposable
{
    private static readonly PropertyInfo s_switch = typeof(GateSwitches).GetProperty(nameof(GateSwitches.EmulateOriginalBugs))!;
    private readonly bool _previous = GateSwitches.EmulateOriginalBugs;

    public EmulatedOriginalBugs(bool isOn) => Set(isOn);

    // Restores the switch. Until then only tests of the "Engine" collection run, one at a time.
    public void Dispose() => Set(_previous);

    private static void Set(bool isOn)
    {
        s_switch.SetValue(null, value: isOn);
        GameEngine.InitializeMovePoints();
    }
}
