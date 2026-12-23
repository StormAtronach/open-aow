#nullable disable warnings
// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;

namespace Aow.Game.Combat.Actions;

// (ability ID)
public class RangedAttackCombatAction(CustomNode? owner) : DamageCombatAction(owner)
{
    public new const int ClassId = 131_753;

    public AbilityId AbilityId { get; set; }

    // AoWAb.PAS:4631
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        AbilityId = persister.RawId("AbilityId", value: AbilityId, width: IdWidth.Int32);
    }

    // AoWAb.PAS:4643
    public override string GetName() => GetEngine().GamePack.AbilityControl[AbilityId].GetName(null);

    // AoWAb.PAS:4647
    public override bool Play(CombatViewer viewer)
    {
        if (viewer.Time == 1)
        {
            _ = GetEngine().GamePack.AbilityControl[AbilityId].SfxLibrary.Play(0);
        }

        return base.Play(viewer);
    }

    // AoWAb.PAS:4636
    public override void ShowObject(CombatViewer viewer, CombatObject combatObject, int frame, int direction, int x, int y, in LockedSurface surface)
    {
        base.ShowObject(viewer, combatObject, frame, direction, x, y, surface);
        if (combatObject.Id == TargetId && viewer.Time != 0)
        {
            GetEngine().GamePack.AbilityControl[AbilityId].ImageSequences.ShowLooped(40, x + 32, y + 32, frame: viewer.Time, lockedSurface: surface);
        }
    }
}
