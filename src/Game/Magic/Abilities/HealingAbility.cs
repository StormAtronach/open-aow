// Translated from AoWE.pas.
using Aow.Engine;

using Aow.Engine.Nodes;

using Aow.Game.Combat;
using Aow.Game.Combat.Actions;
using Aow.Game.Session;
using Aow.Game.Units;

using static Aow.Rtl.DelphiRandom;
using static Aow.Rtl.DelphiTextCompare;

namespace Aow.Game.Magic.Abilities;

public class HealingAbility : TouchAbility
{
    // AoWAb.PAS:3616
    public HealingAbility(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, abilityId: AbilityId.Healing)
    {
        AbilityName = AbilityRules.TranslateResourceString(GetEngine(), S: s_healingText);
        SelectionTypes = AbilitySelectionTypes.Unit | AbilitySelectionTypes.UseItem | AbilitySelectionTypes.Editor;
        AbilityType = AbilityType.Enhancement;
    }

    // AoWAb.PAS:3663
    public override string GetName(AbilityOwner? owner)
    {
        if (owner is null || GetEnabled(owner))
        {
            return AbilityName;
        }
        else
        {
            string used = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.UsedText);
            return $"{AbilityName} ({LowerCase(used)})";
        }
    }

    // AoWAb.PAS:3640
    public override bool GetEnabled(AbilityOwner owner)
    {
        bool result = owner.GetAbilitySetAt(AbilityId);
        if (result)
        {
            HealingAbilityData? data = GetData(owner);
            return data is null || data.Enabled;
        }

        return result;
    }

    // AoWAb.PAS:3624
    public override AbilityControlTypes GetControlType(AbilityOwner owner) => AbilityControlTypes.Action | AbilityControlTypes.CombatAction;

    // AoWAb.PAS:3801
    public override void FastBattlePrefetchCombatCommands(FastBattleCommandList commands)
    {
        AbilityDamageValues values = default;
        for (int i = 0, last = commands.SourceSide.GetCount() - 1; i <= last; i++)
        {
            CombatObject target = commands.SourceSide.GetObjects(i);
            if (target.GetEnabled() && CanTouch(commands.Source, target))
            {
                FastBattleGetDamageValues(commands.Source, defender: target, wallSituation: WallSituation.None, damageValues: ref values);
                if (values.SourceDamage != 0)
                {
                    FastBattleCommand command = new(AbilityId)
                    {
                        Target = target,
                        SourceDamageValue = values.SourceDamage,
                        TargetDamageValue = 0,
                        ExpectedDamageValue = AbilityRules.DamageValueToDamageEvaluation(values.SourceDamage, targetDamageValue: 0, commands.Source, target),
                        MoveCost = 0
                    };
                    commands.Add(command);
                }
            }
        }
    }

    // AoWAb.PAS:3789
    public override bool FastBattleExecuteCombatCommand(FastBattleUnit source, FastBattleCommand command)
    {
        // The prefetch that made the command set its target.
        CombatObject target = command.Target!;
        FastBattleValidateMoveOutsideWall(source, target);
        HealingCombatAction action = CreateHealingCombatAction(source, target);
        RefCountedInitialization.HandOffAndRelease(action, handOff: () => source.Combat.ExecuteCombatAction(action));
        return true;
    }

    // AoWAb.PAS:3654
    public override void NewTurn(AbilityOwner owner, PlayerId player)
    {
        if (owner is Troop troop && troop.Player == player)
        {
            SetEnabled(owner, isEnabled: true);
        }
    }

    // AoWAb.PAS:3827
    public override bool Activate(AbilityOwner owner, ref string reason)
    {
        if (CanActivate(owner, ref reason))
        {
            Troop? troop = owner as Troop;
            UnitSelectionActivation info = RefCountedInitialization.Run(
                () => new UnitSelectionActivation(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.AbilityId = AbilityId;
                    built.UnitId = troop is not null ? troop.UnitId : 0;
                });
            RefCountedInitialization.HandOffAndRelease(info, handOff: () =>
            {
                HealingUnitSelector selector = RefCountedInitialization.Run(
                    () => new HealingUnitSelector(this),
                    initialize: built =>
                    {
                        string healing = AbilityRules.TranslateResourceString(GetEngine(), S: s_healingText);
                        built.Caption = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.SelectUnitFormat), arguments: [healing]);
                        if (troop is not null)
                        {
                            if (troop.Owner is IHeroHolder)
                            {
                                using UnitUserList empty = new(null) { Holder = CreationHolder() };
                                built.Setup(troop, empty.Units);
                            }
                            else
                            {
                                built.Setup(troop, units: troop.OwnerUnits);
                            }
                        }
                    });
                // { Original omits Selector.Release here. The port ends the creator reference after the handoff. }
                RefCountedInitialization.HandOffAndRelease(selector, handOff: () => info.SetUnitSelector(selector));
                GetEngine().StrategicMap.OnAbilityActivated(info);
            });
            return true;
        }
        else
        {
            return false;
        }
    }

    // AoWAb.PAS:3670
    public override bool Remove(AbilityOwner owner)
    {
        bool result = base.Remove(owner);
        if (result)
        {
            owner.RemoveAbilityDataId(AbilityId);
        }

        return result;
    }

    // AoWAb.PAS:3707
    public override int GetDamageValue(Troop attacker, Troop defender)
    {
        if (!defender.GetImmunityTypes().Contains(DamageTypes.NonSpecific))
        {
            int result = defender.GetHits() - defender.GetHitPoints();
            if (result > 5)
            {
                result = 5;
            }

            return result * 100;
        }

        return 0;
    }

    // AoWAb.PAS:3718
    public override void GetDamageValues(Troop attacker, Troop defender, WallSituation wallSituation, ref AbilityDamageValues damageValues)
    {
        if (wallSituation == WallSituation.None && !defender.GetImmunityTypes().Contains(DamageTypes.NonSpecific))
        {
            int hits = defender.GetHits();
            int hitPoints = defender.GetHitPoints();
            damageValues.SourceCost = hits - hitPoints;
            if (damageValues.SourceCost > 5)
            {
                damageValues.SourceCost = 5;
            }

            damageValues.SourceDamage = damageValues.SourceCost * 100;
            damageValues.TargetDamage = 0;
            damageValues.TargetCost = 0;
            damageValues.DamageTypes = DamageTypes.NonSpecific;
        }
        else
        {
            damageValues.SourceDamage = 0;
            damageValues.SourceCost = 0;
            damageValues.TargetDamage = 0;
            damageValues.TargetCost = 0;
            damageValues.DamageTypes = DamageTypes.None;
        }
    }

    // AoWAb.PAS:3738
    public override void FastBattleGetDamageValues(CombatObject attacker, CombatObject defender, WallSituation wallSituation, ref AbilityDamageValues damageValues)
    {
        if (wallSituation == WallSituation.None && CanTouch(attacker, target: defender))
        {
            int hitPoints = GetHealHitPoints(defender);
            damageValues.SourceCost = hitPoints;
            damageValues.SourceDamage = hitPoints * 100;
            damageValues.TargetDamage = 0;
            damageValues.TargetCost = 0;
            damageValues.DamageTypes = DamageTypes.NonSpecific;
        }
        else
        {
            damageValues.SourceDamage = 0;
            damageValues.SourceCost = 0;
            damageValues.TargetDamage = 0;
            damageValues.TargetCost = 0;
            damageValues.DamageTypes = DamageTypes.None;
        }
    }

    // AoWAb.PAS:3702
    public override void GetCombatInfo(AbilityOwner? owner, ref AbilityCombatInfo info)
    {
        base.GetCombatInfo(owner, ref info);
        info.TargetTypes = CombatTargetTypes.Friend;
    }

    // AoWAb.PAS:3693
    public override bool CanTouch(CombatObject source, CombatObject target)
    {
        bool result = base.CanTouch(source, target);
        return result
            ? source is CombatUnit && target is CombatUnit targetUnit && targetUnit.Troop.GetUnitType() is UnitType.Humanoid or UnitType.Creature && (target.GetHits() != target.HitPoints || target.GetAbilityEnabled(AbilityId.Poisoned) || target.GetAbilityEnabled(AbilityId.HolyFear) || target.GetAbilityEnabled(AbilityId.Panicked))
            : result;
    }

    // AoWAb.PAS:3685
    public override bool CanTouchUnit(Troop source, Troop target)
    {
        bool result = base.CanTouchUnit(source, target);
        if (result)
        {
            UnitType unitType = target.GetUnitType();
            return unitType is UnitType.Humanoid or UnitType.Creature && (target.GetHits() != target.GetHitPoints() || target.GetAbilityEnabled(AbilityId.Poisoned) || target.GetAbilityEnabled(AbilityId.HolyFear) || target.GetAbilityEnabled(AbilityId.Panicked));
        }

        return result;
    }

    // AoWAb.PAS:3628
    public void SetEnabled(AbilityOwner owner, bool isEnabled)
    {
        HealingAbilityData? data = GetData(owner);
        if (data is null)
        {
            data = new HealingAbilityData(null) { Holder = CreationHolder() };
            owner.AddAbilityData(data);
        }

        data.Enabled = isEnabled;
    }

    // AoWAb.PAS:3675
    public int GetHealHitPoints(CombatObject target)
    {
        int result = target.GetHits() - target.HitPoints;
        return result > 5 ? 5 : result;
    }

    // AoWAb.PAS:3680. The ranged event already drew its random value.
    public override CombatAction CreateRangedCombatAction(CombatUnit source, CombatUnit target)
        => CreateHealingCombatAction(source, target: target);

    // Draws the random value the touch event used to draw, then builds the action.
    public override CombatAction CreateTouchMoveCombatAction(CombatUnit source, CombatUnit target)
    {
        RandSeed = GetEngine().StrategicMap.Random(16777215);
        return CreateHealingCombatAction(source, target: target);
    }

    public HealingCombatAction CreateHealingCombatAction(CombatObject source, CombatObject target)
    {
        HealingCombatAction result = new(null);
        return RefCountedInitialization.Run(result, initialize: () =>
        {
            result.Holder = CreationHolder();
            result.Initialize(source.Id, targetId: target.Id);
        });
    }

    // AoWAb.PAS:3760
    public bool HealUnit(Troop troop)
    {
        bool result = false;
        if (troop.GetHits() != troop.GetHitPoints())
        {
            int hitPoints = troop.GetHits() - troop.GetHitPoints();
            if (hitPoints > 5)
            {
                hitPoints = 5;
            }

            troop.SetHitPoints((sbyte)(troop.GetHitPoints() + (sbyte)hitPoints));
            result = true;
        }

        if (troop.GetAbilityEnabled(AbilityId.Poisoned))
        {
            _ = troop.RemoveAbility(AbilityId.Poisoned);
            result = true;
        }

        if (troop.GetAbilityEnabled(AbilityId.HolyFear))
        {
            _ = troop.RemoveAbility(AbilityId.HolyFear);
            result = true;
        }

        if (troop.GetAbilityEnabled(AbilityId.Panicked))
        {
            _ = troop.RemoveAbility(AbilityId.Panicked);
            result = true;
        }

        troop.Changed();
        return result;
    }

    // AoWAb.PAS:3659
    public override EngineClass AbilityDataClass() => s_healingDataClass;

    public HealingAbilityData? GetData(AbilityOwner owner) => owner.FindAbilityData<HealingAbilityData>(AbilityId);

    private static readonly EngineClass s_healingDataClass = EngineClass.Of<HealingAbilityData>();
    private static readonly string s_healingText = "Healing";

}
