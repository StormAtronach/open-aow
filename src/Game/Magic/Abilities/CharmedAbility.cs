// Translated from AoWE.pas.
using Aow.Engine.Nodes;

namespace Aow.Game.Magic.Abilities;

public class CharmedAbility : CommandedAbility
{
    // AoWAb.PAS:5333
    public CharmedAbility(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        AbilityId = AbilityId.Charmed;
        AbilityName = AbilityRules.TranslateResourceString(GetEngine(), S: s_charmedText);
    }

    private static readonly string s_charmedText = "Charmed";
}
