#nullable disable warnings
// Translated from Storms.pas.
using Aow.Engine.Nodes;

using Aow.Game.Draw.Animations;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Magic.Spells;

public class DivineStormSpell : StormSpell
{
    // Storms.pas:954
    public DivineStormSpell(CustomNode? owner, EngineObject holder) : base(owner, holder: holder)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: GameTables.DivineStormText);
        SpellId = SpellId.DivineStorm;
        BaseManaCost = 5;
        SpellLevel = 4;
        MagicSphere = MagicSphere.Life;
    }

    // Storms.pas:964
    public override Storm CreateStorm() => new DivineStorm(null) { Holder = CreationHolder() };
}
