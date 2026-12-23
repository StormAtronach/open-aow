// Translated from AoWE.pas.

using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;

using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl.Host;

namespace Aow.Game.AI.Groups;

// status, settings, cycles, army table, transporter table, multiple gaps, mode, search state,
// path settings
public sealed class AIMoveControl : EngineObject
{
    // AIGroup.pas:3911
    public AIMoveControl(CustomNode? owner) : base(owner)
    {
        _pathSettings = RefCountedInitialization.Run(
            () => new MoveControlSettings(null),
            initialize: built => built.Holder = CreationHolder());
        try
        {
            Clear();
        }
        catch
        {
            RefCountedInitialization.ReleaseOnFailure(_pathSettings);
            throw;
        }
    }

    public AIMoveControlStatus Status { get; private set; }
    // Initialize sets it for a calculation. Between two calculations it is null, and a reader that asks for that
    // state reads the nullable twin.
    [AllowNull]
    public AIMoveControlSettings Settings { get => field!; private set; }
    public AIMoveControlSettings? SettingsOrNull => Settings;

    [SuppressMessage("Style", "IDE0052:Remove unread private members", Justification = "Construction snapshots record this field, and the Delphi field is only written.")]
    private int _processCycles;
    private MovePointTable _movePointTable;
    private MovePointTable _transportMovePointTable;
    private bool _multipleTransportGaps;
    private AIMoveControlMode _mode;
    private int _state;
    private readonly MoveControlSettings _pathSettings;

    // AIGroup.pas:3918
    public override void Dispose()
    {
        Clear();
        _ = _pathSettings.Release();
        base.Dispose();
    }

    // AIGroup.pas:3925
    public override void Clear()
    {
        AIMoveControlSettings? settings = SettingsOrNull;
        if (settings is not null)
        {
            _ = settings.Release();
            Settings = null;
        }

        Status = AIMoveControlStatus.Idle;
        _processCycles = 0;
        _pathSettings.Reset();
        _pathSettings.Mode |= MoveModes.AI;
    }

    // AIGroup.pas:3941
    public void ProcessingDone(AIMoveControlStatus status)
    {
        if (SettingsOrNull is not null)
        {
            Status = status;
            Settings.Status = status;
            Settings.Complete(this);
        }
    }

    // AIGroup.pas:3951
    public void ProcessCanMove()
    {
        switch (_state)
        {
            case 0:
                _pathSettings.MovePointsMax = Settings.QuickMovePointsMax;
                int points = GetEngine().StrategicMap.MoveControl.CanMove(_pathSettings, mode: CanMoveModes.Fast);
                Settings.MovePoints = points;
                if (points != -1)
                {
                    ProcessingDone(AIMoveControlStatus.Done);
                }
                else
                {
                    _state += 1;
                    if (GetEngine().StrategicMap.AIExecutor.ProcessTimeLeft > 6)
                    {
                        ProcessCanMove();
                    }
                }

                break;
            case 1:
                _pathSettings.MovePointsMax = Settings.MovePointsMax;
                int canMove = GetEngine().StrategicMap.MoveControl.CanMove(_pathSettings, mode: CanMoveModes.Exact);
                Settings.MovePoints = canMove;
                Settings.TransportPath.Assign(_pathSettings.Path);
                ProcessingDone(AIMoveControlStatus.Done);
                break;
            default:
                break;
        }
    }

    // AIGroup.pas:3978
    public void SelectCombinedTransporterArmyMpT()
    {
        for (int terrain = 0; terrain <= 15; terrain++)
        {
            for (int overlay = -1; overlay <= 11; overlay++)
            {
                int points = _movePointTable[terrain][overlay - MovementTables.FirstOverlay];
                if (points == -1)
                {
                    points = _transportMovePointTable[terrain][overlay - MovementTables.FirstOverlay];
                    if (points != -1)
                    {
                        points = 8;
                    }
                }

                MovePointTable movePointTable = _pathSettings.MovePointTable;
                movePointTable[terrain][overlay - MovementTables.FirstOverlay] = (sbyte)points;
                _pathSettings.MovePointTable = movePointTable;
            }
        }
    }

