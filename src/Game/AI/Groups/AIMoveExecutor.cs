// Translated from AoWE.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.LegacyApplication;

namespace Aow.Game.AI.Groups;

// destination, control, control queue, moves, units, transporter, move limit, mode, state,
// status, player, process cycles, completion event
public sealed class AIMoveExecutor : EngineObject
{
    // AIGroup.pas:5976
    public AIMoveExecutor(CustomNode? owner) : base(owner)
    {
        Units = new AIMoveExecutorUnitList(null) { Holder = CreationHolder() };
        Moves = new AIMoveExecutorMoveQueue(null) { Holder = CreationHolder() };
        ControlQueue = [];
        Clear();
    }

    public MapCoordinate Destination { get; private set; }

    public AIMoveExecutorControl? Control { get; private set; }
    // The constructor makes the three members below. Only a disposed executor has none, and a reader that asks for
    // that state reads the nullable twin.
    [AllowNull]
    public List<int> ControlQueue { get => field!; private set; }
    [AllowNull]
    public AIMoveExecutorMoveQueue Moves { get => field!; private set; }
    public AIMoveExecutorMoveQueue? MovesOrNull => Moves;
    [AllowNull]
    public AIMoveExecutorUnitList Units { get => field!; private set; }
    public AIMoveExecutorUnitList? UnitsOrNull => Units;
    public AIMoveExecutorUnit? Transporter { get; private set; }
    public int MovePointsMax { get; private set; }
    public AIMoveExecutorModes Mode { get; set; }
    public int State { get; private set; }
    public AIMoveExecutorStatus Status { get; set; }

    // Whether the last move ended on a failure of its own and not on a change of the map.
    public bool HasFailed { get; private set; }

    private PlayerId? _player = PlayerId.Independent;
    [SuppressMessage("Style", "IDE0052:Remove unread private members", Justification = "Construction snapshots record this field, and the Delphi field is only written.")]
    private int _processCycles;

    private Action<object>? _done;

    internal void SetDoneHandler(Action<object>? handler) => _done = handler;

    // AIGroup.pas:5985
    public override void Dispose()
    {
        TeardownSequence teardown = new();
        teardown.Step("clear", step: Clear);
        teardown.Step("units", step: () => UnitsOrNull?.Dispose());
        Units = null;
        teardown.Step("moves", step: () => MovesOrNull?.Dispose());
        Moves = null;
        ControlQueue = null;
        teardown.Step("move executor", step: base.Dispose);
        teardown.Finish();
    }

    // AIGroup.pas:6017
    public override void Clear()
    {
        TeardownSequence teardown = new();
        teardown.Step("children", step: base.Clear);
        teardown.Step("move control", step: DeactivateMoveExecutorControl);
        teardown.Step("moves", step: () =>
        {
            if (Moves.Count != 0)
            {
                Moves.Clear();
            }
        });
        teardown.Step("transporter", step: () => Transporter?.Dispose());
        Transporter = null;
        teardown.Step("units", step: Units.Clear);
        Mode = AIMoveExecutorModes.Adjacent | AIMoveExecutorModes.Simultaneous;
        teardown.Finish();
    }

    // AIGroup.pas:5997
    public void ActivateMoveExecutorControl(Func<AIMoveExecutorControl>? createControl)
    {
        DeactivateMoveExecutorControl();
        if (createControl is not null)
        {
            Control = createControl();
            bool isActive = false;
            try
            {
                Control.Activate(this);
                isActive = true;
            }
            finally
            {
                if (!isActive)
                {
                    TeardownSequence.RunRelease("move control", release: DeactivateMoveExecutorControl);
                }
            }
        }
    }

    // AIGroup.pas:6007
    public void DeactivateMoveExecutorControl()
    {
        if (Control is not null)
        {
            TeardownSequence teardown = new();
            teardown.Step("deactivate move control", step: Control.Deactivate);
            teardown.Step("dispose move control", step: Control.Dispose);
            Control = null;
            teardown.Finish();
        }
    }

