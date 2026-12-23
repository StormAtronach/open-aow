// Translated from GlobalEnchantmentSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Magic.Spells;

public class SpellWardEnchantment : GlobalEnchantment
{
    // GlobalEnchantmentSpells.pas:1943
    public new const int ClassId = 135_971;

    // GlobalEnchantmentSpells.pas:1935
    public SpellWardEnchantment(CustomNode? owner, EngineObject holder) : base(owner)
    {
        Holder = holder;
        Name = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.SpellWardText);
        EnchantmentType = GlobalEnchantmentType.SpellWard;
        DispelMana = 50;
    }

    // GlobalEnchantmentSpells.pas:1946
    public override int GetAIUpkeepPriority() => 500;

}
