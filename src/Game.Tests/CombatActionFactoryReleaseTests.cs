using System.Reflection;
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Combat.Actions;
using Aow.Game.Commands;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;

namespace Aow.Game.Tests;

// Issue 559. A factory builds a refcounted action and then runs a step that throws. The action
// returns to refcount 0. A melee holder keeps the strike, because the token failure end releases it.
// SetLogbookHeader only assigns the header, so it has no throwing step.
[Collection("Engine")]
[EngineState]
public sealed class CombatActionFactoryReleaseTests
{
    [Fact]
    public void CreateStrikeCombatActionReleasesOnAThrowingGenerate()
    {
        StrikeSource source = new(null) { Holder = EngineFixture.Engine };
        ExpectReleased(() => CombatObject.CreateStrikeCombatAction(source, target: null, defensive: false));
    }

    [Fact]
    public void MeleeRoundReleasesOnAThrowingGenerate()
    {
        StrikeAbility strike = StrikeOnPack();
        MeleeRound round = new(strike);
        TacticalBattleUnit attacker = StrikeUnit();
        RoleThrows defender = new(null) { Holder = EngineFixture.Engine };
        round.Calculate(attacker, defender: defender);
        ExpectReleased(() => round.CreateStrikeCombatAction(0));
    }

    [Fact]
    public void MeleeRoundHolderKeepsTheStrikeWhenGenerateThrows()
    {
        HoldingStrike holder = new();
        MeleeRound round = new(holder);
        TacticalBattleUnit attacker = StrikeUnit();
        RoleThrows defender = new(null) { Holder = EngineFixture.Engine };
        round.Calculate(attacker, defender: defender);
        CombatAction? built = null;
        using (RefCountedInitialization.Observe(value =>
        {
            if (value is CombatAction action)
            {
                built = action;
            }
        }))
        {
            _ = Assert.ThrowsAny<Exception>(() => round.CreateStrikeCombatAction(0));
        }

        Assert.NotNull(built);
        Assert.Equal(1, built.RefCount);
        _ = built.Release();
    }

    [Fact]
    public void TurnDoneReleasesOnAThrowingExecute()
    {
        Battle battle = new(null) { Holder = EngineFixture.Engine };
        CombatObject unit = new(null) { Holder = EngineFixture.Engine, Combat = battle };
        ExpectReleased(unit.TurnDone);
    }

    [Fact]
    public void NewTurnReleasesOnAThrowingUnit()
    {
        Battle battle = BattleWithThrowingUnit();
        ExpectReleased(() => battle.NewTurn(0));
    }

    [Fact]
    public void NewRoundReleasesOnAThrowingUnit()
    {
        Battle battle = BattleWithThrowingUnit();
        ExpectReleased(battle.NewRound);
    }

    [Fact]
    public void FleeReleasesOnAThrowingExecute()
    {
        FastBattle battle = new(null!) { Holder = EngineFixture.Engine };
        _ = battle.CombatData.Players.AddChild(new CombatPlayer(null!) { Holder = EngineFixture.Engine, SideIndex = 0 });
        FastBattleUnit unit = new(null) { Holder = EngineFixture.Engine, Combat = battle };
        unit.SetUnit(new Troop(null) { Holder = EngineFixture.Engine });
        unit.SetCombatPlayer(0);
        PropertyInfo incoming = typeof(CombatObject).GetProperty(nameof(CombatObject.IncomingCombatValue))!;
        incoming.SetValue(unit, value: 1);
        ExpectReleased(() => unit.FastBattleExecute(2));
    }

    [Fact]
    public void CombatSpellReleasesOnAThrowingGenerate()
        => ExpectReleased(() => new CombatSpell(null, holder: EngineFixture.Engine, spellId: SpellId.Fireball).CreateCombatAction(Source(), target: null!, chargeMana: false));

    [Fact]
    public void GeyserReleasesOnAThrowingGenerate()
        => SpellTarget(new Geyser(null, holder: EngineFixture.Engine));

    [Fact]
    public void WindsOfFuryReleasesOnAThrowingGenerate()
        => SpellTarget(new WindsOfFury(null, holder: EngineFixture.Engine));

    [Fact]
    public void TerrorReleasesOnAThrowingGenerate()
        => SpellTarget(new Terror(null, holder: EngineFixture.Engine));