    // AIGroup.pas:6031
    public AIMoveExecutorUnit AddUnit(Troop troop)
    {
        if (_player is null)
        {
            _player = troop.Player;
        }
        else
        {
            if (_player != troop.Player)
            {
                throw new InvalidOperationException("Player mismatch!");
            }
        }

        if (Units.IndexOfUnitId(troop.UnitId) != -1)
        {
            throw new InvalidOperationException("Unit already exists! (TAIMoveExecuter)");
        }

        MapCoordinate troopLocation = troop.GetLocation();
        int locationX = troopLocation.X;
        int locationY = troopLocation.Y;
        int locationMapLevel = troopLocation.MapLevel;
        MapCoordinate location = new((sbyte)locationX, (sbyte)locationY, (sbyte)locationMapLevel);
        AIMoveExecutorUnit unitEntry = new(null) { Holder = CreationHolder() };
        unitEntry.Initialize(troop, location.X, location.Y, mapLevel: location.MapLevel);
        unitEntry.Owner = Units;
        return unitEntry;
    }

    // AIGroup.pas:6047
    public void AddUnits(UnitList units)
    {
        for (int i = units.Count - 1; i >= 0; i--)
        {
            _ = AddUnit(units.GetUnit(i));
        }
    }

    // AIGroup.pas:6053
    public void AddArmy(ArmyHexSprite army, int selection)
    {
        for (int i = 0, last = army.Army.Units.Count - 1; i <= last; i++)
        {
            if ((selection & 1) != 0)
            {
                _ = AddUnit(army.Army.Units.GetUnit(i));
            }

            selection >>>= 1;
        }
    }

    // AIGroup.pas:6063
    public void AddTransporter(Troop troop)
    {
        if (Transporter is not null)
        {
            throw new InvalidOperationException("Transporter already exists! (TAIMoveExecuter)");
        }

        int index = Units.IndexOfUnitId(troop.UnitId);
        if (index != -1)
        {
            Units.GetUnits(index).Dispose();
        }

        MapCoordinate troopLocation = troop.GetLocation();
        int locationX = troopLocation.X;
        int locationY = troopLocation.Y;
        int locationMapLevel = troopLocation.MapLevel;
        MapCoordinate location = new((sbyte)locationX, (sbyte)locationY, (sbyte)locationMapLevel);
        Transporter = new AIMoveExecutorUnit(null) { Holder = CreationHolder() };
        Transporter.Initialize(troop, location.X, location.Y, mapLevel: location.MapLevel);
    }

    // AIGroup.pas:6077
    public void InvalidateMove(ArmyHexSprite? army, int selection)
    {
        Status = AIMoveExecutorStatus.Invalidated;
        UpdateMoveResult();
        _done?.Invoke(this);
    }

    // The end of a move that threw. The original reaches it through the except of Process (AIGroup.pas:6269).
    internal void EndOnFailure()
    {
        HasFailed = true;
        Status = AIMoveExecutorStatus.Invalidated;
    }

    // AIGroup.pas:6084
    public void Reset()
    {
        Clear();
        HasFailed = false;
        Status = AIMoveExecutorStatus.Idle;
        State = 0;
        _done = null;
        ControlQueue.Clear();
        _player = null;
        MovePointsMax = 200;
    }

    // AIGroup.pas:6095
    public bool Validate()
    {
        bool isValid = true;
        if (Transporter is not null)
        {
            isValid = isValid && Transporter.Validate();
        }

        for (int i = Units.Count - 1; i >= 0; i--)
        {
            isValid = isValid && Units.GetUnits(i).Validate();
        }

        return isValid;
    }

