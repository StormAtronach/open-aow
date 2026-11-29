// Translated from PassiveAb.pas.
using Aow.Engine.Nodes;

namespace Aow.Game.Magic.Abilities.Passive;

// inherited name, ability ID, selection types, ability type
public class HolyChampionEnchantment : UnitEnchantmentAbility
{
    // PassiveAb.pas:1195
    public HolyChampionEnchantment(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        AbilityName = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.HolyChampionText);
        AbilityId = AbilityId.HolyChampionEnchantment;
    }
}
