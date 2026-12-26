using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;
using Aow.Game.Units;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

/// <summary>
/// Issues 513 and 514. Derived combat estimates track their source rows, and the emulation switch
/// selects the original defect or the correction documented in deviations.md sections 89 to 95.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class CombatEstimateCacheTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WallTargetRowsKeepTheirOpponentIdsAndDoNotDuplicate(bool emulatesOriginalBugs)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using PredictorScope scope = new();
        _ = scope.AddUnit(side: 0);
        CombatPredictorUnit attacker = scope.AddUnit(side: 1);
        _ = scope.AddUnit(side: 0);

        attacker.UpdateWallTargets();
        int firstWork = scope.Predictor.Work;
        int firstWallCombatValue = attacker.WallCombatValue;
        attacker.UpdateWallTargets();

        Assert.Equal(emulatesOriginalBugs ? 3 : 2, attacker.WallTargets!.Count);
        Assert.Equal(emulatesOriginalBugs ? 3 : 2, scope.Predictor.Work);
        Assert.Equal(2, firstWork);
        Assert.Equal(firstWallCombatValue, attacker.WallCombatValue);
        Assert.Equal(attacker.WallTargets.Sum(target => target.CombatValue), attacker.WallCombatValue);
        if (!emulatesOriginalBugs)
        {
            Assert.Equal([2, 0], attacker.WallTargets.Select(target => target.CpuId));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeleteTargetReturnsItsIncomingWallValue(bool emulatesOriginalBugs)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using CombatObject first = new(null) { Holder = EngineFixture.Engine };
        using CombatObject second = new(null) { Holder = EngineFixture.Engine };
        using CombatObject target = new(null) { Holder = EngineFixture.Engine };
        first.AddTarget(target, combatValue: 6, wallCombatValue: 3, damageValue: 8);
        second.AddTarget(target, combatValue: 5, wallCombatValue: 4, damageValue: 10);

        first.RemoveTarget(target);

        Assert.Equal(5, target.IncomingCombatValue);
        Assert.Equal(emulatesOriginalBugs ? 7 : 4, target.IncomingWallCombatValue);
        Assert.Equal(1, target.AttackerCount);
        if (!emulatesOriginalBugs)
        {
            AssertCombatCaches(first, second, target);
        }
    }

    [Theory]
    [InlineData(false, 500)]
    [InlineData(true, 55)]
    public void EfficiencyCountsHitPointsLostRatherThanLeft(bool emulatesOriginalBugs, int expected)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using PredictorScope scope = new();
        CombatPredictorUnit attacker = scope.AddUnit(side: 0);
        CombatPredictorUnit defender = scope.AddUnit(side: 1);
        _ = scope.Predictor.Execute();
        attacker.HitPoints = 900;
        defender.HitPoints = 500;

        Assert.Equal(expected, scope.Predictor.GetEfficiency());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TargetPriorityDoesNotOverwriteTargetStrength(bool emulatesOriginalBugs)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using FastBattle battle = new(null) { Holder = EngineFixture.Engine };
        using CombatObject host = new FastBattleUnit(null) { Holder = EngineFixture.Engine, Combat = battle };
        using CombatObject target = new(null) { Holder = EngineFixture.Engine, Combat = battle };
        using CombatObject opponent = new(null) { Holder = EngineFixture.Engine, Combat = battle };
        host.AddTarget(target, combatValue: 4, wallCombatValue: 0, damageValue: 6);
        opponent.AddTarget(host, combatValue: 2, wallCombatValue: 0, damageValue: 1);

        int strengthBefore = host.GetTargetStrength();
        int priority = host.GetTargetPriority();
        int strengthAfter = host.GetTargetStrength();

        Assert.Equal(6, strengthBefore);
        Assert.Equal(8, priority);
        Assert.Equal(emulatesOriginalBugs ? 8 : 6, strengthAfter);
        Assert.False(host.TargetStrengthInvalid);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BaseTargetPriorityDoesNotOverwriteTargetStrength(bool emulatesOriginalBugs)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using CombatObject host = new(null) { Holder = EngineFixture.Engine };
        using CombatObject target = new(null) { Holder = EngineFixture.Engine };
        using CombatObject opponent = new(null) { Holder = EngineFixture.Engine };
        host.AddTarget(target, combatValue: 4, wallCombatValue: 0, damageValue: 6);
        opponent.AddTarget(host, combatValue: 2, wallCombatValue: 0, damageValue: 1);

        int strengthBefore = host.GetTargetStrength();
        int priority = host.GetTargetPriority();
        int strengthAfter = host.GetTargetStrength();

        Assert.Equal(6, strengthBefore);
        Assert.Equal(8, priority);
        Assert.Equal(emulatesOriginalBugs ? 8 : 6, strengthAfter);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void DefenderStrikesUseTheDefendersDamageTypes(bool emulatesOriginalBugs, bool useCombatObjects)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        StrikeAbility strike = EngineFixture.Engine.GamePack.AbilityControl.GetAbility<StrikeAbility>(AbilityId.Strike);
        using MeleeRound round = new(strike);
        using MeleeTroop attacker = MeleeTroop.Create(DamageTypes.Physical, AbilityId.Strike, AbilityId.FireStrike);
        using MeleeTroop defender = MeleeTroop.Create(DamageTypes.None, AbilityId.Strike);
        if (useCombatObjects)
        {
            using FastBattle battle = new(null) { Holder = EngineFixture.Engine };
            using CombatUnit attackerObject = new(null) { Holder = EngineFixture.Engine, Combat = battle };
            using CombatUnit defenderObject = new(null) { Holder = EngineFixture.Engine, Combat = battle };
            attackerObject.SetUnit(attacker);
            defenderObject.SetUnit(defender);
            round.Calculate(attackerObject, defender: defenderObject);
        }
        else
        {
            round.CalculateUnit(attacker, defender);
        }

        int defenderDamage = round.GetDefenderDamageValue();
        if (emulatesOriginalBugs)
        {
            Assert.True(defenderDamage > 0);
        }
        else
        {
            Assert.Equal(0, defenderDamage);
        }
    }

    [Theory]
    [InlineData(false, 1_380)]
    [InlineData(true, 690)]
    public void CorrectedRetaliationChangesFastBattleTargetRanking(bool emulatesOriginalBugs, int expectedA)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using FastBattle battle = new(null) { Holder = EngineFixture.Engine };
        using FastBattleUnit attacker = new(null) { Holder = EngineFixture.Engine, Combat = battle };
        using CombatUnit defenderA = new(null) { Holder = EngineFixture.Engine, Combat = battle };
        using CombatUnit defenderB = new(null) { Holder = EngineFixture.Engine, Combat = battle };
        attacker.SetUnit(MeleeTroop.CreateWithDamage(10, immunities: DamageTypes.Physical, AbilityId.Strike, AbilityId.FireStrike));
        defenderA.SetUnit(MeleeTroop.CreateWithDamage(10, immunities: DamageTypes.None, AbilityId.Strike));
        defenderB.SetUnit(MeleeTroop.CreateWithDamage(9, immunities: DamageTypes.None, AbilityId.Strike, AbilityId.FireStrike));

        attacker.GetTargetCombatValueDamageValue(defenderA, combatValue: out int combatValueA, damageValue: out int damageValueA);
        attacker.GetTargetCombatValueDamageValue(defenderB, combatValue: out int combatValueB, damageValue: out int damageValueB);

        Assert.Equal(expectedA, combatValueA);
        Assert.Equal(724, combatValueB);
        Assert.Equal(1_380, damageValueA);
        Assert.Equal(1_380, damageValueB);
        Assert.True(emulatesOriginalBugs ? combatValueB > combatValueA : combatValueA > combatValueB);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExecuteChargesOnlyWorkDoneSinceThePreviousCharge(bool emulatesOriginalBugs)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using PredictorScope scope = new();
        _ = scope.AddUnit(side: 0);
        _ = scope.AddUnit(side: 1);
        Action<int, int>? previous = EngineFixture.Engine.Hooks.ProcessCost;
        List<int> charges = [];
        EngineFixture.Engine.Hooks.ProcessCost = (cost, _) => charges.Add(cost);
        try
        {
            _ = scope.Predictor.Execute();
            _ = scope.Predictor.Execute();
        }
        finally
        {
            EngineFixture.Engine.Hooks.ProcessCost = previous;
        }

        Assert.Equal(emulatesOriginalBugs ? [116, 116] : [116, 0], charges);
        Assert.Equal(emulatesOriginalBugs ? 2 : 0, scope.Predictor.Work);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeleteUnitSubtractsItsSideStrength(bool emulatesOriginalBugs)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using PredictorScope scope = new();
        CombatPredictorUnit deleted = scope.AddUnit(side: 0, strength: 7);
        _ = scope.AddUnit(side: 0, strength: 11);
        _ = scope.AddUnit(side: 1, strength: 13);

        scope.Predictor.DeleteUnit(deleted.Troop!);

        Assert.Equal(emulatesOriginalBugs ? 55 : 21, scope.Predictor.Sides[0].GetStrength(DamageType.Fire));
        Assert.Equal(23, scope.Predictor.Sides[1].GetStrength(DamageType.Fire));
        if (!emulatesOriginalBugs)
        {
            AssertSideStrengthsFromScratch(scope.Predictor);
        }
    }

    [Fact]
    public void PredictorCachesEqualARebuildAfterAddsDeletesAndRepeatedSetup()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using PredictorScope scope = new();
        CombatPredictorUnit first = scope.AddUnit(side: 0, strength: 3);
        CombatPredictorUnit deletedFriendly = scope.AddUnit(side: 0, strength: 5);
        CombatPredictorUnit defender = scope.AddUnit(side: 1, strength: 7);
        CombatPredictorUnit deletedOpponent = scope.AddUnit(side: 1, strength: 9);
        scope.Predictor.DeleteUnit(deletedFriendly.Troop!);
        scope.Predictor.DeleteUnit(deletedOpponent.Troop!);
        CombatPredictorUnit addedFriendly = scope.AddUnit(side: 0, strength: 11);
        CombatPredictorUnit addedOpponent = scope.AddUnit(side: 1, strength: 13);

        _ = scope.Predictor.Execute();
        CombatPredictorUnit[] units = [first, defender, addedFriendly, addedOpponent];
        foreach (CombatPredictorUnit unit in units)
        {
            unit.UpdateTargets();
            unit.UpdateWallTargets();
            AssertPredictorTargetCache(unit, wall: false);
            AssertPredictorTargetCache(unit, wall: true);
        }

        AssertSideStrengthsFromScratch(scope.Predictor);
        Assert.Equal(0, scope.Predictor.Invalid);
        Assert.All(scope.Predictor.Sides, side => Assert.Equal(0, side.UnitsChangedFlags[0]));

        CombatPredictorUnit departed = scope.AddUnit(side: 0, strength: 17);
        departed.Troop!.Dispose();
        scope.Predictor.PruneDepartedUnits();
        AssertSideStrengthsFromScratch(scope.Predictor);
    }

    [Fact]
    public void CombatObjectCachesEqualARebuildAfterAddsDeletesSideMovesAndDamage()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using FastBattle battle = new(null) { Holder = EngineFixture.Engine };
        _ = new CombatPlayer(battle.CombatData.Players) { SideIndex = 0, Player = 1 };
        _ = new CombatPlayer(battle.CombatData.Players) { SideIndex = 1, Player = 2 };
        DamageableObject first = AddObject(battle, id: 1, position: 1, side: 0);
        DamageableObject second = AddObject(battle, id: 2, position: 2, side: 0);
        DamageableObject target = AddObject(battle, id: 3, position: 3, side: 1);

        first.AddTarget(target, combatValue: 6, wallCombatValue: 3, damageValue: 8);
        second.AddTarget(target, combatValue: 5, wallCombatValue: 2, damageValue: 10);
        CombatWall wall = new(null) { Holder = EngineFixture.Engine, Combat = battle };
        _ = battle.Sides[1].AddChild(wall);
        _ = battle.Sides[1].AddChild(target);
        wall.TargetsChanged();
        Assert.Equal(12, wall.GetTargetPriority());
        AssertCombatCaches(first, second, target);
        first.RemoveTarget(target);
        wall.TargetsChanged();
        Assert.Equal(6, wall.GetTargetPriority());
        AssertCombatCaches(first, second, target);
        first.AddTarget(target, combatValue: 7, wallCombatValue: 4, damageValue: 12);
        Assert.Equal(12, first.GetTargetStrength());
        _ = first.GetTargetPriority();
        Assert.Equal(12, first.GetTargetStrength());

        target.SetCombatPlayer(0);
        battle.ObjectSideChanged(target);
        AssertCombatCaches(first, second, target);
        target.SetCombatPlayer(1);
        battle.ObjectSideChanged(target);
        AssertCombatCaches(first, second, target);
        first.RemoveTarget(target);
        first.AddTarget(target, combatValue: 7, wallCombatValue: 4, damageValue: 12);

        Assert.Equal(4, target.ExecuteDamage(4));
        AssertCombatCaches(first, second, target);
        Assert.Equal(6, target.ExecuteDamage(10));
        AssertCombatCaches(first, second, target);
        Assert.Empty(first.Targets);
        Assert.Empty(second.Targets);
        Assert.Empty(target.TargetedBy);
        Assert.True(first.TargetPriorityInvalid);
        Assert.True(first.TargetStrengthInvalid);
        Assert.True(second.TargetPriorityInvalid);
        Assert.True(second.TargetStrengthInvalid);
    }

    private static DamageableObject AddObject(FastBattle battle, byte id, byte position, byte side)
    {
        DamageableObject result = new(null)
        {
            Holder = EngineFixture.Engine,
            Combat = battle,
            Id = id,
            Position = position,
            HitPointsValue = 10,
        };
        result.SetCombatPlayer(side);
        battle.CombatData.AddObject(result);
        return result;
    }

    private static void AssertPredictorTargetCache(CombatPredictorUnit unit, bool wall)
    {
        List<PredictorTarget> rows = wall ? unit.WallTargets! : unit.Targets!;
        int total = wall ? unit.WallCombatValue : unit.CombatValue;
        Assert.Equal(rows.Sum(row => row.CombatValue), total);
        Assert.Equal(rows.Count, rows.Select(row => row.CpuId).Distinct().Count());
        Assert.All(rows, row => Assert.Equal(row.Unit.CpuId, row.CpuId));
    }

    private static void AssertSideStrengthsFromScratch(CombatPredictor predictor)
    {
        foreach (CombatPredictorSide side in predictor.Sides)
        {
            for (int ordinal = (int)DamageType.Fire; ordinal <= (int)DamageType.NonSpecific; ordinal++)
            {
                DamageType damageType = (DamageType)ordinal;
                int expected = Enumerable.Range(0, side.Count).Sum(index => side.GetUnits(index)!.Troop!.GetStrength(damageType));
                Assert.Equal(expected, side.GetStrength(damageType));
            }
        }
    }

    private static void AssertCombatCaches(params CombatObject[] objects)
    {
        foreach (CombatObject item in objects)
        {
            Assert.Equal(item.Targets.Sum(row => row.CombatValue), item.CombatValue);
            Assert.Equal(item.Targets.Sum(row => row.WallCombatValue), Field<int>(item, name: "_wallCombatValue"));
            Assert.Equal(item.TargetedBy.Sum(row => row.CombatValue), item.IncomingCombatValue);
            Assert.Equal(item.TargetedBy.Sum(row => row.WallCombatValue), item.IncomingWallCombatValue);
            Assert.Equal(item.Targets.Count(row => row.CombatValue > 0), Field<int>(item, name: "_targetCount"));
            Assert.Equal(item.Targets.Count(row => row.WallCombatValue > 0), Field<int>(item, name: "_wallTargetCount"));
            Assert.Equal(item.TargetedBy.Count(row => row.CombatValue > 0), item.AttackerCount);
            Assert.Equal(item.TargetedBy.Count(row => row.WallCombatValue > 0), Field<int>(item, name: "_wallAttackerCount"));
            Assert.All(item.Targets, row =>
            {
                CombatAttacker reverse = Assert.Single(row.Target.TargetedBy, attacker => ReferenceEquals(attacker.Attacker, item));
                Assert.Equal(row.CombatValue, reverse.CombatValue);
                Assert.Equal(row.WallCombatValue, reverse.WallCombatValue);
                Assert.Equal(row.Damage, reverse.Damage);
            });
            Assert.All(item.TargetedBy, row =>
            {
                CombatTarget reverse = Assert.Single(row.Attacker.Targets, target => ReferenceEquals(target.Target, item));
                Assert.Equal(row.CombatValue, reverse.CombatValue);
                Assert.Equal(row.WallCombatValue, reverse.WallCombatValue);
                Assert.Equal(row.Damage, reverse.Damage);
            });
        }
    }

    private static T Field<T>(object target, string name)
        => (T)MemberNames.Field(target.GetType(), name: name)!.GetValue(target)!;

    private sealed class PredictorScope : IDisposable
    {
        private readonly StrategicMap _map = new(null, holder: EngineFixture.Engine);
        private readonly IDisposable _mapScope;
        private readonly List<PredictorTroop> _troops = [];

        public PredictorScope()
        {
            _mapScope = EngineFixture.UseMap(_map);
            Predictor = new CombatPredictor(_map);
        }

        public CombatPredictor Predictor { get; }

        public CombatPredictorUnit AddUnit(int side, int strength = 0)
        {
            PredictorTroop troop = new(null)
            {
                Holder = EngineFixture.Engine,
                HitPointsValue = 10,
                ObtainValue = 100,
                UnitStatus = UnitStatuses.Activated,
            };
            troop.OffensiveStrengths[(int)DamageType.Fire] = (byte)strength;
            troop.DefensiveStrength = 1;
            _troops.Add(troop);
            return Predictor.AddUnit(troop, side, behindWall: 0)!;
        }

        public void Dispose()
        {
            Predictor.Dispose();
            foreach (PredictorTroop troop in _troops)
            {
                if (!troop.IsDisposed)
                {
                    troop.Dispose();
                }
            }

            _mapScope.Dispose();
            _map.Dispose();
        }
    }

    private class PredictorTroop(CustomNode? owner) : Troop(owner)
    {
        public int HitPointsValue { get; init; }
        public int ObtainValue { get; init; }

        public override int GetHitPoints() => HitPointsValue;
        public override int GetHits() => HitPointsValue;
        public override int GetAttack() => 5;
        public override int GetObtainValue() => ObtainValue;
    }

    private sealed class MeleeTroop(CustomNode? owner) : PredictorTroop(owner)
    {
        private AbilityId[] Abilities { get; init; } = [];
        private DamageTypes Immunities { get; init; }
        private int DamageValue { get; init; } = 10;

        public static MeleeTroop Create(DamageTypes immunities, params AbilityId[] abilities)
            => CreateWithDamage(10, immunities: immunities, abilities);

        public static MeleeTroop CreateWithDamage(int damage, DamageTypes immunities, params AbilityId[] abilities)
            => new(null)
            {
                Holder = EngineFixture.Engine,
                HitPointsValue = 10,
                ObtainValue = 100,
                Immunities = immunities,
                DamageValue = damage,
                Abilities = abilities,
            };

        public override bool GetAbilityEnabled(AbilityId abilityId) => Abilities.Contains(abilityId);
        public override int GetAttack() => 10;
        public override int GetDamage() => DamageValue;
        public override DamageTypes GetImmunityTypes() => Immunities;
        public override DamageTypes GetProtectionTypes() => DamageTypes.None;
    }

    private sealed class DamageableObject(CustomNode? owner) : CombatObject(owner)
    {
        public int HitPointsValue { get; set; }

        public override int GetHits() => 10;

        public override int HitPoints => HitPointsValue;

        public override void SetHitPoints(int hitPoints) => HitPointsValue = hitPoints;
    }
}
