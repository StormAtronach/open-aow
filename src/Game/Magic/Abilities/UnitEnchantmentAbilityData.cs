// Translated from AoWE.pas.
using System.Diagnostics.CodeAnalysis;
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

    public int EnchantmentAbilityId { get; set; }
    public int EnchantmentDuration { get; set; } = -1;
    // -1 is permanent
    public PlayerId? EnchantmentPlayerIndex { get; set; } = null;
    // UnitEnchantmentAbility.Expand sets it right after the construction, and a load reads it. A
    // reader that runs for data without one asks EnchantmentOrNull.
    [AllowNull]
    public UnitEnchantment Enchantment { get => field!; set; }
    public UnitEnchantment? EnchantmentOrNull => Enchantment;

    // AoWAb.PAS:567
    public override void Dispose()
    {
        UnitEnchantment? enchantment = EnchantmentOrNull;
        enchantment?.Dispose();

        base.Dispose();
    }

    // AoWAb.PAS:592
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        EnchantmentAbilityId = persister.UInt16("EnchantmentAbilityId", value: EnchantmentAbilityId, allowNaturalWidth: true);
        Enchantment = persister.Created("Enchantment", objectValue: EnchantmentOrNull);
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
        UnitEnchantment? oldEnchantment = EnchantmentOrNull;
        oldEnchantment?.Dispose();

        Enchantment = enchantment;
    }
}
