#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Game.Draw;

using Aow.Game.Magic.Abilities;

using Aow.Game.World.Map;

namespace Aow.Game.Combat.Actions;

public class HealingCombatAction(CustomNode owner) : SingleTargetCombatAction(owner)
{
    public new const int ClassId = 131_773;

    public override bool TouchSucceeded => true;

    // AoWAb.PAS:3579
    public override void Execute(Battle combat)
    {
        CombatUnit source = combat.CombatData.FindId<CombatUnit>(SourceId);
        CombatUnit target = combat.CombatData.FindId<CombatUnit>(TargetId);
        GamePack gamePack = GetEngine().GamePack;
        gamePack.AbilityControl.GetAbility<HealingAbility>(AbilityId.Healing).SetEnabled(source.Troop, enabled: false);
        _ = gamePack.AbilityControl.GetAbility<HealingAbility>(AbilityId.Healing).HealUnit(target.Troop);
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
    public override void ShowObject(CombatViewer viewer, CombatObject objectValue, int frame, int direction, int X, int Y, in LockedSurface surface)
    {
        base.ShowObject(viewer, objectValue, frame, direction, X, Y, surface);
        if (objectValue.Id == TargetId)
        {
            _ = GetEngine().GamePack.AbilityControl[AbilityId.Healing].ImageSequences.Show(0, X + 32, Y + 32, frame: viewer.Time, lockedSurface: surface);
        }
    }

    // AoWAb.PAS:3574
    public void Initialize(byte sourceId, byte targetId)
    {
        SourceId = sourceId;
        TargetId = targetId;
    }
}
