#nullable disable warnings
// Translated from CombatSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Combat;
using Aow.Game.Combat.Actions;

using Aow.Game.Magic.Abilities;

using Aow.Game.Units;

namespace Aow.Game.Magic.Spells;

// inherited combat statistics, damage mode
public class TurnUndead : CombatSpell
{
    // CombatSpells.pas:888
    public TurnUndead(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.TurnUndead)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.TurnUndeadText);
        DamageMode = 1;
        SpellCombatInfo spellCombatInfo = CombatInfo;
        spellCombatInfo.Attack = 6;
        spellCombatInfo.Damage = 5;
        spellCombatInfo.DamageTypes = DamageTypes.Holy;
        spellCombatInfo.RepeatCount = 1;
        spellCombatInfo.Range = 12;

        CombatInfo = spellCombatInfo;
    }

    // CombatSpells.pas:905
    public override CombatAction CreateCombatAction(CombatObject? source, CombatObject target, bool chargeMana)
    {
        TurnUndeadSpellCombatAction action = new(null);
        return RefCountedInitialization.Run(action, initialize: () =>
        {
            action.Holder = CreationHolder();
            action.SpellId = SpellId;
            action.SourceId = source.Id;
            action.TargetId = target.Id;
            if (chargeMana)
            {
                action.ManaCost = BaseManaCost;
            }

            if (target is CombatUnit targetUnit && targetUnit.Troop.GetUnitType() is UnitType.Humanoid or UnitType.Creature && (targetUnit.Troop.GetRace() == 11 || targetUnit.Troop.GetAbilityEnabled(AbilityId.Animated)))
            {
                action.Generate(source, target, CombatInfo.Attack, CombatInfo.Damage, CombatInfo.DamageTypes, DamageMode);
            }
        });
    }

    // CombatSpells.pas:922
    public override void FastBattleGetDamageValues(CombatObject source, CombatObject target, WallSituation wallSituation, ref AbilityDamageValues values)
    {
        if (target is CombatUnit targetUnit && targetUnit.Troop.GetUnitType() is UnitType.Humanoid or UnitType.Creature && (targetUnit.Troop.GetRace() == 11 || targetUnit.Troop.GetAbilityEnabled(AbilityId.Animated)))
        {
            base.FastBattleGetDamageValues(source, target, wallSituation, ref values);
        }
        else
        {
            values.SourceDamage = 0;
            values.SourceCost = 0;
            values.TargetDamage = 0;
            values.TargetCost = 0;
            values.DamageTypes = DamageTypes.None;
        }
    }
}