    [Fact]
    public void TerrorFastBattleReleasesOnAThrowingGenerate()
    {
        Terror terror = new(null, holder: EngineFixture.Engine);
        FastBattleUnit source = new(null) { Holder = EngineFixture.Engine };
        ExpectReleased(() => terror.FastBattleExecuteCombatCommand(source, command: new FastBattleCommand(AbilityId.SpellCasting)));
    }

    [Fact]
    public void DispelMagicSpellReleasesOnAThrowingInitialize()
        => SpellTarget(new DispelMagic(null, holder: EngineFixture.Engine));

    [Fact]
    public void TurnUndeadSpellReleasesOnAThrowingInitialize()
        => SpellTarget(new TurnUndead(null, holder: EngineFixture.Engine));

    [Fact]
    public void SlowReleasesOnAThrowingInitialize()
        => SpellTarget(new Slow(null, holder: EngineFixture.Engine));

    [Fact]
    public void EntangleSpellReleasesOnAThrowingInitialize()
        => SpellTarget(new Entangle(null, holder: EngineFixture.Engine));

    [Fact]
    public void MindDecayReleasesOnAThrowingInitialize()
        => SpellTarget(new MindDecay(null, holder: EngineFixture.Engine));

    [Fact]
    public void AnimateDeadReleasesOnAThrowingInitialize()
        => SpellTarget(new AnimateDead(null, holder: EngineFixture.Engine));

    [Fact]
    public void RecallSpiritReleasesOnAThrowingInitialize()
        => SpellTarget(new RecallSpirit(null, holder: EngineFixture.Engine));

    [Fact]
    public void HighPrayerReleasesOnAThrowingInitialize()
        => SpellTarget(new HighPrayer(null, holder: EngineFixture.Engine));

    [Fact]
    public void HighPrayerFastBattleReleasesOnAThrowingGenerate()
    {
        HighPrayer prayer = new(null, holder: EngineFixture.Engine);
        FastBattleUnit source = new(null) { Holder = EngineFixture.Engine };
        ExpectReleased(() => prayer.FastBattleExecuteCombatCommand(source, command: new FastBattleCommand(AbilityId.SpellCasting)));
    }

    [Fact]
    public void UnitSpellReleasesOnAThrowingInitialize()
        => SpellTarget(new DispelMagic(null, holder: EngineFixture.Engine));

    // Bless does not override the combat-action overload, so this reaches the UnitSpell body.
    [Fact]
    public void BlessCreateCombatActionReachesTheUnitSpellBody()
        => SpellTarget(new Bless(null, holder: EngineFixture.Engine));

    [Fact]
    public void UnitSpellManaReleasesOnAThrowingInitialize()
    {
        DispelMagic spell = new(null, holder: EngineFixture.Engine);
        ExpectReleased(() => spell.CreateCombatAction(Source(), target: null!, mana: 0));
    }

    [Fact]
    public void RangedAttackReleasesOnAThrowingGenerate()
    {
        RangedAttackAbility ability = new(null, holder: EngineFixture.Engine, abilityId: AbilityId.FireBreath);
        ExpectReleased(() => ability.CreateRangedAttackCombatAction(Source(), target: null!, attackPenalty: 0));
    }

    [Fact]
    public void SelfDestructReleasesOnAThrowingGenerate()
    {
        SelfDestructAbility ability = new(null, holder: EngineFixture.Engine);
        ExpectReleased(() => ability.CreateSelfDestructCombatAction(Source(), target: null!));
    }

    [Fact]
    public void WallCrushingReleasesOnAThrowingGenerate()
    {
        WallCrushingAbility ability = new(null, holder: EngineFixture.Engine);
        FastBattleUnit source = new(null) { Holder = EngineFixture.Engine };
        RoleThrows target = new(null) { Holder = EngineFixture.Engine };
        FastBattleCommand command = new(AbilityId.WallCrushing) { Target = target };
        ExpectReleased(() => ability.FastBattleExecuteCombatCommand(source, command));
    }

    [Fact]
    public void TurnUndeadAbilityReleasesOnAThrowingInitialize()
    {
        TurnUndeadAbility ability = new(null, holder: EngineFixture.Engine);
        ExpectReleased(() => ability.CreateTurnUndeadCombatAction(Source(), target: null!));
    }

