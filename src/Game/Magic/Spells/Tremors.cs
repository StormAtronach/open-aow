// Translated from CombatSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Combat;

namespace Aow.Game.Magic.Spells;

// inherited combat statistics, damage mode
public class Tremors : CombatSpell
{
    // CombatSpells.pas:1404
    public Tremors(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        // { Original leaves this spell name untranslated. }
        SpellName = s_tremorsText;
        SpellId = SpellId.Tremors;
        SpellCombatInfo spellCombatInfo = CombatInfo;
        spellCombatInfo.Attack = 6;
        spellCombatInfo.Damage = 5;
        spellCombatInfo.DamageTypes = DamageTypes.Physical | DamageTypes.Wall;
        spellCombatInfo.RepeatCount = 1;
        spellCombatInfo.Range = -1;
        spellCombatInfo.Radius = 5;

        CombatInfo = spellCombatInfo;
    }

    public override StrikeTargets StrikeReach => StrikeTargets.GroundUnits | StrikeTargets.AllWalls | StrikeTargets.Structures | StrikeTargets.Terrain;

    private static readonly string s_tremorsText = "Tremors";
}
