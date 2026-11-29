#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from UnitSpells.pas.
using Aow.Engine.Nodes;
using Aow.Game.Magic.Abilities;
using Aow.Game.Units;
using Aow.Rtl;

namespace Aow.Game.Magic.Spells;

public class Haste : UnitSpell
{
    // UnitSpells.pas:215
    public Haste(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        SpellControlTypes = SpellControlTypes.Global | SpellControlTypes.Combat;
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.HasteText);
        SpellId = SpellId.Haste;
        BaseManaCost = 5;
        ManaUpkeep = 2;
        SpellLevel = 1;
        MagicSphere = MagicSphere.Air;
        TargetRange = 12;
        UnitDispelResistance = 3;
    }

    // UnitSpells.pas:250
    public override bool ValidTargetUnit(Troop source, Troop target)
    {
        bool result = base.ValidTargetUnit(source, target);
        return result && !target.GetAbilityEnabled(AbilityId.Haste);
    }

    // UnitSpells.pas:229
    public override bool ExecuteSpell(Troop source, Troop target, int mana, Span<int> data)
    {
        if (ValidTargetUnit(source, target))
        {
            if (target.ExpandAbility(AbilityId.Haste))
            {
                UnitEnchantment enchantment = target.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.Haste).Enchantment;
                enchantment.SetUpkeep(ManaUpkeep);
                enchantment.SetSource(source.Player);
                enchantment.DispelResistance = UnitDispelResistance.TruncateToSByte();
                return true;
            }
            else
            {
                return false;
            }
        }
        else
        {
            return false;
        }
    }
}