    [Fact]
    public void DispelMagicAbilityReleasesOnAThrowingGenerate()
    {
        DispelMagicAbility ability = new(null, holder: EngineFixture.Engine);
        ExpectReleased(() => ability.CreateCombatAction(Unit(), target: null!));
    }

    [Fact]
    public void DispelMagicAbilityFastBattleReleasesOnAThrowingGenerate()
    {
        DispelMagicAbility ability = new(null, holder: EngineFixture.Engine);
        FastBattleUnit source = new(null) { Holder = EngineFixture.Engine };
        source.SetUnit(new Troop(null) { Holder = EngineFixture.Engine });
        FastBattleCommand command = new(AbilityId.DispelMagic) { Target = null };
        ExpectReleased(() => ability.FastBattleExecuteCombatCommand(source, command));
    }

    [Fact]
    public void CommandReleasesOnAThrowingInitialize()
    {
        CommandAbility ability = new(null!, holder: EngineFixture.Engine, abilityId: AbilityId.Dominate);
        ExpectReleased(() => ability.CreateCommandCombatAction(Unit(), target: null!));
    }

    [Fact]
    public void EntangleAbilityReleasesOnAThrowingInitialize()
    {
        EntangleAbility ability = new(null, holder: EngineFixture.Engine);
        ExpectReleased(() => ability.CreateEntangleCombatAction(Source(), target: null!));
    }

    [Fact]
    public void HealingReleasesOnAThrowingInitialize()
    {
        HealingAbility ability = new(null, holder: EngineFixture.Engine);
        ExpectReleased(() => ability.CreateHealingCombatAction(Source(), target: null!));
    }

    [Fact]
    public void InvokeDeathReleasesOnAThrowingInitialize()
    {
        InvokeDeathAbility ability = new(null, holder: EngineFixture.Engine);
        ExpectReleased(() => ability.CreateCombatAction(Source(), target: null!));
    }

    [Fact]
    public void PossessReleasesOnAThrowingInitialize()
    {
        PossessAbility ability = new(null, holder: EngineFixture.Engine);
        ExpectReleased(() => ability.CreatePossessCombatAction(Source(), target: null!));
    }

    [Fact]
    public void WebReleasesOnAThrowingInitialize()
    {
        WebAbility ability = new(null, holder: EngineFixture.Engine);
        ExpectReleased(() => ability.CreateWebCombatAction(Source(), target: null!));
    }

    [Fact]
    public void TouchMoveWallReleasesOnAThrowingExecute()
    {
        TouchAbility ability = new(null, holder: EngineFixture.Engine, abilityId: AbilityId.Healing);
        (FastBattleUnit source, CombatObject target) = WallPair();
        ExpectReleased(() => ability.FastBattleValidateMoveOutsideWall(source, target: target));
    }

    [Fact]
    public void StrikeMoveWallReleasesOnAThrowingExecute()
    {
        StrikeAbility ability = new(null, holder: EngineFixture.Engine);
        FastBattle battle = new(null!) { Holder = EngineFixture.Engine };
        BehindWall source = new(null) { Holder = EngineFixture.Engine, Combat = battle };
        source.SetUnit(new StrikeTroop { Holder = EngineFixture.Engine });
        CombatObject target = new(null) { Holder = EngineFixture.Engine };
        FastBattleCommand command = new(AbilityId.Strike) { Target = target };
        ExpectReleased(() => ability.FastBattleExecuteCombatCommand(source, command));
    }

    [Fact]
    public void RoundAttackMoveWallReleasesOnAThrowingExecute()
    {
        RoundAttackAbility ability = new(null, holder: EngineFixture.Engine);
        FastBattle battle = new(null!) { Holder = EngineFixture.Engine };
        SecondWall source = new(null) { Holder = EngineFixture.Engine, Combat = battle };
        source.SetUnit(new StrikeTroop { Holder = EngineFixture.Engine });
        CombatObject target = new(null) { Holder = EngineFixture.Engine };
        FastBattleCommand command = new(AbilityId.RoundAttack) { Target = target };
        ExpectReleased(() => ability.FastBattleExecuteCombatCommand(source, command));
    }

