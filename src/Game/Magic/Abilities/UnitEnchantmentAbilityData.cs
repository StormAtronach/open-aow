#nullable disable warnings
// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;

using Aow.Formats.Tree;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Rtl;

namespace Aow.Game.Magic.Abilities;

// (ability ID, duration, player, enchantment)
public class UnitEnchantmentAbilityData(CustomNode? owner) : AbilityData(owner)
{

    public new const int ClassId = 131_756;

    public ushort EnchantmentAbilityId { get; set; }
    public int EnchantmentDuration { get; set; } = -1;
    // -1 is permanent
    public PlayerId? EnchantmentPlayerIndex { get; set; } = null;
    public UnitEnchantment? Enchantment { get; set; }

    // AoWAb.PAS:567
    public override void Dispose()
    {
        UnitEnchantment? enchantment = Enchantment;
        enchantment?.Dispose();

        base.Dispose();
    }

    // AoWAb.PAS:592
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        EnchantmentAbilityId = (ushort)persister.UInt16("EnchantmentAbilityId", value: EnchantmentAbilityId);
        Enchantment = persister.Created("Enchantment", objectValue: Enchantment);
        EnchantmentPlayerIndex = persister.OptionalPlayer("EnchantmentPlayerIndex", value: EnchantmentPlayerIndex, fallback: -1, width: IdWidth.SByte);
        EnchantmentDuration = CountDomain.RequireLoaded(
            persister,
            field: "EnchantmentDuration",
            value: persister.SByte("EnchantmentDuration", value: EnchantmentDuration.TruncateToSByte(), fallback: -1),
            minimum: CountDomain.SignedDurationMinimum,
            maximum: CountDomain.SignedDurationMaximum,
            objectName: "UnitEnchantmentAbilityData");
    }

    // AoWAb.PAS:577
    public override AbilityId? GetAbilityId() => AbilityId.FromOriginal(EnchantmentAbilityId);

    // AoWAb.PAS:582
    public void SetEnchantment(UnitEnchantment enchantment)
    {
        UnitEnchantment? oldEnchantment = Enchantment;
        oldEnchantment?.Dispose();

        Enchantment = enchantment;
    }
}
