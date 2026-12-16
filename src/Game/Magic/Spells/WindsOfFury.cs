#nullable disable warnings
// Translated from CombatSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Combat;
using Aow.Game.Combat.Actions;

using Aow.Game.Magic.Abilities;
using Aow.Rtl;

namespace Aow.Game.Magic.Spells;

// inherited spell ID, combat statistics, damage mode
public class WindsOfFury : CombatSpell
{
    // CombatSpells.pas:1889
    public WindsOfFury(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.WindsOfFury)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_windsOfFuryText);
        SpellCombatInfo spellCombatInfo = CombatInfo;
        spellCombatInfo.Attack = 8;
        spellCombatInfo.Damage = 5;
        spellCombatInfo.DamageTypes = DamageTypes.Physical;
        spellCombatInfo.RepeatCount = 1;
        spellCombatInfo.Range = 12;

        CombatInfo = spellCombatInfo;
    }

    // CombatSpells.pas:1904
    public override CombatAction CreateCombatAction(CombatObject? source, CombatObject target, bool chargeMana)
    {
        CombatSpellCombatAction action = new(null);
        return RefCountedInitialization.Run(action, initialize: () =>
        {
            action.Holder = CreationHolder();
            action.SpellId = SpellId;
            if (target.GetAbilityEnabled(AbilityId.Flying) || target.GetAbilityEnabled(AbilityId.Floating))
            {
                action.Generate(source, target, attack: (CombatInfo.Attack + 2).TruncateToSByte(), CombatInfo.Damage, CombatInfo.DamageTypes);
            }
            else
            {
                action.Generate(source, target, CombatInfo.Attack, CombatInfo.Damage, CombatInfo.DamageTypes);
            }

            if (chargeMana && source is CombatUnit sourceUnit)
            {
                action.ManaCost = sourceUnit.Troop.CastingMana(this);
            }
        });
    }

    private static readonly string s_windsOfFuryText = "Winds Of Fury";
}
