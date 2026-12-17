#nullable disable warnings
// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;

namespace Aow.Game.AI.Groups;

// state, targets, settings, buffer, transporter movement table, transporter, control
public sealed class AIMoveTargetSelector : EngineObject
{
    // AIGroup.pas:6375
    public AIMoveTargetSelector(CustomNode? owner) : base(owner)
    {
        _settings = RefCountedInitialization.Run(
            () => new MoveControlSettings(null),
            initialize: built => built.Holder = CreationHolder());
        try
        {
            _targets = new MoveTargetList(null) { Holder = CreationHolder() };
            _bufferedTargets = new MoveTargetList(null) { Holder = CreationHolder() };
            Units = new UnitUserList(null) { Holder = CreationHolder() };
        }
        catch
        {
            RefCountedInitialization.ReleaseOnFailure(_settings);
            throw;
        }
    }

    private int _state;
    private readonly MoveTargetList _targets;

    public AIMoveTargetSelectorStatus Status { get; private set; }

    private readonly MoveControlSettings _settings;

    public AIMoveTargetSelectorModes Mode { get; set; }

    private readonly MoveTargetList _bufferedTargets;

    private MoveTargetFoundEvent? _targetFound;

    internal void SetTargetFoundHandler(MoveTargetFoundEvent handler) => _targetFound = handler;

    private MovePointTable _transportMovePointTable;

    public MapCoordinate SourceLocation { get; internal set; }
    public AITargetInfo TargetInfo { get; internal set; } = new AITargetInfo();
    public MovePointTable MovePointTable { get; internal set; }

    public int MovePointsMax { get; set; }
    public int MovePointsMin { get; set; }

    private bool _holdsTransporterPin;
    private bool _disposed;
    private Troop? _transporter;

    public UnitUserList Units { get; }

    private AIGroupControl _control;