    // AIGroup.pas:6106
    public AIMoveExecutorArmyList CreateArmies(AIMoveExecutorUnitStatuses status)
    {
        List<int> used = [];
        AIMoveExecutorArmyList armies = new(null) { Holder = CreationHolder() };
        for (int i = 0, last = Units.Count - 1; i <= last; i++)
        {
            if (used.IndexOf(i) == -1)
            {
                AIMoveExecutorUnit unitEntry = Units.GetUnits(i);
                if (status.Contains(unitEntry.Status.ToFlag()))
                {
                    used.Add(i);
                    AIMoveExecutorArmy army = new(null) { Holder = CreationHolder() };
                    army.Setup(unitEntry);
                    for (int j = 0, lastJ = Units.Count - 1; j <= lastJ; j++)
                    {
                        if (used.IndexOf(j) == -1)
                        {
                            unitEntry = Units.GetUnits(j);
                            if (status.Contains(unitEntry.Status.ToFlag()) && army.CanAdd(unitEntry))
                            {
                                _ = army.AddChild(unitEntry);
                                used.Add(j);
                            }
                        }
                    }

                    army.Owner = armies;
                }
            }
        }

        return armies;
    }

    // AIGroup.pas:6142
    public void FinishMoves() => Status = AIMoveExecutorStatus.Done;

    // AIGroup.pas:6147
    public void ExecuteMoves()
    {
        if (Moves.Count != 0)
        {
            State = 1;
        }
    }

    // AIGroup.pas:6152
    public void UnitsMoveDone()
    {
        foreach (AIMoveExecutorUnit unit in Units.Reverse())
        {
            if (unit.Status != AIMoveExecutorUnitStatus.Lost)
            {
                AIMoveExecutorUnit movedUnit = unit;
                unit.Troop.UnitStatus = movedUnit.Troop.UnitStatus | UnitStatuses.MoveDone;
            }
        }
    }

    // AIGroup.pas:6161
    // GetUnits(i) is the enumerated unit. TransportStatus is a field. FindLastIndex keeps the backward walk.
    public bool GetTransporting() => Units.FindLastIndex(static unit => unit.TransportStatus is AIMoveExecutorTransportStatus.Boarding or AIMoveExecutorTransportStatus.Transporting) != -1;

    // AIGroup.pas:6176
    public void UpdateMoveResult()
    {
        if (Status == AIMoveExecutorStatus.Done)
        {
            int index = 0;
            while (true)
            {
                bool isArrived = index != Units.Count;
                if (isArrived)
                {
                    AIMoveExecutorUnit unit = Units.GetUnits(index);
                    isArrived = unit.Location == Destination || Units.GetUnits(index).MoveResult == 2;
                }

                if (!isArrived)
                {
                    break;
                }

                index += 1;
            }

            if (index != Units.Count)
            {
                Status = AIMoveExecutorStatus.OutOfMovePoints;
            }
        }
    }

