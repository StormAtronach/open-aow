#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from AoWE.pas.
using Aow.Engine;

using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Session;
using Aow.Game.Units;

namespace Aow.Game.AI.Groups;

// hunted unit IDs
public class HuntAIGroup(CustomNode owner) : AIGroup(owner), IAIGroupClass
{

    // AIGroup.pas:1442
    public new const int ClassId = 136_288;

    public List<int> TargetUnitIds { get; } = [];

    /// <summary>The stored default of <see cref="TargetUnitIds"/>, 0 from the constructor. A load keeps a different one.</summary>
    public int TargetUnitIdsDefault { get; private set; }

    // AIGroup.pas:1436
    public override void Dispose() => base.Dispose();

    // AIGroup.pas:1473
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        TargetUnitIdsDefault = persister.Int32List(name: "TargetUnitIds", list: TargetUnitIds, defaultValue: TargetUnitIdsDefault);
    }

    // AIGroup.pas:1457
    public override bool HuntingPlayer(PlayerId? player)
    {
        // True when any live target belongs to the player. The original overwrites its result on
        // every entry, so index 0 alone decides (AIGroup.pas:1457, deviations.md). Tornado adds
        // one target, and a raze defender group adds every attacker of one player
        // (Structure.SetupRazeDefenderAIGroup). The rules differ only when the target at index 0
        // is gone and a later target of the player still lives.
        UnitControl unitControl = GetEngine().StrategicMap.UnitControl;
        return TargetUnitIds.Any(unitId => unitControl.FindUnit(unitId) is { } troop && troop.Player == player);
    }

    // AIGroup.pas:1452
    public override EngineClass GroupControlClass() => EngineClass.Of<HuntAIGroupControl>();

    // AIGroup.pas:1447
    public static new GroupBehavior Behavior => GroupBehavior.Hunt;

}
