// Translated from CombatSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Combat;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Magic.Spells;

// inherited combat statistics, damage mode
public class Vaporize : CombatSpell
{
    // CombatSpells.pas:1570
    public Vaporize(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_vaporizeText);
        SpellId = SpellId.Vaporize;
        DamageMode = 1;
        SpellCombatInfo spellCombatInfo = CombatInfo;
        spellCombatInfo.Attack = 7;
        spellCombatInfo.Damage = 5;
        spellCombatInfo.DamageTypes = DamageTypes.Physical;
        spellCombatInfo.RepeatCount = 1;
        spellCombatInfo.Range = 12;

        CombatInfo = spellCombatInfo;
    }

    private static readonly string s_vaporizeText = "Vaporize";
}