    // AIGroup.pas:6189
    public void ProcessExecuteMoves()
    {
        if (Moves.Count != 0)
        {
            int selection;
            ArmyHexSprite? army;
            if (Moves.Count > 1 && Mode.Contains(AIMoveExecutorModes.Simultaneous))
            {
                // The initialize step below sets it.
                TokenControl multiMoveControl = null!;
                MultiMoveTokenEvent multiMove = RefCountedInitialization.Run(
                    () => new MultiMoveTokenEvent(null),
                    initialize: built =>
                    {
                        built.Holder = CreationHolder();
                        built.Simultaneous = false;
                        for (int i = Moves.Count - 1; i >= 0; i--)
                        {
                            if (Moves.GetMoves(i).RetrieveArmy(out army, out selection))
                            {
                                ArmyDefaultMoveTokenEvent move = RefCountedInitialization.Run(
                                    () => new ArmyDefaultMoveTokenEvent(null),
                                    initialize: moveBuilt =>
                                    {
                                        moveBuilt.Holder = CreationHolder();
                                        AIMoveExecutorMove moves = Moves.GetMoves(i);
                                        if (!moveBuilt.Setup(army, selection, moves.Path, mode: ArmyMoveModes.None))
                                        {
                                            throw new InvalidOperationException("FAILURE: TAIMoveExecuter.ExecuteMoves");
                                        }

                                        Moves.GetMoves(i).SetUnitStatus(AIMoveExecutorUnitStatus.Moving);
                                    });
                                RefCountedInitialization.HandOffAndRelease(move, handOff: () => built.Events.Add(move));
                            }
                            else if (!GateSwitches.EmulateOriginalBugs)
                            {
                                Moves.GetMoves(i).SetUnitStatus(AIMoveExecutorUnitStatus.Failed);
                            }
                        }
                        multiMoveControl = GetEngine().StrategicMap.TokenManager.GetTokenControl(_player);
                    });
                RefCountedInitialization.HandOffAndRelease(multiMove, handOff: () => multiMoveControl.AddEvent(multiMove));
                Moves.Clear();
            }
            else
            {
                if (Moves.GetMoves(0).RetrieveArmy(out army, out selection))
                {
                    AIMoveExecutorMove moves = Moves.GetMoves(0);
                    if (!ArmyHexSprite.MoveArmy(army, selection, moves.Path))
                    {
                        Moves.GetMoves(0).SetUnitStatus(AIMoveExecutorUnitStatus.Failed);
                        Status = AIMoveExecutorStatus.Failed;
                    }
                    else
                    {
                        Moves.GetMoves(0).SetUnitStatus(AIMoveExecutorUnitStatus.Moving);
                    }
                }
                else if (!GateSwitches.EmulateOriginalBugs)
                {
                    Moves.GetMoves(0).SetUnitStatus(AIMoveExecutorUnitStatus.Failed);
                    Status = AIMoveExecutorStatus.Failed;
                }

                Moves.GetMoves(0).Dispose();
            }
        }
        else
        {
            State = 0;
        }
    }

    // AIGroup.pas:6232
    public void ProcessMoveExecutorControls()
    {
        int timeLeft = 5;
        while (timeLeft > 0 && (Control is not null || ControlQueue.Count != 0) && Status == AIMoveExecutorStatus.Busy && State == 0)
        {
            if (Control is not null)
            {
                if (!Control.Process())
                {
                    DeactivateMoveExecutorControl();
                }

                timeLeft = GetEngine().StrategicMap.AIExecutor.ProcessTimeLeft;
            }

            if (Control is null && ControlQueue.Count != 0 && Status == AIMoveExecutorStatus.Busy)
            {
                switch (ControlQueue[^1])
                {
                    case 0:
                        ActivateMoveExecutorControl(() => new DefaultMoveExecutorControl(null) { Holder = CreationHolder() });
                        break;
                    case 2:
                        ActivateMoveExecutorControl(() => new AdjacentMoveExecutorControl(null) { Holder = CreationHolder() });
                        break;
                    case 1:
                        ActivateMoveExecutorControl(() => new TransportMoveExecutorControl(null) { Holder = CreationHolder() });
                        break;
                    default:
                        break;
                }

                ControlQueue.RemoveAt(ControlQueue.Count - 1);
            }
        }

        if (Control is null && Status == AIMoveExecutorStatus.Busy && State == 0)
        {
            Status = AIMoveExecutorStatus.Done;
        }
    }

    // AIGroup.pas:6257
    public bool Process()
    {
        if (Validate())
        {
            try
            {
                if (Status == AIMoveExecutorStatus.Busy)
                {
                    _processCycles += 1;
                    if (State == 1)
                    {
                        ProcessExecuteMoves();
                    }

                    if (State == 0)
                    {
                        ProcessMoveExecutorControls();
                    }
                }
            }
            catch (Exception error)
            {
                HostLog.DebugFallback(RtlHost.Logger, error: error, location: "AIMoveExecutor.Process");
                EndOnFailure();
            }
        }
        else
        {
            Status = AIMoveExecutorStatus.Invalidated;
        }

        bool busy = Status == AIMoveExecutorStatus.Busy;
        if (!busy)
        {
            UpdateMoveResult();
            try
            {
                _done?.Invoke(this);
            }
            catch (Exception error)
            {
                HostLog.CaughtFailureAtSite(RtlHost.Logger, error: error, text: "MoveExecute.OnDone failed");
                ShowMessage("MoveExecute.OnDone failed");
            }
        }

        return busy;
    }

