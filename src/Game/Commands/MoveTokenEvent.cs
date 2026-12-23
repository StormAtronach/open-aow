// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Net;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;

namespace Aow.Game.Commands;

// status, path, move index
public partial class MoveTokenEvent(CustomNode? owner) : TokenEvent(owner)
{

    private MoveStatus _status = MoveStatus.Idle;

    public MovePath Path { get; } = [];
    public int MoveIndex { get; protected set; }

    // MoveT.PAS:1958
    public override void Dispose()
    {
        Path.Dispose();
        base.Dispose();
    }

    // MoveT.PAS:1964
    // The path is the integer list of its steps. Each step is the four bytes of its map coordinate.
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        bool isPresent = persister.Has("Path");
        List<int> items = [with(Path.Count)];
        for (int index = 0; index < Path.Count; index++)
        {
            items.Add(PathStepImage.From(Path[index]).ToInt32());
        }

        int stored = persister.Int32List("Path", items: items, defaultValue: PathStepImage.From(Path.Default).ToInt32());
        if (!persister.Loading || !isPresent)
        {
            return;
        }

        Path.Clear();
        Path.Default = Step(stored);
        for (int index = 0; index < items.Count; index++)
        {
            _ = Path.Add(Step(items[index]));
        }
    }

    private static PathStep Step(int packedStep)
        => new(
            Location: new MapCoordinate(
                X: unchecked((sbyte)(byte)packedStep),
                Y: unchecked((sbyte)(byte)(packedStep >> 8)),
                MapLevel: unchecked((sbyte)(byte)(packedStep >> 16))),
            MoveCost: unchecked((sbyte)(byte)(packedStep >> 24)));

    // MoveT.PAS:2027
    public override ExecuteResult Execute(TokenExecutor executor)
    {
        _ = base.Execute(executor);
        if (_status == MoveStatus.Idle)
        {
            bool isValid = Validate();
            executor.ReportValidated(this, isValid: isValid);
            if (isValid)
            {
                _status = MoveStatus.Moving;
                InitializeMove();
                _ = GetEngine().StrategicMap.Random(1_048_575);
                _status = Path.Count switch
                {
                    >= 0 and <= 1 => MoveStatus.Done,
                    2 => LastMove(),
                    _ => DefaultMove(),
                };
            }
            else
            {
                _status = MoveStatus.Failed;
            }
        }
        else
        {
            if (_status == MoveStatus.Moving)
            {
                _status = ProcessMove();
            }
        }
        if (_status == MoveStatus.Done)
        {
            FinishMove();
            return ExecuteResult.Done;
        }
        else
        {
            if (_status == MoveStatus.Failed)
            {
                FinishMove();
                return ExecuteResult.DoneHalt;
            }
            else
            {
                return _status == MoveStatus.Finished ? ExecuteResult.Done : ExecuteResult.Retry;
            }
        }
    }

    // MoveT.PAS:1970
    public virtual MapField GetMapField(MapCoordinate location) => GetEngine().StrategicMap.MapContainer.GetField(location.X, location.Y, location.MapLevel);

    // MoveT.PAS:2019
    public virtual MoveStatus ProcessMove() => MoveIndex == 1 ? LastMove() : MoveIndex > 1 && MoveIndex < Path.Count ? DefaultMove() : MoveStatus.Done;

    // MoveT.PAS:2004
    public override bool Validate() => true;

    // MoveT.PAS:2010
    public virtual void FinishMove() => _status = MoveStatus.Finished;

    // MoveT.PAS:1997
    public virtual MoveStatus Move()
    {
        MoveIndex -= 1;
        return MoveIndex == 0 ? MoveStatus.Done : MoveStatus.Moving;
    }

    // MoveT.PAS:2016
    public virtual MoveStatus LastMove() => DefaultMove();

    // MoveT.PAS:2013
    public virtual MoveStatus DefaultMove() => Move();

    // MoveT.PAS:1975
    public int GetDirection(int index)
    {
        if (index > 0 && index < Path.Count)
        {
            PathStep stepForLevel = Path[index];
            PathStep previousStepForLevel = Path[index - 1];
            bool isAdjacent = stepForLevel.Location.MapLevel == previousStepForLevel.Location.MapLevel;
            if (isAdjacent)
            {
                PathStep previousStepForY = Path[index - 1];
                PathStep previousStepForX = Path[index - 1];
                PathStep stepForY = Path[index];
                isAdjacent = HexGeometry.DeltaHexToRadius(Path[index].Location.X, stepForY.Location.Y, previousStepForX.Location.X, previousStepForY.Location.Y) == 1;
            }

            if (isAdjacent)
            {
                PathStep previousStepForY = Path[index - 1];
                PathStep previousStepForX = Path[index - 1];
                PathStep stepForY = Path[index];
                return HexGeometry.DeltaHexToHexNumberFast(Path[index].Location.X, stepForY.Location.Y, previousStepForX.Location.X, previousStepForY.Location.Y);
            }
            else
            {
                return 0;
            }
        }
        else
        {
            return 0;
        }
    }

    // MoveT.PAS:1989
    public int GetHexDirection(int index)
    {
        if (index > 0 && index < Path.Count)
        {
            PathStep previousStepForY = Path[index - 1];
            PathStep previousStepForX = Path[index - 1];
            PathStep stepForY = Path[index];
            return HexGeometry.DeltaHexToHexDirection(Path[index].Location.X, stepForY.Location.Y, previousStepForX.Location.X, previousStepForY.Location.Y);
        }
        else
        {
            return 0;
        }
    }
}
