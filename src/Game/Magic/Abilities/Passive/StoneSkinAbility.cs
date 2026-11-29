#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from PassiveAb.pas.
using Aow.Engine.Nodes;

namespace Aow.Game.Magic.Abilities.Passive;

// inherited name, ability ID, selection types, ability type
public class StoneSkinAbility : UnitEnchantmentAbility
{
    // PassiveAb.pas:1029
    public StoneSkinAbility(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        AbilityName = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.StoneSkinText);
        AbilityId = AbilityId.StoneSkin;
    }

    // PassiveAb.pas:1048
    public override int GetDefense(AbilityOwner owner) => 2;

    // PassiveAb.pas:1037
    public override string GetSourceName(AbilityOwner owner)
    {
        // { Original assumes the ability data and enchantment exist. }
        UnitEnchantmentAbilityData unitEnchantmentAbilityData = owner.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId);
        return unitEnchantmentAbilityData.Enchantment.Source == -2
            ? AbilityRules.TranslateResourceString(GetEngine(), S: GameText.EarthMasteryText)
            : base.GetSourceName(owner);
    }
}