    // AIGroup.pas:6285
    public void SetupTransporter()
    {
        ControlQueue.Add(1);
        // The caller tested the transporter, and it stands with an army on the field that its entry names.
        int capacity = Transporter!.Troop.GetTransportCapacity();
        capacity = capacity > 4 ? capacity - 4 : 1;

        ArmyHexSprite? army = GetEngine().StrategicMap.MapContainer.GetField(Transporter.Location.X, Transporter.Location.Y, Transporter.Location.MapLevel).GetArmyHexSprite();

        int index = 0;
        Troop? troop;
        AIMoveExecutorUnit unitEntry;
        while (capacity > 0 && index != army!.Army.Units.Count)
        {
            troop = army.Army.Units.GetUnit(index);
            if (troop != Transporter.Troop)
            {
                if (Units.IndexOfUnitId(troop.UnitId) == -1 && !troop.GetTransporting())
                {
                    unitEntry = AddUnit(troop);
                    unitEntry.TransportStatus = AIMoveExecutorTransportStatus.Guarding;
                    capacity -= 1;
                }
            }

            index += 1;
        }

        index = 0;
        while (index != army!.Army.Units.Count)
        {
            troop = army.Army.Units.GetUnit(index);
            if (troop != Transporter.Troop)
            {
                if (Units.IndexOfUnitId(troop.UnitId) == -1)
                {
                    unitEntry = AddUnit(troop);
                    if (capacity > 0)
                    {
                        unitEntry.TransportStatus = AIMoveExecutorTransportStatus.Guarding;
                        capacity -= 1;
                    }
                    else
                    {
                        unitEntry.TransportStatus = AIMoveExecutorTransportStatus.Dumping;
                    }

                    // { The original revisits the index after adding a unit to the executer. }
                    index -= 1;
                }
            }

            index += 1;
        }

        Transporter.Status = AIMoveExecutorUnitStatus.Ready;
    }

    // AIGroup.pas:6332
    public bool ExecuteMove(int x, int y, int mapLevel)
    {
        bool started;
        if (Status != AIMoveExecutorStatus.Busy)
        {
            State = 0;
            _processCycles = 0;
            Destination = new MapCoordinate((sbyte)x, (sbyte)y, (sbyte)mapLevel);
            AIMoveExecutorArmyList aiMoveExecutorArmyList = CreateArmies(AIMoveExecutorUnitStatuses.Idle);
            foreach (AIMoveExecutorArmy army in aiMoveExecutorArmyList)
            {
                army.SetStatus(255, status: AIMoveExecutorUnitStatus.Ready);
            }

            if (aiMoveExecutorArmyList.Count != 0)
            {
                bool mustMove = aiMoveExecutorArmyList.Count != 1;
                if (!mustMove)
                {
                    AIMoveExecutorArmy onlyArmy = aiMoveExecutorArmyList.GetArmies(0);
                    mustMove = onlyArmy.Location != Destination;
                }

                if (mustMove)
                {
                    Status = AIMoveExecutorStatus.Busy;
                    ControlQueue.Add(Mode.Contains(AIMoveExecutorModes.Adjacent) && aiMoveExecutorArmyList.Count > 1 ? 2 : 0);

                    if (Transporter is not null)
                    {
                        SetupTransporter();
                    }

                    _ = Process();
                }
                else
                {
                    Status = AIMoveExecutorStatus.Done;
                    _ = Process();
                }

                started = true;
            }
            else
            {
                Status = AIMoveExecutorStatus.Failed;
                started = false;
            }

            aiMoveExecutorArmyList.Dispose();
        }
        else
        {
            started = false;
        }

        return started;
    }
}

public enum AIMoveExecutorStatus : byte
{
    Idle = 0, Busy = 1, Failed = 2, Done = 3, OutOfMovePoints = 4, Invalidated = 5
}
