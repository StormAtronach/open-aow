// Translated from PassiveAb.pas.
using Aow.Engine.Nodes;

namespace Aow.Game.Magic.Abilities.Passive;

// inherited name, ability ID, selection types, ability type
public class ResurrectedAbility : AdjustableAbility
{
    // PassiveAb.pas:892
    public ResurrectedAbility(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, abilityId: AbilityId.Resurrected)
    {
        AbilityName = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.ResurrectedText);
        AbilityType = AbilityType.Handicap;
        SelectionTypes = AbilitySelectionTypes.None;
    }
}
