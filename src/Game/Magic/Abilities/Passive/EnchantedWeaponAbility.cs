#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from PassiveAb.pas.
using Aow.Engine.Nodes;

namespace Aow.Game.Magic.Abilities.Passive;

// inherited name, ability ID, selection types, ability type
public class EnchantedWeaponAbility : UnitEnchantmentAbility
{
    // PassiveAb.pas:1073
    public EnchantedWeaponAbility(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        AbilityName = AbilityRules.TranslateResourceString(GetEngine(), S: s_enchantedWeaponText);
        AbilityId = AbilityId.EnchantedWeapon;
    }

    // PassiveAb.pas:1081
    public override int GetAttack(AbilityOwner owner) => 1;

    // PassiveAb.pas:1087
    public override int GetDamage(AbilityOwner owner) => 1;

    // PassiveAb.pas:1093
    public override int GetAIUpkeepPriority(AbilityOwner owner)
    {
        if (owner is not Troop troop)
        {
            return 0;
        }

        int result = troop.UnitLevel + 225;
        if (troop is Leader)
        {
            result += 50;
        }

        return result;
    }

    private static readonly string s_enchantedWeaponText = "Enchanted Weapon";
}