    // AIGroup.pas:6384
    // A second call returns. The child lists null their storage on the first call, and a repeat Clear reads that null.
    public override void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        SetTransporter(null);
        _ = _settings.Release();
        _targets?.Dispose();
        _bufferedTargets?.Dispose();
        Units?.Dispose();
        base.Dispose();
    }

    // AIGroup.pas:6393
    public void SetTransporter(Troop? transporter)
    {
        if (ReferenceEquals(_transporter, transporter))
        {
            return;
        }

        if (_transporter is not null)
        {
            Troop outgoing = _transporter;
            bool heldPin = _holdsTransporterPin;
            _holdsTransporterPin = false;
            _transporter = null;
            if (outgoing.IsDisposed)
            {
                if (heldPin)
                {
                    outgoing.DropDisposedHolderPin();
                }
            }
            else if (!heldPin || !outgoing.ReleaseHolderPin())
            {
                _ = outgoing.Release();
            }
        }

        if (transporter is not null)
        {
            _ = transporter.AddRef();
            _transporter = transporter;
            _holdsTransporterPin = transporter.AddHolderPin();
        }
    }

    // AIGroup.pas:6403
    public void Reset()
    {
        _state = 0;
        Status = AIMoveTargetSelectorStatus.Idle;
        _targetFound = null;
        MovePointTable movePointTable = MovePointTable;
        movePointTable.Fill(-1);
        MovePointTable = movePointTable;
        TargetInfo = new AITargetInfo();
        AITargetInfo targetInfo = TargetInfo;
        targetInfo.Player = null;
        TargetInfo = targetInfo;
        MovePointsMax = 250;
        MovePointsMin = 100;
        SetTransporter(null);
        SourceLocation = MapCoordinate.None;
        _targets.Clear();
        Mode = AIMoveTargetSelectorModes.None;
        Units.Clear();
    }

    // AIGroup.pas:6421
    public bool SetupArmy(ArmyHexSprite army, int selection)
    {
        Reset();
        MapCoordinate mapCoordinate = army.MapCoordinate;
        SourceLocation = mapCoordinate;
        Units.AddUnits(army.Army.Units, selection);
        AITargetInfo targetInfo = TargetInfo;
        targetInfo.Player = army.Army.Player;
        TargetInfo = targetInfo;
        if (TargetInfo.Player == PlayerId.Independent)
        {
            AITargetInfo targetInfo2 = TargetInfo;
            targetInfo2.IndependentRelation = (sbyte)army.Army.IndependentRelation;
            TargetInfo = targetInfo2;
        }

        _ = MovePointTable;
        MovePointTable movePointTable = army.Army.CreateMovePointTable(selection);
        MovePointTable = movePointTable;
        return true;
    }

    // AIGroup.pas:6432
    public void SetupTransport(Troop transporter, bool resetSettings)
    {
        if (resetSettings)
        {
            Reset();
        }

        SetTransporter(transporter);
        MovePointsMax = 0;
    }

    // AIGroup.pas:6439
    public void Done()
    {
        _state = -1;
        Status = AIMoveTargetSelectorStatus.Done;
    }

    // AIGroup.pas:6445
    public void TriggerTargetFound(MoveTarget target)
    {
        if (_targetFound is not null)
        {
            bool searchDone = false;
            _targetFound(target, ref searchDone);
            if (searchDone)
            {
                Done();
            }
        }
    }

    // AIGroup.pas:6456
    public bool ProcessBufferedTargets()
    {
        if (_bufferedTargets.Count != 0)
        {
            TriggerTargetFound(_bufferedTargets.GetTarget(0));
            MoveTarget target = _bufferedTargets.GetTarget(0);
            _ = _targets.AddChild(target);
            MoveTarget fBufferedTargetsTarget = _bufferedTargets.GetTarget(0);
            _ = _bufferedTargets.RemoveChild(fBufferedTargetsTarget);
        }

        return _bufferedTargets.Count != 0 && _state != -1;
    }

    // AIGroup.pas:6467
    public bool ProcessBufferedTransportTargets()
    {
        if (_transporter is null || _transporter.IsDisposed || _transporter.IsRetired)
        {
            SetTransporter(null);
            Done();
            return false;
        }

        if (_bufferedTargets.Count != 0)
        {
            List<int> gaps = [];
            MoveTarget target = _bufferedTargets.GetTarget(0);
            MapCoordinate coordinate106 = _transporter.GetLocation();
            int locationX = coordinate106.X;
            int locationY = coordinate106.Y;
            int locationMapLevel = coordinate106.MapLevel;
            MapCoordinate location = new((sbyte)locationX, (sbyte)locationY, (sbyte)locationMapLevel);
            bool valid;
            if (ListMovementGaps(GetEngine().StrategicMap, path: target.MovePath, table: MovePointTable, starts: gaps, ends: null) != 0)
            {
                _settings.Reset();
                _settings.Player = TargetInfo.Player;
                _settings.Mode |= MoveModes.LogProcessedMapFields | MoveModes.AI;
                _settings.SetSourcePosition(location);

                _settings.MovePointsMax = MovePointsMax;
                _settings.MovePointTable = _transportMovePointTable;
                int i = gaps.Count;
                valid = true;
                while (i != 0 && valid)
                {
                    i -= 1;
                    _settings.ResetState();
                    int item = gaps[i];
                    PathStep fMovePathItem = target.MovePath[item];
                    int gapsItem = gaps[i];
                    PathStep item2 = target.MovePath[gapsItem];
                    int item3 = gaps[i];
                    PathStep item4 = target.MovePath[item3];
                    _settings.SetDestinationPosition(item4.Location.X, item2.Location.Y, fMovePathItem.Location.MapLevel);
                    valid = GetEngine().StrategicMap.MoveControl.CanMove(_settings, mode: CanMoveModes.Fast) != -1;
                }
            }
            else
            {
                valid = true;
            }

            if (valid)
            {
                TriggerTargetFound(target);
                _ = _targets.AddChild(target);
            }

            _ = _bufferedTargets.RemoveChild(target);
        }

        return _bufferedTargets.Count != 0 && _state != -1;
    }

    // AIGroup.pas:6514
    public bool ProcessStates()
    {
        bool yield = false;
        AITargetData data;
        bool found;
        int i;
        MoveControlSettings settings;
        MapField? field;
        MoveTarget target;
        switch (_state)
        {
            case 0:
                if (MovePointsMax != 0)
                {
                    _bufferedTargets.Clear();
                    _settings.Reset();
                    _settings.Player = TargetInfo.Player;
                    _settings.Mode |= MoveModes.LogProcessedMapFields | MoveModes.AI;
                    _settings.SetSourcePosition(SourceLocation);

                    _settings.MovePointsMax = MovePointsMax;
                    _settings.MovePointTable = MovePointTable;
                    _ = _settings.Units.AddUnits(Units.Units);
                    _state = 1;
                }
                else
                {
                    _state = 10;
                }

                yield = false;
                break;
            case 1:
                _ = GetEngine().StrategicMap.MoveControl.Activate(_settings);
                bool processing = true;
                while (GetEngine().StrategicMap.AIExecutor.ProcessTimeLeft > 0 && processing)
                {
                    processing = GetEngine().StrategicMap.MoveControl.Process();
                }

                yield = processing;
                GetEngine().StrategicMap.MoveControl.Deactivate();
                if (_settings.Status != MoveControlSettingsStatus.Processing)
                {
                    _state = 2;
                }

                break;
            case 2:
                settings = _settings;
                found = false;
                i = settings.ProcessedMapFields.Count;
                while (i > 0 && !found)
                {
                    i -= 1;
                    field = settings.ProcessedMapFields.List[i];
                    if (field.HasAITarget)
                    {
                        MapCoordinate mapCoordinate = field.MapCoordinate;
                        if (_targets.IndexOfMapCoordinate(mapCoordinate) == -1 && field.GetAITarget(_control, info: TargetInfo, out data))
                        {
                            bool store = false;
                            bool deactivate = false;
                            target = RefCountedInitialization.Run(
                                () => new MoveTarget(null),
                                initialize: built =>
                                {
                                    built.Holder = CreationHolder();
                                    MapCoordinate fieldMapCoordinate = field.MapCoordinate;
                                    built.Location = fieldMapCoordinate;
                                    built.MovePoints = settings.GetMovePoints(field.HexX, field.HexY, field.HexLevel);
                                    built.TransporterId = -1;
                                    built.Data = data;
                                    if (Mode.Contains(AIMoveTargetSelectorModes.CreateMovePaths))
                                    {
                                        built.MovePath = [];
                                        StrategicMap strategicMap = GetEngine().StrategicMap;
                                        _ = strategicMap.MoveControl.Activate(_settings);
                                        strategicMap.MoveControl.CalculatePath(built.MovePath, field.HexX, field.HexY, field.HexLevel);
                                        store = built.MovePath.Count != 0;
                                        deactivate = true;
                                    }
                                    else
                                    {
                                        store = true;
                                    }
                                });
                            RefCountedInitialization.HandOffAndRelease(target, handOff: () =>
                            {
                                if (store)
                                {
                                    _ = _bufferedTargets.AddChild(target);
                                }

                                if (deactivate)
                                {
                                    GetEngine().StrategicMap.MoveControl.Deactivate();
                                }
                            });
                            found = true;
                        }
                    }

                    settings.ProcessedMapFields.Delete(i);
                }

                if (_settings.ProcessedMapFields.Count == 0)
                {
                    _bufferedTargets.SortOnMovePoints();
                    _state = 3;
                }

                yield = false;
                break;
            case 3:
                if (!ProcessBufferedTargets() && _state == 3)
                {
                    _state = 10;
                }

                yield = false;
                break;
            case 10:
                if (_transporter is { IsDisposed: true } or { IsRetired: true })
                {
                    SetTransporter(null);
                }

                if (MovePointsMin > 0 && _transporter is not null)
                {
                    _bufferedTargets.Clear();
                    _settings.Reset();
                    _settings.Player = TargetInfo.Player;
                    _settings.Mode |= MoveModes.LogProcessedMapFields | MoveModes.AI | MoveModes.AvoidArmies;
                    _settings.SetSourcePosition(SourceLocation);

                    _settings.MovePointsMax = MovePointsMin;
                    _settings.MovePointTable = MovePointTable;
                    _ = _settings.Units.AddUnits(Units.Units);
                    _transporter.CreateMovePointTable(out _transportMovePointTable);
                    for (int terrain = 0; terrain <= 15; terrain++)
                    {
                        for (int overlay = -1; overlay <= 11; overlay++)
                        {
                            if (_settings.MovePointTable[terrain][overlay - MovementTables.FirstOverlay] == -1 && _transportMovePointTable[terrain][overlay - MovementTables.FirstOverlay] != -1)
                            {
                                MovePointTable movePointTable = _settings.MovePointTable;
                                movePointTable[terrain][overlay - MovementTables.FirstOverlay] = 8;
                                _settings.MovePointTable = movePointTable;
                            }
                        }
                    }

                    _state = 11;
                }
                else
                {
                    Done();
                }

                yield = false;
                break;
            case 11:
                _ = GetEngine().StrategicMap.MoveControl.Activate(_settings);
                while (GetEngine().StrategicMap.MoveControl.Process() && GetEngine().StrategicMap.AIExecutor.ProcessTimeLeft > 0)
                {
                }

                GetEngine().StrategicMap.MoveControl.Deactivate();
                if (_settings.Status != MoveControlSettingsStatus.Processing)
                {
                    _state = 12;
                }

                break;
            case 12:
                if (_transporter is null || _transporter.IsDisposed || _transporter.IsRetired)
                {
                    SetTransporter(null);
                    Done();
                    yield = false;
                    break;
                }

                settings = _settings;
                found = false;
                i = settings.ProcessedMapFields.Count;
                while (i > 0 && !found)
                {
                    i -= 1;
                    field = settings.ProcessedMapFields.List[i];
                    if (field.HasAITarget)
                    {
                        MapCoordinate mapCoordinate = field.MapCoordinate;
                        if (_targets.IndexOfMapCoordinate(mapCoordinate) == -1 && field.GetAITarget(_control, info: TargetInfo, out data) && MovePointTable.CostOf(field.TerrainNumber, overlayIndex: field.OverlayType.ToOriginal() - MovementTables.FirstOverlay) >= 0)
                        {
                            target = RefCountedInitialization.Run(
                                () => new MoveTarget(null),
                                initialize: built =>
                                {
                                    built.Holder = CreationHolder();
                                    MapCoordinate fieldMapCoordinate = field.MapCoordinate;
                                    built.Location = fieldMapCoordinate;
                                    built.MovePoints = settings.GetMovePoints(field.HexX, field.HexY, field.HexLevel);
                                    built.TransporterId = _transporter.UnitId;
                                    built.Data = data;
                                    built.MovePath = [];
                                    StrategicMap engineStrategicMap = GetEngine().StrategicMap;
                                    _ = engineStrategicMap.MoveControl.Activate(_settings);
                                    engineStrategicMap.MoveControl.CalculatePath(built.MovePath, field.HexX, field.HexY, field.HexLevel);
                                    GetEngine().StrategicMap.MoveControl.Deactivate();
                                });
                            RefCountedInitialization.HandOffAndRelease(target, handOff: () => _ = _bufferedTargets.AddChild(target));
                            found = true;
                        }
                    }

                    settings.ProcessedMapFields.Delete(i);
                }

                if (_settings.ProcessedMapFields.Count == 0)
                {
                    _bufferedTargets.SortOnMovePoints();
                    _state = 13;
                }

                yield = false;
                break;
            case 13:
                if (!ProcessBufferedTransportTargets() && _state == 13)
                {
                    Done();
                }

                break;
            default:
                break;
        }

        return yield;
    }

    // AIGroup.pas:6677
    public bool Process()
    {
        try
        {
            bool yield = false;
            while (!yield && _state != -1 && GetEngine().StrategicMap.AIExecutor.ProcessTimeLeft > 0)
            {
                yield = ProcessStates();
            }
        }
        catch (Exception error)
        {
            HostLog.DebugFallback(RtlHost.Logger, error: error, location: "AIMoveTargetSelector.Process");
            _state = -1;
        }

        return _state != -1;
    }

    // AIGroup.pas:6690
    public bool Search(AIGroupControl control)
    {
        if (_transporter is { IsDisposed: true } or { IsRetired: true })
        {
            SetTransporter(null);
        }

        if (TargetInfo.Player is not null && _targetFound is not null && SourceLocation != MapCoordinate.None && (MovePointsMax > 0 || (MovePointsMin > 0 && _transporter is not null)))
        {
            _state = MovePointsMax > 0 ? 0 : 10;
            _control = control;
            Status = AIMoveTargetSelectorStatus.Searching;
            return true;
        }
        else
        {
            return false;
        }
    }

    private static int ListMovementGaps(StrategicMap? map, MovePath path, MovePointTable table, List<int> starts, List<int>? ends)
    {
        int number = path.Count - 1;
        int number2 = 0;
        bool flag = false;
        while (number > 1)
        {
            number--;
            MapCoordinate mapCoordinate = path[number].Location;
            MapCoordinate mapCoordinate2 = path[number].Location;
            MapCoordinate mapCoordinate3 = path[number].Location;
            MapField field = map.MapContainer.GetField(mapCoordinate3.X, mapCoordinate2.Y, mapCoordinate.MapLevel);
            if (table.CostOf(field.TerrainNumber, overlayIndex: field.OverlayType.ToOriginal() - MovementTables.FirstOverlay) == -1)
            {
                if (!flag)
                {
                    number2++;
                    starts?.Add(number);
                    flag = true;
                }
            }
            else if (flag)
            {
                ends?.Add(number);
                flag = false;
            }
        }
        if (flag)
        {
            ends?.Add(1);
        }
        return number2;
    }

    public delegate void MoveTargetFoundEvent(MoveTarget Target, ref bool SearchDone);
}

public enum AIMoveTargetSelectorStatus : byte
{
    Idle = 0, Searching = 1, Done = 2, Failed = 3, Invalidated = 4
}
