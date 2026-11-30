// Translated from PassiveAb.pas.
using Aow.Engine.Nodes;

namespace Aow.Game.Magic.Abilities.Passive;

// (name, ID, selection types, ability type.)
public class ConcealmentEnchantment : UnitEnchantmentAbility
{
    // PassiveAb.pas:1287
    public ConcealmentEnchantment(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        AbilityName = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.ConcealmentText);
        AbilityId = AbilityId.ConcealmentEnchantment;
    }
}
