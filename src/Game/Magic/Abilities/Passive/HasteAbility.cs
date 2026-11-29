// Translated from PassiveAb.pas.
using Aow.Engine.Nodes;

namespace Aow.Game.Magic.Abilities.Passive;

// inherited name, ability ID, selection types, ability type
public class HasteAbility : UnitEnchantmentAbility
{
    // PassiveAb.pas:1021
    public HasteAbility(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        AbilityName = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.HasteText);
        AbilityId = AbilityId.Haste;
    }
}
