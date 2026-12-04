// Translated from CombatSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Combat;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Magic.Spells;

// inherited spell ID, combat statistics, damage mode
public class SacrificialFlame : CombatSpell
{
    // CombatSpells.pas:1934
    public SacrificialFlame(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_sacrificialFlameText);
        SpellId = SpellId.SacrificialFlame;
        SpellCombatInfo spellCombatInfo = CombatInfo;
        spellCombatInfo.Attack = 8;
        spellCombatInfo.Damage = 5;
        spellCombatInfo.DamageTypes = DamageTypes.Fire;
        spellCombatInfo.RepeatCount = 1;
        spellCombatInfo.Range = 12;
        spellCombatInfo.Radius = 3;

        CombatInfo = spellCombatInfo;
    }

    public override StrikeTargets StrikeReach => StrikeTargets.Units | StrikeTargets.WoodenWalls | StrikeTargets.Structures | StrikeTargets.Terrain;

    private static readonly string s_sacrificialFlameText = "Sacrificial Flame";
}
