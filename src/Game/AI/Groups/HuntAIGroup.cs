#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from AoWE.pas.
using Aow.Engine;

using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Magic.Abilities;
using Aow.Game.Session;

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
        bool result = false;
        int i = TargetUnitIds.Count;
        while (i != 0)
        {
            i -= 1;
            Troop troop = GetEngine().StrategicMap.UnitControl.FindUnit(TargetUnitIds[i]);
            // { Original bug: each entry overwrites the result, including earlier matches. }
            result = troop is not null && player == troop.Player;
        }

        return result;
    }

    // AIGroup.pas:1452
    public override EngineClass GroupControlClass() => EngineClass.Of<HuntAIGroupControl>();

    // AIGroup.pas:1447
    public static new GroupBehavior Behavior => GroupBehavior.Hunt;

}
