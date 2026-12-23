// Translated from AoWE.pas.
using Aow.Engine.Nodes;

namespace Aow.Game.Magic.Abilities;

public class EnhancementAbility : AdjustableAbility
{

    // AoWAb.PAS:922
    public EnhancementAbility(CustomNode? owner, EngineObject holder, AbilityId abilityId) : base(owner, holder: holder, abilityId: abilityId)
    {
        AbilityType = AbilityType.Enhancement;
        SelectionTypes = AbilitySelectionTypes.Unit;
    }
}