    // AIGroup.pas:3993
    public bool CalculateTransportGaps(MovePath path, MovePointTable table)
    {
        int gapCount = 0;
        int firstGap = -1;
        int lastGap = -1;
        int index = path.Count - 1;
        bool isInGap = false;
        while (index > 1)
        {
            index -= 1;
            PathStep stepForLevel = path[index];
            PathStep stepForY = path[index];
            PathStep stepForX = path[index];
            MapField mapField = GetEngine().StrategicMap.MapContainer.GetField(stepForX.Location.X, stepForY.Location.Y, stepForLevel.Location.MapLevel);
            if (table.CostOf(mapField.TerrainNumber, overlayIndex: mapField.OverlayType.ToOriginal() - MovementTables.FirstOverlay) == -1)
            {
                if (!isInGap)
                {
                    if (firstGap == -1)
                    {
                        firstGap = index;
                    }

                    gapCount += 1;
                    isInGap = true;
                }
            }
            else
            {
                if (isInGap)
                {
                    lastGap = index + 1;
                    isInGap = false;
                }
            }
        }

        if (isInGap)
        {
            lastGap = 1;
        }
        if (gapCount != 0)
        {
            PathStep boardingStep = path[firstGap + 1];
            Settings.BoardingPoint = boardingStep.Location;
            PathStep sourceStep = path[firstGap];
            Settings.TransportSource = sourceStep.Location;
            PathStep arrivalStep = path[lastGap - 1];
            Settings.ArrivalPoint = arrivalStep.Location;
            PathStep destinationStep = path[lastGap];
            Settings.TransportDestination = destinationStep.Location;
            _multipleTransportGaps = gapCount > 1;
        }
        else
        {
            return false;
        }

        return true;
    }

    // AIGroup.pas:4037
    public void ProcessTransporterCanMove()
    {
        int points;
        switch (_state)
        {
            case 0:
                _pathSettings.MovePointTable = _movePointTable;
                _pathSettings.MovePointsMax = Settings.QuickMovePointsMax;
                points = GetEngine().StrategicMap.MoveControl.CanMove(_pathSettings, mode: CanMoveModes.Fast);
                Settings.MovePoints = points;
                if (points == -1)
                {
                    _state += 1;
                    if (GetEngine().StrategicMap.AIExecutor.ProcessTimeLeft > 6)
                    {
                        ProcessTransporterCanMove();
                    }
                }
                else
                {
                    ProcessingDone(AIMoveControlStatus.Done);
                }

                break;
            case 1:
                SelectCombinedTransporterArmyMpT();
                _pathSettings.MovePointsMax = Settings.MovePointsMax;
                _pathSettings.Mode = Settings.MoveMode | MoveModes.AvoidArmies;
                GetEngine().StrategicMap.MoveControl.ProcessMove(_pathSettings);
                if (_pathSettings.Path.Count != 0)
                {
                    PathStep stepForLevel = _pathSettings.Path[0];
                    PathStep stepForY = _pathSettings.Path[0];
                    PathStep stepForX = _pathSettings.Path[0];
                    int movePoints = _pathSettings.GetMovePoints(stepForX.Location.X, stepForY.Location.Y, stepForLevel.Location.MapLevel);
                    Settings.MovePoints = movePoints;
                    Settings.TransportPath.Assign(_pathSettings.Path);
                    if (CalculateTransportGaps(_pathSettings.Path, table: _movePointTable))
                    {
                        _state = 2;
                        _pathSettings.MovePointTable = _transportMovePointTable;
                        // This mode runs only for settings with a transporter.
                        MapCoordinate transporterLocation = Settings.Transporter!.GetLocation();
                        int locationX = transporterLocation.X;
                        int locationY = transporterLocation.Y;
                        int locationMapLevel = transporterLocation.MapLevel;
                        MapCoordinate mapCoordinate = new((sbyte)locationX, (sbyte)locationY, (sbyte)locationMapLevel);
                        _pathSettings.SetSourcePosition(mapCoordinate);
                        MapCoordinate location = Settings.TransportSource;
                        _pathSettings.SetDestinationPosition(location);

                        if (GetEngine().StrategicMap.AIExecutor.ProcessTimeLeft > 1)
                        {
                            ProcessTransporterCanMove();
                        }
                    }
                    else
                    {
                        ProcessingDone(AIMoveControlStatus.Done);
                    }
                }
                else
                {
                    ProcessingDone(AIMoveControlStatus.Done);
                }

                break;
            case 2:
                _pathSettings.MovePointsMax = Settings.QuickMovePointsMax;
                points = GetEngine().StrategicMap.MoveControl.CanMove(_pathSettings, mode: CanMoveModes.Fast);
                if (points == -1)
                {
                    _state = 3;
                    if (GetEngine().StrategicMap.AIExecutor.ProcessTimeLeft > 6)
                    {
                        ProcessTransporterCanMove();
                    }
                }
                else
                {
                    Settings.MovePoints += points;
                    if (_multipleTransportGaps)
                    {
                        MapCoordinate location = GetNextTransportDestination(Settings);
                        _pathSettings.SetDestinationPosition(location);

                        _multipleTransportGaps = false;
                        if (GetEngine().StrategicMap.AIExecutor.ProcessTimeLeft > 1)
                        {
                            ProcessTransporterCanMove();
                        }
                    }
                    else
                    {
                        ProcessingDone(AIMoveControlStatus.Done);
                    }
                }

                break;
            case 3:
                _pathSettings.MovePointTable = _transportMovePointTable;
                _pathSettings.MovePointsMax = Settings.MovePointsMax;
                points = GetEngine().StrategicMap.MoveControl.CanMove(_pathSettings, mode: CanMoveModes.Exact);
                if (points == -1)
                {
                    Settings.MovePoints = -1;
                    ProcessingDone(AIMoveControlStatus.Done);
                }
                else
                {
                    Settings.MovePoints += points;
                    if (_multipleTransportGaps)
                    {
                        MapCoordinate location = Settings.TransportDestination;
                        _pathSettings.SetDestinationPosition(location);

                        _multipleTransportGaps = false;
                        _state = 2;
                        if (GetEngine().StrategicMap.AIExecutor.ProcessTimeLeft > 1)
                        {
                            ProcessTransporterCanMove();
                        }
                    }
                    else
                    {
                        ProcessingDone(AIMoveControlStatus.Done);
                    }
                }

                break;
            default:
                break;
        }
    }