    // The argument throw happens after new and before AddEvent. The creator reference ends.
    [Fact]
    public void Fold559TokenArgumentThrowReleases()
    {
        UnitSpellTokenEvent? tokenEvent = null;
        _ = Assert.Throws<InvalidOperationException>(() =>
        {
            _ = RefCountedInitialization.Run(
                () => new UnitSpellTokenEvent(null),
                initialize: built =>
                {
                    tokenEvent = built;
                    built.Holder = EngineFixture.Engine;
                    _ = ThrowingMana();
                });
        });
        Assert.NotNull(tokenEvent);
        Assert.Equal(0, tokenEvent.RefCount);
    }

    // WebAbility and the other create-execute-release sites call this helper. Logging takes one
    // reference and the helper ends the creator reference, on the success path and on a throw.
    [Fact]
    public void Fold559ExecuteThrowReleasesTheCreatorReference()
    {
        AssertLogbookAndCreator(throwFromExecute: true);
        AssertLogbookAndCreator(throwFromExecute: false);
    }

    // A spell id from the damage branch cannot become an exclusive action. The built action is released.
    [Fact]
    public void Fold559WrongBranchCastReleasesAndThrowsInvalidCast()
    {
        CombatSpell spell = new(null, holder: EngineFixture.Engine, spellId: SpellId.Fireball);
        CombatObject source = new(null) { Holder = EngineFixture.Engine };
        CombatObject target = new(null) { Holder = EngineFixture.Engine };
        CombatAction? built = null;
        using (RefCountedInitialization.Observe(value =>
        {
            if (value is CombatAction action)
            {
                built = action;
            }
        }))
        {
            InvalidCastException error = Assert.Throws<InvalidCastException>(() =>
                spell.CreateCombatAction<ExclusiveCombatSpellCombatAction>(source, target, chargeMana: false));
            Assert.StartsWith("Unable to cast object of type", error.Message);
        }

        Assert.NotNull(built);
        Assert.Equal(0, built.RefCount);
    }

    // Nested Run names each object in order. The helper keeps no object after it returns.
    [Fact]
    public void Fold559NestedRunNamesTheOuterAction()
    {
        CombatAction outer = new UpdateHeaderCombatAction(null!);
        CombatAction inner = new UpdateHeaderCombatAction(null!);
        List<CombatAction> seen = [];
        using (RefCountedInitialization.Observe(value =>
        {
            if (value is CombatAction action)
            {
                seen.Add(action);
            }
        }))
        {
            _ = Assert.Throws<InvalidOperationException>(() =>
            {
                _ = RefCountedInitialization.Run(outer, hold =>
                {
                    _ = hold;
                    _ = RefCountedInitialization.Run(inner, innerHold =>
                    {
                        _ = innerHold;
                        throw new InvalidOperationException("inner");
                    });
                });
            });
        }

        Assert.Equal(2, seen.Count);
        Assert.Same(outer, seen[0]);
        Assert.Same(inner, seen[1]);
        Assert.Equal(0, outer.RefCount);
        Assert.Equal(0, inner.RefCount);
    }

    private static void AssertLogbookAndCreator(bool throwFromExecute)
    {
        Battle battle = new(null) { Holder = EngineFixture.Engine };
        battle.SetLogCombatActions(1);
        CountedAction action = new(throwFromExecute) { Holder = EngineFixture.Engine };
        if (throwFromExecute)
        {
            _ = Assert.Throws<InvalidOperationException>(() => RefCountedInitialization.HandOffAndRelease(action, handOff: () => battle.ExecuteCombatAction(action)));
        }
        else
        {
            RefCountedInitialization.HandOffAndRelease(action, handOff: () => battle.ExecuteCombatAction(action));
        }

        Assert.Equal(1, action.ReleaseCalls);
        Assert.Equal(1, action.RefCount);
        battle.Logbook!.Actions.Clear();
        Assert.Equal(2, action.ReleaseCalls);
        Assert.Equal(0, action.RefCount);
    }

    private static int ThrowingMana() => throw new InvalidOperationException("mana");

    private static void SpellTarget(Spell spell)
        => ExpectReleased(() => spell.CreateCombatAction(Source(), target: null!, chargeMana: false));

    private static void ExpectReleased(Action act)
    {
        CombatAction? built = null;
        using (RefCountedInitialization.Observe(value =>
        {
            if (value is CombatAction action)
            {
                built = action;
            }
        }))
        {
            _ = Assert.ThrowsAny<Exception>(act);
        }

        Assert.NotNull(built);
        Assert.Equal(0, built.RefCount);
    }

