// Translated from AoWE.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Nodes;

using Aow.Game.Magic.Abilities;

using Aow.Game.Units;

using Aow.Game.World.Map;
using Aow.Game.World.Movement;

namespace Aow.Game.AI.Groups;

// unit, ID, location, origin, destination, transporter ID, transport status, transport points,
// status, move result
public sealed class AIMoveExecutorUnit(CustomNode? owner) : EngineObject(owner)
{
    // Initialize sets it. A unit whose status is Lost has none, and its executor is invalid then.
    [AllowNull]
    public Troop Troop { get => field!; private set; }
    public int UnitId { get; private set; }

    public MapCoordinate Location { get; private set; }

    [SuppressMessage("Style", "IDE0052:Remove unread private members", Justification = "Construction snapshots record this field, and the Delphi field is only written.")]
    private MapCoordinate _origin;

    public MapCoordinate Destination { get; private set; }

    public int TransporterId { get; set; }
    public AIMoveExecutorTransportStatus TransportStatus { get; set; }

    public MapCoordinate BoardingPoint { get; internal set; }
    // A path step with its cost (TransportMoveExecutorControl's meeting point). AIMoveExecutorArmy.CanAdd
    // compares it with the cost, as the Delphi four-byte comparison did.
    public PathStep ArrivalPoint { get; internal set; }
    public MapCoordinate TransportSource { get; internal set; }
    public MapCoordinate TransportDestination { get; internal set; }

    public AIMoveExecutorUnitStatus Status { get; set; }
    public int MoveResult { get; set; }

    // AIGroup.pas:4280
    public void Initialize(Troop troop, int x, int y, int mapLevel)
    {
        Troop = troop;
        UnitId = Troop.UnitId;
        Location = new MapCoordinate((sbyte)x, (sbyte)y, (sbyte)mapLevel);
        _origin = new MapCoordinate((sbyte)x, (sbyte)y, (sbyte)mapLevel);
        Destination = new MapCoordinate(-1, -1, -1);
        ResetTransporterSettings();
        Status = AIMoveExecutorUnitStatus.Idle;
        MoveResult = 0;
    }

    // AIGroup.pas:4301
    public bool Validate()
    {
        bool result = GetEngine().StrategicMap.UnitControl.FindUnit(UnitId) == Troop;
        if (result && !Troop.UnitStatus.Contains(UnitStatuses.Killed))
        {
            if (Status == AIMoveExecutorUnitStatus.Moving)
            {
                MapCoordinate troopLocation = Troop.GetLocation();
                int locationX = troopLocation.X;
                int locationY = troopLocation.Y;
                int locationMapLevel = troopLocation.MapLevel;
                Location = new MapCoordinate((sbyte)locationX, (sbyte)locationY, (sbyte)locationMapLevel);
                Status = AIMoveExecutorUnitStatus.Ready;
            }
        }
        else
        {
            // { Original returns the identity check even for a killed unit. }
            Troop = null;
            Status = AIMoveExecutorUnitStatus.Lost;
        }

        return result;
    }

    // AIGroup.pas:4320
    public void ResetTransporterSettings()
    {
        BoardingPoint = BoardingPoint with { X = -1 };
        ArrivalPoint = ArrivalPoint with { Location = ArrivalPoint.Location with { X = -1 } };
        TransportSource = TransportSource with { X = -1 };
        TransportDestination = TransportDestination with { X = -1 };
    }
}