    // AIGroup.pas:4128
    public void Initialize(AIMoveControlSettings? settings)
    {
        AIMoveControlSettings? oldSettings = SettingsOrNull;
        _ = (oldSettings?.Release());

        _ = (settings?.AddRef());
        Settings = settings;
        if (SettingsOrNull is not null)
        {
            Settings.MovePoints = -1;
            Settings.TransportSource = Settings.TransportSource with { X = -1 };
            Settings.TransportDestination = Settings.TransportDestination with { X = -1 };
            Settings.BoardingPoint = Settings.BoardingPoint with { X = -1 };
            Settings.ArrivalPoint = Settings.ArrivalPoint with { X = -1 };
            Settings.Status = AIMoveControlStatus.Processing;
            _movePointTable = Settings.MovePointTable;
            Troop? transporter = Settings.Transporter;
            if (transporter is not null)
            {
                int moveTypesIndex = (byte)transporter.GetMoveTypes();
                _transportMovePointTable = MovementTables.MovePointTables[moveTypesIndex];
            }
        }
    }

    // AIGroup.pas:4152
    public bool CanMove(AIMoveControlSettings settings)
    {
        Reset();
        Initialize(settings);
        Status = AIMoveControlStatus.Processing;
        _pathSettings.Reset();
        _pathSettings.SetSourcePosition(Settings.Source);

        _pathSettings.Player = Settings.Player;
        _pathSettings.SetDestinationPosition(Settings.Destination);
        _pathSettings.MovePointsMax = Settings.MovePointsMax;
        _pathSettings.ArmyHexSprite = Settings.ArmyHexSprite;
        _pathSettings.Selection = Settings.Selection;
        _pathSettings.Mode = Settings.MoveMode;
        if (Settings.Transporter is null)
        {
            _mode = AIMoveControlMode.CanMove;
            _pathSettings.MovePointTable = _movePointTable;
            if (Settings.Source.MapLevel == Settings.Destination.MapLevel)
            {
                _state = 0;
                if (GetEngine().StrategicMap.AIExecutor.ProcessTimeLeft > 1)
                {
                    ProcessCanMove();
                }
            }
            else
            {
                _state = 1;
            }

            return true;
        }
        else
        {
            _mode = AIMoveControlMode.TransporterCanMove;
            ArmyHexSprite? armyHexSprite = Settings.Transporter.ArmyOwner?.GetArmyHexSprite();
            _pathSettings.TransporterArmy = armyHexSprite;
            if (Settings.Source.MapLevel == Settings.Destination.MapLevel)
            {
                _state = 0;
                if (GetEngine().StrategicMap.AIExecutor.ProcessTimeLeft > 1)
                {
                    ProcessTransporterCanMove();
                }
            }
            else
            {
                _state = 1;
            }

            return true;
        }
    }

    // AIGroup.pas:4191
    public void Cancel()
    {
        if (Status == AIMoveControlStatus.Processing)
        {
            ProcessingDone(AIMoveControlStatus.Canceled);
        }
    }

    // AIGroup.pas:4196
    public void Reset()
    {
        Cancel();
        Clear();
    }

    // AIGroup.pas:4202
    public bool Process()
    {
        if (Status == AIMoveControlStatus.Processing)
        {
            _processCycles += 1;
            switch (_mode)
            {
                case AIMoveControlMode.CanMove:
                    ProcessCanMove();
                    break;
                case AIMoveControlMode.TransporterCanMove:
                    ProcessTransporterCanMove();
                    break;
                default:
                    break;
            }
        }

        return Status == AIMoveControlStatus.Processing;
    }

    private static MapCoordinate GetNextTransportDestination(AIMoveControlSettings settings)
        => GateSwitches.EmulateOriginalBugs ? settings.TransportSource : settings.TransportDestination;
}

public enum AIMoveControlMode : byte
{
    CanMove = 0, TransporterCanMove = 1
}
