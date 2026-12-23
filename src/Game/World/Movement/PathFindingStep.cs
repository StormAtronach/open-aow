// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Game.World.Map;

namespace Aow.Game.World.Movement;

// { Interface declaration run owned by P5. }
// location, origin, move point lines
public sealed class PathFindingStep(CustomNode? owner) : EngineObject(owner)
{

    public MapCoordinate Location { get; internal set; } = MapCoordinate.None;
    public MapCoordinate Origin { get; internal set; } = MapCoordinate.None;

    public List<MovePointLine> MovePointLines { get; } = [];

    public readonly record struct MovePointLine(int Direction, int Count);

    // MoveT.PAS:28
    public override void Dispose() => base.Dispose();

    // MoveT.PAS:34
    public void AddMovePointLine(int direction, int count) => MovePointLines.Add(new MovePointLine(direction, Count: count));
}
