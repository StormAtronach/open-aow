#nullable disable warnings
// Translated from Storms.pas.
using Aow.Engine.Nodes;

using Aow.Game.Draw.Animations;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Magic.Spells;

public class FireStormSpell : StormSpell
{
    // Storms.pas:939
    public FireStormSpell(CustomNode? owner, EngineObject holder) : base(owner, holder: holder)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: GameTables.FireStormText);
        SpellId = SpellId.FireStorm;
        BaseManaCost = 5;
        SpellLevel = 4;
        MagicSphere = MagicSphere.Fire;
    }

    // Storms.pas:949
    public override Storm CreateStorm() => new FireStorm(null) { Holder = CreationHolder() };
}
