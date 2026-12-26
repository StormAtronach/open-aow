// Translated from CombatSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Combat;
using Aow.Game.Combat.Actions;

using Aow.Game.Magic.Abilities;

using Aow.Game.Units;
using Aow.Rtl.Host;

namespace Aow.Game.Magic.Spells;

// inherited combat statistics, damage mode
public class MindDecay : CombatSpell
{
    // CombatSpells.pas:1190
    public MindDecay(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.MindDecay)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_mindDecayText);
        SpellCombatInfo spellCombatInfo = CombatInfo;
        spellCombatInfo.Attack = 5;
        spellCombatInfo.Damage = 0;
        spellCombatInfo.DamageTypes = DamageTypes.NonSpecific;
        spellCombatInfo.RepeatCount = 1;
        spellCombatInfo.Range = 12;
        spellCombatInfo.Radius = 3;

        CombatInfo = spellCombatInfo;
    }

    // CombatSpells.pas:1207
    public override CombatAction CreateCombatAction(CombatObject source, CombatObject target, bool chargeMana)
    {
        MindDecayCombatAction action = new(null);
        return RefCountedInitialization.Run(action, initialize: () =>
        {
            action.Holder = CreationHolder();
            action.SourceId = source.Id;
            action.TargetId = target.Id;
            action.SpellId = SpellId;
            if (chargeMana)
            {
                action.ManaCost = GetCastingManaWithOriginalSlip();
            }

            // A possessed body has no will of its own, so the spell finds nothing to consume (deviations.md section 233).
            bool isPossessed = !GateSwitches.EmulateOriginalBugs && target.GetAbilityEnabled(AbilityId.Possessed);
            if (!isPossessed && target is CombatUnit targetUnit && targetUnit.Troop.GetUnitType() != UnitType.Machine && targetUnit.Troop.GetRace() != 11 && !targetUnit.Troop.GetAbilityEnabled(AbilityId.Animated) && targetUnit.Troop is not Leader)
            {
                int resistance = target.GetResistance();
                action.Succeeded = HitChance.HitRole(CombatInfo.Attack - resistance, engine: GetEngine());
            }
        });
    }

    private static readonly string s_mindDecayText = "Mind Decay";
}
