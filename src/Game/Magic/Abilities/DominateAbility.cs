// Translated from AoWE.pas.
using Aow.Engine.Nodes;

namespace Aow.Game.Magic.Abilities;

public class DominateAbility : CommandAbility
{
    // AoWAb.PAS:5321
    public DominateAbility(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        AbilityId = AbilityId.Dominate;
        AbilityName = AbilityRules.TranslateResourceString(GetEngine(), S: s_dominateText);
        CommandedAbilityId = AbilityId.Dominated;
        SelectionTypes = AbilitySelectionTypes.Unit;
    }

    // AoWAb.PAS:5329
    public override int GetTouchAttack(int level) => 6;

    private static readonly string s_dominateText = "Dominate";
}
