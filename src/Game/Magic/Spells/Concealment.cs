#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from UnitSpells.pas.
using Aow.Engine.Nodes;
using Aow.Game.Magic.Abilities;
using Aow.Game.Units;
using Aow.Rtl;

namespace Aow.Game.Magic.Spells;

public class Concealment : UnitSpell
{
    // UnitSpells.pas:577
    public Concealment(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.ConcealmentText);
        SpellId = SpellId.Concealment;
        BaseManaCost = 5;
        SpellLevel = 3;
        MagicSphere = MagicSphere.Earth;
        TargetRange = 12;
        UnitDispelResistance = 5;
        SpellControlTypes = SpellControlTypes.Global;
    }

    // UnitSpells.pas:609
    public override bool ValidTargetUnit(Troop source, Troop target)
    {
        bool result = base.ValidTargetUnit(source, target);
        return result && !target.GetAbilityEnabled(AbilityId.Concealment) && !target.GetAbilityEnabled(AbilityId.ConcealmentEnchantment) && !target.GetAbilityEnabled(AbilityId.Invisibility);
    }

    // UnitSpells.pas:590
    public override bool ExecuteSpell(Troop source, Troop target, int mana, Span<int> data)
    {
        if (ValidTargetUnit(source, target))
        {
            if (target.ExpandAbility(AbilityId.ConcealmentEnchantment))
            {
                UnitEnchantment enchantment = target.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.ConcealmentEnchantment).Enchantment;
                enchantment.SetUpkeep(ManaUpkeep);
                enchantment.SetSource(source.Player);
                enchantment.DispelResistance = UnitDispelResistance.TruncateToSByte();
            }

            // { Original succeeds even when expansion fails. }
            return true;
        }
        else
        {
            return false;
        }
    }
}
