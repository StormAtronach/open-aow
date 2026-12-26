// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Rtl;

namespace Aow.Game.Combat.Actions;

// (strike mode)
public class StrikeCombatAction(CustomNode? owner) : DamageCombatAction(owner)
{
    public new const int ClassId = 131_754;

    public StrikeModes StrikeMode { get; set; }

    // AoWAb.PAS:1157
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        StrikeMode = persister.Set("StrikeMode", value: StrikeMode);
    }

    // AoWAb.PAS:1163
    protected override void ExecuteCore(Battle combat)
    {
        // The action names two objects of the battle, which keeps its objects until it ends.
        CombatObject source = combat.CombatData.FindId(SourceId)!;
        CombatObject target = combat.CombatData.FindId(TargetId)!;
        DamageDone = source.DoDamage(target, Damage).TruncateToByte();
        if (Effects != DamageTypes.None)
        {
            _ = target.ExecuteDamageEffects(Effects);
        }

        if (DamageDone != 0 && StrikeMode.Contains(StrikeModes.LifeStealing) && target is CombatUnit targetUnit && targetUnit.Troop.GetUnitType() != UnitType.Machine)
        {
            source.SetHitPoints((source.HitPoints + 1).TruncateToByte());
        }

        if (StrikeMode.Contains(StrikeModes.CausedFear) && target is CombatUnit { Troop.IsRetired: false } fearTarget)
        {
            _ = GetEngine().GamePack.AbilityControl[AbilityId.Panicked].Expand(fearTarget.Troop);
        }

        if (StrikeMode.Contains(StrikeModes.Entangled) && target is CombatUnit { Troop.IsRetired: false } entangledTarget)
        {
            _ = GetEngine().GamePack.AbilityControl[AbilityId.Entangled].Expand(entangledTarget.Troop);
            UnitEnchantmentAbilityData? data = entangledTarget.Troop.FindAbilityData<UnitEnchantmentAbilityData>(AbilityId.Entangled);
            data?.EnchantmentPlayerIndex = PlayerId.FromOriginal(source.CombatPlayer);
        }
    }

    // AoWAb.PAS:1187
    public override bool Play(CombatViewer viewer)
    {
        if (viewer.Time == 1)
        {
            if (Damage == 0)
            {
                // The action names an object of the battle, which keeps its objects until it ends.
                viewer.Combat.CombatData.FindId(SourceId)!.PlaySfx(1);
            }
            else
            {
                // The action names an object of the battle, which keeps its objects until it ends.
                viewer.Combat.CombatData.FindId(SourceId)!.PlaySfx(0);
            }
        }

        return base.Play(viewer);
    }

    // AoWAb.PAS:1197
    public override void Generate(CombatObject source, CombatObject target, int attack, int damage, DamageTypes damageTypes)
    {
        base.Generate(source, target, attack, damage, damageTypes);
        if (Damage != 0)
        {
            if (source.GetAbilityEnabled(AbilityId.CauseFear) && !target.GetAbilityEnabled(AbilityId.Fearless) && HitChance.HitRole(3 - target.GetResistance(), engine: GetEngine()))
            {
                StrikeMode |= StrikeModes.CausedFear;
            }

            if (source.GetAbilityEnabled(AbilityId.EntangleStrike) && HitChance.HitRole(7 - target.GetResistance(), engine: GetEngine()))
            {
                StrikeMode |= StrikeModes.Entangled;
            }
        }
    }
}
