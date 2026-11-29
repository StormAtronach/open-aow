// Translated from AoWE.pas.
using Aow.Engine.Nodes;

namespace Aow.Game.Magic.Abilities;

public class SeducedAbility : CommandedAbility
{
    // AoWAb.PAS:5366
    public SeducedAbility(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        AbilityId = AbilityId.Seduced;
        AbilityName = AbilityRules.TranslateResourceString(GetEngine(), S: s_seducedText);
    }

    private static readonly string s_seducedText = "Seduced";
}
