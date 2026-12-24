// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Game.Draw;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Combat.Actions;

public class HealingCombatAction(CustomNode? owner) : SingleTargetCombatAction(owner)
{
    public new const int ClassId = 131_773;

    public override bool TouchSucceeded => true;

    // AoWAb.PAS:3579
    protected override void ExecuteCore(Battle combat)
    {
        ExecuteSourceOnlyCore(combat);
        // The action names an object of the battle, which keeps its objects until it ends.
        CombatUnit target = combat.CombatData.FindId<CombatUnit>(TargetId)!;
        _ = GetEngine().GamePack.AbilityControl.GetAbility<HealingAbility>(AbilityId.Healing).HealUnit(target.Troop);
    }

    protected override void ExecuteSourceOnlyCore(Battle combat)
    {
        // The action names an object of the battle, which keeps its objects until it ends.
        CombatUnit source = combat.CombatData.FindId<CombatUnit>(SourceId)!;
        GetEngine().GamePack.AbilityControl.GetAbility<HealingAbility>(AbilityId.Healing).SetEnabled(source.Troop, isEnabled: false);
    }

    // AoWAb.PAS:3595
    public override bool Play(CombatViewer viewer)
    {
        if (viewer.Time == 0)
        {
            _ = GetEngine().GamePack.AbilityControl[AbilityId.Healing].SfxLibrary.Play(0);
        }

        if (viewer.Delay == viewer.Time)
        {
            Execute(viewer.Combat);
        }

        return viewer.Delay * 2 > viewer.Time;
    }

    // AoWAb.PAS:3588
    public override void ShowObject(CombatViewer viewer, CombatObject combatObject, int frame, int direction, int x, int y, in LockedSurface surface)
    {
        base.ShowObject(viewer, combatObject, frame, direction, x, y, surface);
        if (combatObject.Id == TargetId)
        {
            _ = GetEngine().GamePack.AbilityControl[AbilityId.Healing].ImageSequences.Show(0, x + 32, y + 32, frame: viewer.Time, lockedSurface: surface);
        }
    }

    // AoWAb.PAS:3574
    public void Initialize(byte sourceId, byte targetId)
    {
        SourceId = sourceId;
        TargetId = targetId;
    }
}
