#nullable disable warnings
// Translated from Storms.pas.
using Aow.Engine.Nodes;

using Aow.Game.Draw.Animations;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Magic.Spells;

public class LightningStormSpell : StormSpell
{
    // Storms.pas:1014
    public LightningStormSpell(CustomNode? owner, EngineObject holder) : base(owner, holder: holder)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: GameTables.LightningStormText);
        SpellId = SpellId.LightningStorm;
        BaseManaCost = 5;
        SpellLevel = 3;
        MagicSphere = MagicSphere.Air;
    }

    // Storms.pas:1024
    public override Storm CreateStorm() => new LightningStorm(null) { Holder = CreationHolder() };
}