    private static CombatObject Source() => new(null) { Holder = EngineFixture.Engine };

    private static TacticalBattleUnit Unit()
    {
        TacticalBattleUnit unit = new(null) { Holder = EngineFixture.Engine };
        unit.SetUnit(new Troop(null) { Holder = EngineFixture.Engine });
        return unit;
    }

    private static TacticalBattleUnit StrikeUnit()
    {
        TacticalBattleUnit unit = new(null) { Holder = EngineFixture.Engine };
        unit.SetUnit(new StrikeTroop { Holder = EngineFixture.Engine });
        return unit;
    }

    private static StrikeAbility StrikeOnPack()
        => EngineFixture.Engine.GamePack.AbilityControl.GetAbility<StrikeAbility>(AbilityId.Strike);

    private static Battle BattleWithThrowingUnit()
    {
        Battle battle = new(null) { Holder = EngineFixture.Engine };
        TurnThrows unit = new(null) { Holder = EngineFixture.Engine, Combat = battle };
        battle.CombatData.AddObject(unit);
        return battle;
    }

    private static (FastBattleUnit Source, CombatObject Target) WallPair()
    {
        FastBattle battle = new(null!) { Holder = EngineFixture.Engine };
        BehindWall source = new(null) { Holder = EngineFixture.Engine, Combat = battle };
        CombatObject target = new(null) { Holder = EngineFixture.Engine };
        return (source, target);
    }

    private sealed class CountedAction(bool throwFromExecute) : CombatAction(null!)
    {
        public int ReleaseCalls { get; private set; }

        public override int Release()
        {
            ReleaseCalls += 1;
            return base.Release();
        }

        protected override void ExecuteCore(Battle combat)
        {
            _ = combat;
            if (throwFromExecute)
            {
                throw new InvalidOperationException("execute");
            }
        }
    }

    private sealed class StrikeSource(CustomNode? owner) : CombatObject(owner)
    {
        public override bool GetAbilityEnabled(AbilityId abilityId) => abilityId == AbilityId.Strike;

        public override int GetAttack() => 4;

        public override int GetDamage() => 4;
    }

    private sealed class RoleThrows(CustomNode? owner) : CombatObject(owner)
    {
        public override int ExecuteDamageRole(int attack, int damage, DamageTypes damageTypes)
        {
            _ = attack;
            _ = damage;
            _ = damageTypes;
            throw new InvalidOperationException("generate");
        }

        public override int ExecuteDamageRole(int attack, int damage, DamageTypes damageTypes, int damageMode)
        {
            _ = attack;
            _ = damage;
            _ = damageTypes;
            _ = damageMode;
            throw new InvalidOperationException("generate");
        }
    }

    private sealed class TurnThrows(CustomNode? owner) : CombatObject(owner)
    {
        public override void NewTurn(byte combatPlayerIndex)
        {
            _ = combatPlayerIndex;
            throw new InvalidOperationException("turn");
        }

        public override void NewRound() => throw new InvalidOperationException("round");
    }

    private sealed class StrikeTroop : Troop
    {
        public StrikeTroop()
            : base(null)
        {
        }

        public override int GetAttack() => 4;

        public override int GetDamage() => 4;

        public override bool GetAbilityEnabled(AbilityId abilityId) => abilityId == AbilityId.Strike;
    }

    private sealed class HoldingStrike : StrikeAbility, IMeleeStrikeHolder
    {
        public HoldingStrike()
            : base(null, holder: EngineFixture.Engine)
        {
        }

        public void HoldStrike(StrikeCombatAction action) => _ = action;
    }

    private sealed class BehindWall(CustomNode? owner) : FastBattleUnit(owner)
    {
        public override bool FastBattleBehindWall() => true;

        public override bool FastBattleWallInBetween(int target)
        {
            _ = target;
            return true;
        }
    }

    // The shared wall check runs first and sees a unit that is not behind the wall. The round
    // attack's own copy then sees one that is, and that copy is the action under test.
    private sealed class SecondWall(CustomNode? owner) : FastBattleUnit(owner)
    {
        private int _behindChecks;

        public override bool FastBattleBehindWall()
        {
            _behindChecks += 1;
            return _behindChecks > 1;
        }

        public override bool FastBattleWallInBetween(int target)
        {
            _ = target;
            return true;
        }
    }
}
