// Translated from AoWE.pas.
using Aow.Engine;

using Aow.Engine.Nodes;

using Aow.Game.Combat;
using Aow.Game.Combat.Actions;

using Aow.Game.Units;

using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.Magic.Abilities;

public class TurnUndeadAbility : TouchAbility
{
    // AoWAb.PAS:3121
    public TurnUndeadAbility(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, abilityId: AbilityId.TurnUndead)
    {
        SelectionTypes = AbilitySelectionTypes.Unit | AbilitySelectionTypes.HeadItem | AbilitySelectionTypes.TorsoItem | AbilitySelectionTypes.DefenseItem | AbilitySelectionTypes.RingItem | AbilitySelectionTypes.UseItem | AbilitySelectionTypes.Editor;
        AbilityName = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.TurnUndeadText);
        AbilityType = AbilityType.Combat;
    }

    // AoWAb.PAS:3191
    public override string GetName(AbilityOwner? owner) => GetLevelName(GetLevel(owner));

    // AoWAb.PAS:3146
    public override int GetLevel(AbilityOwner? owner)
    {
        if (owner is not null)
        {
            MultiLevelAbilityData? data = GetData(owner);
            return data is not null ? data.Level : 0;
        }
        else
        {
            return 0;
        }
    }

    // AoWAb.PAS:3213
    public override int GetSkillPoints(AbilityOwner owner)
    {
        int result = GetLevel(owner);
        return result * 5;
    }

    // AoWAb.PAS:3374
    public override bool FastBattleExecuteCombatCommand(FastBattleUnit source, FastBattleCommand command)
    {
        // The prefetch that made the command set its target.
        CombatObject target = command.Target!;
        FastBattleValidateMoveOutsideWall(source, target);
        TurnUndeadCombatAction action = CreateTurnUndeadCombatAction(source, target);
        RefCountedInitialization.HandOffAndRelease(action, handOff: () =>
        {
            source.Combat.ExecuteCombatAction(action);
            if (target.GetEnabled())
            {
                StrikeCombatAction? strike = CombatObject.CreateStrikeCombatAction(target, target: source, defensive: true);
                if (strike is not null)
                {
                    RefCountedInitialization.HandOffAndRelease(strike, handOff: () => source.Combat.ExecuteCombatAction(strike));
                }
            }
        });
        return true;
    }

    // AoWAb.PAS:3204
    public override bool CanExpand(AbilityOwner owner) => (owner.GetAbilitySelectionTypes() & SelectionTypes) != AbilitySelectionTypes.None && GetLevel(owner) < 4;

    // AoWAb.PAS:3199
    public override int ExpandCost(AbilityOwner owner)
    {
        int result = GetLevel(owner);
        return result < 4 ? 5 : 0;
    }

    // AoWAb.PAS:3195
    public override string ExpandName(AbilityOwner owner) => GetLevelName(GetLevel(owner) + 1);

    // AoWAb.PAS:3217
    public override bool Expand(AbilityOwner owner)
    {
        bool result = false;
        MultiLevelAbilityData? data = GetData(owner);
        if (data is null)
        {
            data = new MultiLevelAbilityData(null)
            {
                Holder = CreationHolder(),
                LevelAbilityId = (ushort)AbilityId.Value,
                Level = 1
            };
            SetAbility(owner, index: AbilityId, value: 1);
            owner.AddAbilityData(data);
            return true;
        }
        else
        {
            if (data.Level != 4)
            {
                result = true;
                data.Level = (byte)(data.Level + 1);
            }
        }

        return result;
    }

    // AoWAb.PAS:3238
    public override bool Remove(AbilityOwner owner)
    {
        MultiLevelAbilityData? data = GetData(owner);
        if (data is not null)
        {
            if (data.Level == 1)
            {
                SetAbility(owner, index: AbilityId, value: 0);
                owner.RemoveAbilityData(data);
            }
            else
            {
                data.Level = (byte)(data.Level - 1);
            }
        }
        else
        {
            SetAbility(owner, index: AbilityId, value: 0);
            return false;
        }

        return true;
    }

    // AoWAb.PAS:3293
    public override int GetDamageValue(Troop attacker, Troop defender)
    {
        if (CanTouchUnit(attacker, target: defender) && !defender.GetImmunityTypes().Contains(DamageTypes.NonSpecific))
        {
            float probability = TouchRoleProbability(attacker, target: defender);
            return Round((double)((double)defender.GetHitPoints() * probability) * 100);
        }
        else
        {
            return 0;
        }
    }

    // AoWAb.PAS:3305
    public override void GetDamageValues(Troop attacker, Troop defender, WallSituation wallSituation, ref AbilityDamageValues damageValues)
    {
        if (wallSituation == WallSituation.None && CanTouchUnit(attacker, target: defender) && !defender.GetImmunityTypes().Contains(DamageTypes.NonSpecific))
        {
            float probability = TouchRoleProbability(attacker, target: defender);
            int hitPoints = defender.GetHitPoints();
            damageValues.SourceCost = hitPoints;
            damageValues.SourceDamage = Round((double)((double)hitPoints * probability) * 100);
            int unitStrikeDamageValue = Troop.UnitStrikeDamageValue(defender, target: attacker);
            damageValues.TargetDamage = Round(unitStrikeDamageValue * ((double)1 - probability));
            int statisticsToMaxDamage = AbilityRules.StatisticsToMaxDamage(protectionTypes: attacker.GetProtectionTypes(), damageTypes: GetEngine().GamePack.AbilityControl.GetAbility<StrikeAbility>(AbilityId.Strike).GetDamageTypes(defender), immunityTypes: attacker.GetImmunityTypes(), damage: defender.GetDamage());
            damageValues.TargetCost = statisticsToMaxDamage;
            damageValues.DamageTypes = DamageTypes.Holy;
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

    // AoWAb.PAS:3168
    public override void GetOffensiveStrength(AbilityOwner? owner, ref int strength, ref DamageTypes types)
    {
        if (owner is Troop troop)
        {
            int damage = GetTurnUndeadDamage(GetLevel(troop));
            if (damage > 5)
            {
                damage = 5;
            }

            strength = Round(troop.GetAttack() * 4 * damage * 0.1);
            // { Original reports death damage here, although the attack deals holy damage. }
            types = DamageTypes.Death;
        }
    }

    // The prediction does not test the immunity, and the damage is holy (AoWAb.PAS:3331).
    public override bool FastBattleCanDecide(FastBattleCommand command)
        => command.Target?.GetImmunityTypes().Contains(DamageTypes.Holy) != true;

    // AoWAb.PAS:3331
    public override void FastBattleGetDamageValues(CombatObject attacker, CombatObject defender, WallSituation wallSituation, ref AbilityDamageValues damageValues)
    {
        if (wallSituation == WallSituation.None && CanTouch(attacker, target: defender) && attacker is CombatUnit attackerUnit)
        {
            float probability = CombatTouchRoleProbability(attackerUnit, target: defender);
            int hitPoints = defender.HitPoints;
            damageValues.SourceCost = hitPoints;
            damageValues.SourceDamage = Round((double)((double)hitPoints * probability) * 100);
            int strikeDamageValue = CombatObject.StrikeDamageValue(defender, target: attacker);
            damageValues.TargetDamage = Round(strikeDamageValue * ((double)1 - probability));
            int statisticsToMaxDamage = AbilityRules.StatisticsToMaxDamage(protectionTypes: attacker.GetProtectionTypes(), immunityTypes: attacker.GetImmunityTypes(), damageTypes: CombatObject.MeleeDamageTypes(defender), damage: defender.GetDamage());
            damageValues.TargetCost = statisticsToMaxDamage;
            damageValues.DamageTypes = DamageTypes.Holy;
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

    // AoWAb.PAS:3282
    public override void GetCombatInfo(AbilityOwner? owner, ref AbilityCombatInfo info)
    {
        int level = GetLevel(owner);
        int touchAttack = GetTouchAttack(level);
        info.Attack = (sbyte)touchAttack;
        int turnUndeadDamage = GetTurnUndeadDamage(level);
        info.Damage = (sbyte)turnUndeadDamage;
        info.DamageTypes = DamageTypes.Holy;
        info.RepeatCount = 1;
        info.TargetTypes = CombatTargetTypes.Enemy;
    }

    // AoWAb.PAS:3260
    public override int GetTouchAttack(int level)
    {
        return level switch
        {
            1 => 4,
            2 => 5,
            3 => 6,
            4 => 7,
            _ => 4,
        };
    }

    // AoWAb.PAS:3137
    public override bool CanTouch(CombatObject source, CombatObject target)
    {
        bool result = base.CanTouch(source, target);
        return result
            ? source is CombatUnit && target is CombatUnit targetUnit && targetUnit.Troop.GetUnitType() is UnitType.Humanoid or UnitType.Creature && ((ushort)targetUnit.Troop.GetRace() == 11 || targetUnit.Troop.GetAbilityEnabled(AbilityId.Animated))
            : result;
    }

    // AoWAb.PAS:3130
    public override bool CanTouchUnit(Troop source, Troop target)
    {
        bool result = base.CanTouchUnit(source, target);
        if (result)
        {
            UnitType unitType = target.GetUnitType();
            return unitType is UnitType.Humanoid or UnitType.Creature && ((ushort)target.GetRace() == 11 || target.GetAbilityEnabled(AbilityId.Animated));
        }

        return result;
    }

    // AoWAb.PAS:3181
    public string GetLevelName(int level)
    {
        return level switch
        {
            0 => AbilityRules.TranslateResourceString(GetEngine(), S: GameText.TurnUndeadText),
            1 => $"{AbilityRules.TranslateResourceString(GetEngine(), S: GameText.TurnUndeadText)} I",
            2 => $"{AbilityRules.TranslateResourceString(GetEngine(), S: GameText.TurnUndeadText)} II",
            3 => $"{AbilityRules.TranslateResourceString(GetEngine(), S: GameText.TurnUndeadText)} III",
            4 => $"{AbilityRules.TranslateResourceString(GetEngine(), S: GameText.TurnUndeadText)} IV",
            _ => "",
        };
    }

    // AoWAb.PAS:3271
    public int GetTurnUndeadDamage(int level)
    {
        return level switch
        {
            1 => 4,
            2 => 5,
            3 => 6,
            4 => 7,
            _ => 0,
        };
    }

    // AoWAb.PAS:3356. Draws the random value the touch event used to draw, then builds the action.
    public override CombatAction CreateTouchMoveCombatAction(CombatUnit source, CombatUnit target)
    {
        GetEngine().Random.Seed = GetEngine().StrategicMap.Random(16777215);
        return CreateTurnUndeadCombatAction(source, target: target);
    }

    public TurnUndeadCombatAction CreateTurnUndeadCombatAction(CombatObject source, CombatObject target)
    {
        // { These eliminated copies preserve the original saved registers. }
        TurnUndeadCombatAction action = new(null);
        return RefCountedInitialization.Run(action, initialize: () =>
        {
            action.Holder = CreationHolder();
            if (HitChance.HitRole(source.GetAttack() - target.GetDefense(), engine: GetEngine()))
            {
                int level = source.GetAbilityLevel(AbilityId);
                action.Generate(damage: GetTurnUndeadDamage(level), source: source, target: target, attack: GetTouchAttack(level), damageTypes: DamageTypes.Holy, damageMode: 1);
            }
            else
            {
                action.SourceId = source.Id;
                action.TargetId = target.Id;
            }
        });
    }

    // AoWAb.PAS:3164
    public override EngineClass AbilityDataClass() => AbilityRules.MultiLevelDataClass;

    public MultiLevelAbilityData? GetData(AbilityOwner owner) => owner.FindAbilityData<MultiLevelAbilityData>(AbilityId);

}
