#nullable disable warnings
// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Game.AI;
using Aow.Game.Combat;
using Aow.Game.World.Map;

namespace Aow.Game.World.Movement;

// reference children
public class MoveTargetList(CustomNode? owner) : ReferenceNode(owner), IChildList<MoveTarget>
{
    // The child in slot index, read as the original reads the list, without a range check.
    // AcceptsChild admits only a MoveTarget, so the cast never fails.
    public MoveTarget this[int index] => Targets[index];

    protected sealed override bool AcceptsChild(EngineObject child) => child is MoveTarget;

    int IChildSink<MoveTarget>.AddChild(MoveTarget child) => AddChild(child);

    /// <summary>The targets of this list, in their stored order.</summary>
    public MoveTargetCollection Targets => new(this);

    // AIGroup.pas:4240
    public MoveTarget GetTarget(int index) => Targets.GetTarget(index);

    // AIGroup.pas:4245
    public int IndexOfMapCoordinate(MapCoordinate location) => Targets.IndexOfMapCoordinate(location);

    // AIGroup.pas:4256
    public void AddTarget(MapCoordinate location, int movePoints, int transporterId, in AITargetData data)
    {
        AITargetData targetData = data;
        MoveTarget target = RefCountedInitialization.Run(
            () => new MoveTarget(null),
            initialize: built =>
            {
                built.Holder = CreationHolder();
                built.Location = location;
                built.MovePoints = movePoints;
                built.TransporterId = transporterId;
                built.Data = targetData;
            });
        RefCountedInitialization.HandOffAndRelease(target, handOff: () => _ = AddChild(target));
    }

    // AIGroup.pas:4275
    public void SortOnMovePoints() => Targets.SortOnMovePoints();
}
