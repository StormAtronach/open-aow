#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from UnitSpells.pas.
using Aow.Engine.Nodes;
using Aow.Game.Magic.Abilities;
using Aow.Game.Units;
using Aow.Rtl;

namespace Aow.Game.Magic.Spells;

public class DarkGift : UnitSpell
{
    // UnitSpells.pas:830
    public DarkGift(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.DarkGiftText);
        SpellId = SpellId.DarkGift;
        BaseManaCost = 5;
        SpellLevel = 3;
        MagicSphere = MagicSphere.Death;
        TargetRange = 12;
        UnitDispelResistance = 3;
        SpellControlTypes = SpellControlTypes.Global | SpellControlTypes.Combat;
        AIValue = 225;
        CastDuration = 5;
    }

    // UnitSpells.pas:864
    public override bool ValidTargetUnit(Troop source, Troop target)
    {
        bool result = base.ValidTargetUnit(source, target);
        return result && !target.GetAbilityEnabled(AbilityId.DarkGift);
    }

    // UnitSpells.pas:845
    public override bool ExecuteSpell(Troop source, Troop target, int mana, Span<int> data)
    {
        if (ValidTargetUnit(source, target))
        {
            if (target.ExpandAbility(AbilityId.DarkGift))
            {
                UnitEnchantment enchantment = target.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.DarkGift).Enchantment;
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
