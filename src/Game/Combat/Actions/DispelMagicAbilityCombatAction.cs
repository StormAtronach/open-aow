#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Combat.Actions;

public class DispelMagicAbilityCombatAction(CustomNode? owner) : DispelMagicCombatAction(owner)
{
    public new const int ClassId = 131_775;

    public override bool TouchSucceeded => EnchantmentIds.Count > 0;

    // AoWAb.PAS:4018
    protected override void ExecuteCore(Battle combat)
    {
        base.ExecuteCore(combat);
        ExecuteSourceOnlyCore(combat);
    }

    protected override void ExecuteSourceOnlyCore(Battle combat)
    {
        CombatUnit source = combat.CombatData.FindId<CombatUnit>(SourceId);
        if (source is { Troop.IsRetired: false })
        {
            GetEngine().GamePack.AbilityControl.GetAbility<DispelMagicAbility>(AbilityId.DispelMagic).SetEnabled(source.Troop, isEnabled: false);
        }
    }
}
