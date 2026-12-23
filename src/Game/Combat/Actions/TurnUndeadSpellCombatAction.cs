#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from CombatSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Magic.Abilities;
using Aow.Game.Session;

namespace Aow.Game.Combat.Actions;

public class TurnUndeadSpellCombatAction(CustomNode? owner) : CombatSpellCombatAction(owner)
{
    // CombatSpells.pas:861
    public new const int ClassId = 131_788;

    // CombatSpells.pas:867
    protected override void ExecuteCore(Battle combat)
    {
        base.ExecuteCore(combat);
        if (Damage != 0)
        {
            CombatObject source = combat.CombatData.FindId(SourceId);
            if (combat.CombatData.FindId(TargetId) is CombatUnit { Troop.IsRetired: false } target && !target.Status.Contains(CombatObjectStatuses.Destroyed))
            {
                _ = GetEngine().GamePack.AbilityControl[AbilityId.TurnedUndead].Expand(target.Troop);
                UnitEnchantmentAbilityData data = target.Troop.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.TurnedUndead);
                data?.EnchantmentPlayerIndex = PlayerId.FromOriginal(source.CombatPlayer);
            }
        }
    }
}
