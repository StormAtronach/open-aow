#nullable disable warnings
// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Draw;

using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;

namespace Aow.Game.Combat.Actions;

// (dispelled enchantment IDs)
public class DispelMagicCombatAction(CustomNode? owner) : SingleTargetCombatAction(owner)
{

    public List<int> EnchantmentIds { get; } = [];

    /// <summary>The stored default of <see cref="EnchantmentIds"/>, 0 from the constructor. A load keeps a different one.</summary>
    public int EnchantmentIdsDefault { get; private set; }

    // AoWAb.PAS:3941
    public override void Dispose() => base.Dispose();

    // AoWAb.PAS:3946
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        EnchantmentIdsDefault = persister.Int32List(name: "EnchantmentIds", list: EnchantmentIds, defaultValue: EnchantmentIdsDefault);
    }

    // AoWAb.PAS:3951
    protected override void ExecuteCore(Battle combat)
    {
        CombatObject? source = combat.CombatData.FindId(SourceId);
        CombatObject? target = combat.CombatData.FindId(TargetId);
        if (source is CombatUnit && target is CombatUnit { Troop: { } targetTroop } targetUnit)
        {
            EnchantmentList enchantments = new(null)
            {
                Holder = CreationHolder()
            };
            targetTroop.ListEnchantments(enchantments);
            bool wasSummoned = targetTroop.GetAbilityEnabled(AbilityId.Summoned);

            for (int i = EnchantmentIds.Count - 1; i >= 0; i--)
            {
                Enchantment? enchantment = enchantments.FindId(EnchantmentIds[i]);
                _ = (enchantment?.Dispel());
            }

            if (wasSummoned && !targetTroop.GetAbilityEnabled(AbilityId.Summoned))
            {
                _ = targetTroop.IsRetired
                    ? source.DoDispelledSummonDamage(targetUnit, damage: target.HitPoints)
                    : source.DoDamage(target, damage: target.HitPoints);
            }

            enchantments?.Dispose();
        }
    }

    // AoWAb.PAS:3986
    public override bool Play(CombatViewer viewer)
    {
        if (viewer.Time == 0)
        {
            _ = GetEngine().GamePack.AbilityControl[AbilityId.DispelMagic].SfxLibrary.Play(0);
        }

        if (viewer.Delay == viewer.Time)
        {
            Execute(viewer.Combat);
        }

        return viewer.Delay * 2 > viewer.Time;
    }

    // AoWAb.PAS:3979
    public override void ShowObject(CombatViewer viewer, CombatObject combatObject, int frame, int direction, int x, int y, in LockedSurface surface)
    {
        base.ShowObject(viewer, combatObject, frame, direction, x, y, surface);
        if (combatObject.Id == TargetId)
        {
            _ = GetEngine().GamePack.AbilityControl[AbilityId.DispelMagic].ImageSequences.Show(0, x + 32, y + 32, frame: viewer.Time, lockedSurface: surface);
        }
    }

    // AoWAb.PAS:3994
    public void Generate(CombatObject source, CombatObject? target, int dispelMana)
    {
        SourceId = source.Id;
        TargetId = target.Id;
        if (source is CombatUnit && target is CombatUnit generateTarget)
        {
            EnchantmentList enchantmentList = new(null)
            {
                Holder = CreationHolder()
            };
            generateTarget.Troop.ListEnchantments(enchantmentList);
            for (int i = enchantmentList.GetCount() - 1; i >= 0; i--)
            {
                int chance = enchantmentList.GetEnchantments(i).DispelChance(dispelMana);
                if (chance > GetEngine().StrategicMap.Random(100))
                {
                    Enchantment enchantment = enchantmentList.GetEnchantments(i);
                    EnchantmentIds.Add(enchantment.EnchantmentId);
                }
            }

            enchantmentList?.Dispose();
        }
    }
}
