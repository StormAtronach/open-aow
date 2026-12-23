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
            // The action names an object of the battle, which keeps its objects until it ends.
            CombatUnit source = combat.CombatData.FindId<CombatUnit>(SourceId)!;
            if (combat.CombatData.FindId(TargetId) is CombatUnit { Troop.IsRetired: false } target && !target.Status.Contains(CombatObjectStatuses.Destroyed))
            {
                _ = GetEngine().GamePack.AbilityControl[AbilityId.TurnedUndead].Expand(target.Troop);
                UnitEnchantmentAbilityData? data = target.Troop.FindAbilityData<UnitEnchantmentAbilityData>(AbilityId.TurnedUndead);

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
    public override void ShowObject(CombatViewer viewer, CombatObject combatObject, int frame, int direction, int x, int y, in LockedSurface surface)
    {
        base.ShowObject(viewer, combatObject, frame, direction, x, y, surface);
        if (combatObject.Id == TargetId)
        {
            _ = GetEngine().GamePack.AbilityControl[AbilityId.TurnUndead].ImageSequences.Show(0, x + 32, y + 32, frame: viewer.Time, lockedSurface: surface);
        }
    }

    // AoWAb.PAS:3084
    public bool Successful => Damage != 0;

    public override bool TouchSucceeded => Successful;
}
