#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Game.Draw;

using Aow.Game.Magic.Abilities;
using Aow.Game.Session;

namespace Aow.Game.Combat.Actions;

public class TurnUndeadCombatAction(CustomNode? owner) : DamageCombatAction(owner)
{
    public new const int ClassId = 131_769;

    // AoWAb.PAS:3088
    protected override void ExecuteCore(Battle combat)
    {
        base.ExecuteCore(combat);
        if (Damage != 0)
        {
            CombatUnit source = combat.CombatData.FindId<CombatUnit>(SourceId);
            if (combat.CombatData.FindId(TargetId) is CombatUnit { Troop.IsRetired: false } target && !target.Status.Contains(CombatObjectStatuses.Destroyed))
            {
                _ = GetEngine().GamePack.AbilityControl[AbilityId.TurnedUndead].Expand(target.Troop);
                UnitEnchantmentAbilityData data = target.Troop.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.TurnedUndead);

                data?.EnchantmentPlayerIndex = PlayerId.FromOriginal(source.CombatPlayer);
            }
        }
    }

    // AoWAb.PAS:3115
    public override bool Play(CombatViewer viewer)
    {
        bool result = base.Play(viewer);
        if (viewer.Time == 0)
        {
            _ = GetEngine().GamePack.AbilityControl[AbilityId.TurnUndead].SfxLibrary.Play(0);
        }

        return result;
    }

    // AoWAb.PAS:3108
    public override void ShowObject(CombatViewer viewer, CombatObject objectValue, int frame, int direction, int X, int Y, in LockedSurface surface)
    {
        base.ShowObject(viewer, objectValue, frame, direction, X, Y, surface);
        if (objectValue.Id == TargetId)
        {
            _ = GetEngine().GamePack.AbilityControl[AbilityId.TurnUndead].ImageSequences.Show(0, X + 32, Y + 32, frame: viewer.Time, lockedSurface: surface);
        }
    }

    // AoWAb.PAS:3084
    public bool Successful => Damage != 0;

    public override bool TouchSucceeded => Successful;
}
