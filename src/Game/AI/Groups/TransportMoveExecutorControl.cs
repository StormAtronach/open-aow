// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;

namespace Aow.Game.AI.Groups;

// meeting point
// The executor starts this control only when it has a transporter, and the units of the executor stand on the fields that
// their entries name. So the readers of the transporter and of the army on such a field read on.
public class TransportMoveExecutorControl(CustomNode? owner) : AIMoveExecutorControl(owner)
{

    // A path step with its cost, copied to the units' arrival points (see AIMoveExecutorUnit).
    private PathStep _meetingPoint;

    // AIGroup.pas:5741
    public override void CalculateMoves()
    {
        AIMoveExecutorArmyList aiMoveExecutorArmyList;
        int armyIndex;
        int timeLeft;
        int index;
        int selection;
        AIMoveExecutorArmy army;
        AIMoveExecutorMove? move;
        switch (State)
        {
            case 0:
                aiMoveExecutorArmyList = Executor.CreateArmies(AIMoveExecutorUnitStatuses.Ready | AIMoveExecutorUnitStatuses.Done);
                armyIndex = 0;
                timeLeft = 5;
                while (armyIndex < aiMoveExecutorArmyList.Count && MoveControl.Status != AIMoveControlStatus.Processing && timeLeft > 2)
                {
                    if (aiMoveExecutorArmyList.GetArmies(armyIndex).TransportStatus == AIMoveExecutorTransportStatus.Idle)
                    {
                        AIMoveControlSettings settings = RefCountedInitialization.Run(
                            () => new AIMoveControlSettings(null, done: CalculateTransportPathCallback),
                            initialize: built =>
                            {
                                built.Holder = CreationHolder();
                                aiMoveExecutorArmyList.GetArmies(armyIndex).RetrieveArmy(255, army: out ArmyHexSprite? armyHexSprite, armySelection: out selection);
                                built.Setup(armyHexSprite!, selection, Executor.Destination.X, Executor.Destination.Y, mapLevel: Executor.Destination.MapLevel);
                                built.Transporter = Executor.Transporter!.Troop;
                                built.MoveMode = MoveModes.AI;
                                MoveControl.Reset();
                            });
                        RefCountedInitialization.HandOffAndRelease(settings, handOff: () =>
                        {
                            _ = MoveControl.CanMove(settings);
                            if (MoveControl.Status != AIMoveControlStatus.Processing)
                            {
                                timeLeft = GetEngine().StrategicMap.AIExecutor.ProcessTimeLeft;
                            }
                        });
                    }

                    armyIndex += 1;
                }

                index = aiMoveExecutorArmyList.IndexOfTransportStatus(AIMoveExecutorTransportStatus.Idle);
                if (index == -1)
                {
                    if (!TransportDone())
                    {
                        State += 1;
                        UpdateTransportMeetingPoint();
                    }
                    else
                    {
                        Done();
                    }
                }

                aiMoveExecutorArmyList.Dispose();
                break;
            case 1:
                aiMoveExecutorArmyList = Executor.CreateArmies(AIMoveExecutorUnitStatuses.Ready);
                index = aiMoveExecutorArmyList.IndexOfTransportStatus(AIMoveExecutorTransportStatus.Arriving);
                if (index != -1)
                {
                    PathStep location = aiMoveExecutorArmyList.GetArmies(index).ArrivalPoint;
                    (move, _) = CreateMove(aiMoveExecutorArmyList.GetArmies(index), selection: 255, location.Location.X, location.Location.Y, location.Location.MapLevel, mode: CreateMoveModes.None);
                    aiMoveExecutorArmyList.GetArmies(index).SetTransportStatus(255, status: AIMoveExecutorTransportStatus.Done);
                    // { The original executes queued moves only when creation returns nil. }
                    if (move is null)
                    {
                        Executor.ExecuteMoves();
                    }
                }
                else
                {
                    State += 1;
                }

                aiMoveExecutorArmyList.Dispose();
                break;
            case 2:
                aiMoveExecutorArmyList = Executor.CreateArmies(AIMoveExecutorUnitStatuses.Ready | AIMoveExecutorUnitStatuses.Done);
                index = aiMoveExecutorArmyList.IndexOfTransportStatus(AIMoveExecutorTransportStatus.Boarding);
                bool isAtBoardingPoint = index != -1;
                if (isAtBoardingPoint)
                {
                    AIMoveExecutorArmy boardingArmy = aiMoveExecutorArmyList.GetArmies(index);
                    isAtBoardingPoint = boardingArmy.TransportSource == Executor.Transporter!.Location;
                }

                if (isAtBoardingPoint)
                {
                    // AIGroup.pas TTransportMEC.CalculateMoves state 2. TimeLeft starts at 5 and the loop keeps TimeLeft > 2.
                    // The loop does not lower TimeLeft, so the guard stays true.
                    armyIndex = 0;
                    timeLeft = 5;
                    while (armyIndex < aiMoveExecutorArmyList.Count && MoveControl.Status != AIMoveControlStatus.Processing && timeLeft > 2)
                    {
                        if (aiMoveExecutorArmyList.GetArmies(armyIndex).TransportStatus == AIMoveExecutorTransportStatus.Dumping)
                        {
                            DumpTransportUnits(aiMoveExecutorArmyList.GetArmies(armyIndex));
                        }

                        armyIndex += 1;
                    }

                    index = aiMoveExecutorArmyList.IndexOfTransportStatus(AIMoveExecutorTransportStatus.Dumping);
                    if (index == -1)
                    {
                        if (!TransportDone())
                        {
                            State += 1;
                        }
                        else
                        {
                            Done();
                        }
                    }
                }
                else
                {
                    State += 1;
                }

                aiMoveExecutorArmyList.Dispose();
                break;
            case 3:
                aiMoveExecutorArmyList = Executor.CreateArmies(AIMoveExecutorUnitStatuses.Ready);
                index = aiMoveExecutorArmyList.IndexOfTransportStatus(AIMoveExecutorTransportStatus.Transporting);
                bool isAtDestination = index != -1;
                if (isAtDestination)
                {
                    AIMoveExecutorArmy transportedArmy = aiMoveExecutorArmyList.GetArmies(index);
                    AIMoveExecutorArmy armiesArmies = aiMoveExecutorArmyList.GetArmies(index);
                    isAtDestination = transportedArmy.TransportDestination == armiesArmies.Location;
                }

                if (isAtDestination)
                {
                    AIMoveExecutorArmyList transporters = Executor.CreateArmies(AIMoveExecutorUnitStatuses.Ready | AIMoveExecutorUnitStatuses.Done);
                    armyIndex = 0;
                    while (armyIndex != transporters.Count)
                    {
                        bool canUnload = transporters.GetArmies(armyIndex).TransportStatus == AIMoveExecutorTransportStatus.Done;
                        if (canUnload)
                        {
                            AIMoveExecutorArmy armyForY = transporters.GetArmies(armyIndex);
                            AIMoveExecutorArmy armyForLevel = transporters.GetArmies(armyIndex);
                            AIMoveExecutorArmy armyForX = transporters.GetArmies(armyIndex);
                            canUnload = CanMoveTo(aiMoveExecutorArmyList.GetArmies(index), selection: 255, armyForX.Location.X, armyForY.Location.Y, armyForLevel.Location.MapLevel) == 255;
                        }

                        if (canUnload)
                        {
                            break;
                        }

                        armyIndex += 1;
                    }

                    if (armyIndex != transporters.Count)
                    {
                        AIMoveExecutorArmy aiMoveExecutorArmy = transporters.GetArmies(armyIndex);
                        AIMoveExecutorArmy armyForY = transporters.GetArmies(armyIndex);
                        AIMoveExecutorArmy armyForLevel = transporters.GetArmies(armyIndex);
                        AIMoveExecutorArmy armyForX = transporters.GetArmies(armyIndex);
                        (move, _) = CreateMove(aiMoveExecutorArmyList.GetArmies(index), selection: 255, armyForX.Location.X, armyForY.Location.Y, armyForLevel.Location.MapLevel, mode: CreateMoveModes.None);
                    }
                    else
                    {
                        PathStep location = aiMoveExecutorArmyList.GetArmies(index).ArrivalPoint;
                        (move, _) = CreateMove(aiMoveExecutorArmyList.GetArmies(index), selection: 255, location.Location.X, location.Location.Y, location.Location.MapLevel, mode: CreateMoveModes.None);
                    }

                    if (move is null)
                    {
                        aiMoveExecutorArmyList.GetArmies(index).SetStatus(255, status: AIMoveExecutorUnitStatus.Done);
                        Executor.Transporter!.Status = AIMoveExecutorUnitStatus.Done;
                    }
                    else
                    {
                        aiMoveExecutorArmyList.GetArmies(index).SetTransportStatus(255, status: AIMoveExecutorTransportStatus.Done);
                        Executor.ExecuteMoves();
                    }

                    transporters.Dispose();
                }

                aiMoveExecutorArmyList.Dispose();
                State += 1;
                break;
            case 4:
                if (Executor.Transporter!.Status == AIMoveExecutorUnitStatus.Ready)
                {
                    aiMoveExecutorArmyList = Executor.CreateArmies(AIMoveExecutorUnitStatuses.Ready | AIMoveExecutorUnitStatuses.Done);
                    index = aiMoveExecutorArmyList.IndexOfTransportStatus(AIMoveExecutorTransportStatus.Transporting);
                    if (index != -1)
                    {
                        MapCoordinate location = aiMoveExecutorArmyList.GetArmies(index).TransportDestination;
                        move = CreateTransporterMove(location.X, location.Y, mapLevel: location.MapLevel, queue: true);

                        if (move is null)
                        {
                            aiMoveExecutorArmyList.GetArmies(index).SetStatus(255, status: AIMoveExecutorUnitStatus.Done);
                            Executor.Transporter!.Status = AIMoveExecutorUnitStatus.Done;
                        }
                    }

                    aiMoveExecutorArmyList.Dispose();
                }

                State += 1;
                break;
            case 5:
                aiMoveExecutorArmyList = Executor.CreateArmies(AIMoveExecutorUnitStatuses.Ready);
                armyIndex = 0;
                timeLeft = 5;
                while (timeLeft > 2 && armyIndex != aiMoveExecutorArmyList.Count)
                {
                    if (aiMoveExecutorArmyList.GetArmies(armyIndex).TransportStatus == AIMoveExecutorTransportStatus.Boarding)
                    {
                        army = aiMoveExecutorArmyList.GetArmies(armyIndex);
                        if (army.BoardingPoint.X != -1 && army.Location != army.BoardingPoint)
                        {
                            (move, _) = CreateMove(aiMoveExecutorArmyList.GetArmies(armyIndex), selection: 255, army.BoardingPoint.X, army.BoardingPoint.Y, army.BoardingPoint.MapLevel, mode: CreateMoveModes.None);
                            if (move is null)
                            {
                                army.SetStatus(255, status: AIMoveExecutorUnitStatus.Done);
                            }

                            timeLeft = GetEngine().StrategicMap.AIExecutor.ProcessTimeLeft;
                        }
                    }

                    armyIndex += 1;
                }

                if (armyIndex == aiMoveExecutorArmyList.Count)
                {
                    State += 1;
                }

                aiMoveExecutorArmyList.Dispose();
                break;
            case 6:
                if (Executor.Transporter!.Status == AIMoveExecutorUnitStatus.Ready)
                {
                    aiMoveExecutorArmyList = Executor.CreateArmies(AIMoveExecutorUnitStatuses.Ready | AIMoveExecutorUnitStatuses.Queued | AIMoveExecutorUnitStatuses.Done);
                    index = aiMoveExecutorArmyList.IndexOfTransportStatus(AIMoveExecutorTransportStatus.Boarding);
                    if (index != -1)
                    {
                        AIMoveExecutorArmy aiMoveExecutorArmy = aiMoveExecutorArmyList.GetArmies(index);
                        if (Executor.Transporter!.Location != aiMoveExecutorArmy.TransportSource)
                        {
                            move = CreateTransporterMove(aiMoveExecutorArmy.TransportSource.X, aiMoveExecutorArmy.TransportSource.Y, mapLevel: aiMoveExecutorArmy.TransportSource.MapLevel, queue: true);
                            if (move is null)
                            {
                                Executor.Transporter!.Status = AIMoveExecutorUnitStatus.Done;
                            }
                        }
                    }

                    aiMoveExecutorArmyList.Dispose();
                }

                State += 1;
                break;
            case 7:
                if (Executor.Transporter!.Status == AIMoveExecutorUnitStatus.Ready)
                {
                    aiMoveExecutorArmyList = Executor.CreateArmies(AIMoveExecutorUnitStatuses.Ready | AIMoveExecutorUnitStatuses.Queued | AIMoveExecutorUnitStatuses.Done);
                    index = aiMoveExecutorArmyList.IndexOfTransportStatus(AIMoveExecutorTransportStatus.Boarding);
                    if (index != -1)
                    {
                        army = aiMoveExecutorArmyList.GetArmies(index);
                        if (army.WaitingForTransport() && Executor.Transporter!.Location == army.TransportSource)
                        {
                            selection = CanMoveTo(aiMoveExecutorArmyList.GetArmies(index), selection: 255, army.TransportSource.X, army.TransportSource.Y, army.TransportSource.MapLevel);
                            if (selection != 0)
                            {
                                (move, _) = CreateMove(aiMoveExecutorArmyList.GetArmies(index), selection, army.TransportSource.X, army.TransportSource.Y, army.TransportSource.MapLevel, mode: CreateMoveModes.None);
                                if (move is null)
                                {
                                    Executor.Transporter!.Status = AIMoveExecutorUnitStatus.Done;
                                }
                                else
                                {
                                    aiMoveExecutorArmyList.GetArmies(index).SetTransportStatus(selection, status: AIMoveExecutorTransportStatus.Transporting);
                                }
                            }
                            else
                            {
                                Executor.Transporter!.Status = AIMoveExecutorUnitStatus.Done;
                            }
                        }
                    }

                    aiMoveExecutorArmyList.Dispose();
                }

                State += 1;
                break;
            case 8:
                if (Executor.Moves.Count == 0)
                {
                    Done();
                }
                else
                {
                    State = 1;
                    Executor.ExecuteMoves();
                }

                break;
            default:
                break;
        }
    }

    // AIGroup.pas:5543
    public override void Done()
    {
        if (!TransportDone())
        {
            Executor.Status = AIMoveExecutorStatus.OutOfMovePoints;
        }

        for (int i = Executor.Units.Count - 1; i >= 0; i--)
        {
            AIMoveExecutorUnit unit = Executor.Units.GetUnits(i);
            if (unit.TransportStatus is AIMoveExecutorTransportStatus.Guarding or AIMoveExecutorTransportStatus.Dumped)
            {
                Executor.Units.GetUnits(i).Dispose();
            }
        }

        State = -1;
    }

    // AIGroup.pas:5465
    public AIMoveExecutorMove? CreateTransporterMove(int x, int y, int mapLevel, bool queue)
    {
        AIMoveExecutorMove? move = null;
        AIMoveExecutorArmy army = new(null)
        {
            Holder = CreationHolder()
        };
        army.Setup(Executor.Transporter!);
        for (int i = 0, last = Executor.Units.Count - 1; i <= last; i++)
        {
            AIMoveExecutorUnit unitEntry = Executor.Units.GetUnits(i);
            if (unitEntry.Location == Executor.Transporter!.Location)
            {
                _ = army.AddChild(unitEntry);
            }
        }

        AIMoveExecutorUnit transporter = Executor.Transporter!;
        ArmyHexSprite? armyHexSprite = GetEngine().StrategicMap.MapContainer.GetField(transporter.Location.X, transporter.Location.Y, transporter.Location.MapLevel).GetArmyHexSprite();

        MoveControlSettings settings = RefCountedInitialization.Run(
            () => new MoveControlSettings(null),
            initialize: built => built.Holder = CreationHolder());
        RefCountedInitialization.HandOffAndRelease(settings, handOff: () =>
        {
            settings.SetupArmy(armyHexSprite!, selection: 255);
            settings.SetDestinationPosition(x, y, mapLevel);
            GetEngine().StrategicMap.MoveControl.ProcessMove(settings);
            if (settings.Path.Count != 0)
            {
                int movePoints = armyHexSprite!.Army.MovePoints(255);
                int position = settings.Path.MovePointsToPosition(movePoints);
                if (position < settings.Path.Count - 1)
                {
                    while (true)
                    {
                        bool isBlocked = position != settings.Path.Count - 1;
                        if (isBlocked)
                        {
                            PathStep stepForY = settings.Path[position];
                            PathStep stepForLevel = settings.Path[position];
                            isBlocked = CanMoveTo(army, selection: 255, settings.Path[position].Location.X, stepForY.Location.Y, stepForLevel.Location.MapLevel) != 255;
                        }

                        if (!isBlocked)
                        {
                            break;
                        }

                        position += 1;
                    }

                    if (position < settings.Path.Count - 1)
                    {
                        move = new AIMoveExecutorMove(null) { Holder = CreationHolder() };
                        move.AddUnits(army, selection: 255);
                        for (int i = position, last = settings.Path.Count - 1; i <= last; i++)
                        {
                            PathStep step = settings.Path[i];
                            _ = move.Path.Add(step);
                        }

                        move.MovePoints = movePoints;
                        move.Moves = armyHexSprite.Army.Moves(255);
                        move.Source = new MapCoordinate(armyHexSprite.HexX, armyHexSprite.HexY, armyHexSprite.HexLevel);
                        move.Destination = new MapCoordinate((sbyte)x, (sbyte)y, (sbyte)mapLevel);
                        if (queue)
                        {
                            move.Owner = Executor.Moves;
                            move.SetUnitStatus(AIMoveExecutorUnitStatus.Queued);
                        }
                    }
                }
            }

            army.Dispose();
        });

        return move;
    }

    // AIGroup.pas:5525
    // GetUnits(i) is the enumerated unit. TransportStatus is a field. An empty list stays done.
    // FindLastIndex keeps the backward walk. A static predicate allocates nothing.
    public bool TransportDone() => Executor.Units.FindLastIndex(static unit => unit.TransportStatus is not (>= AIMoveExecutorTransportStatus.Arriving and <= AIMoveExecutorTransportStatus.Done)) < 0;

    // AIGroup.pas:5553
    public void DumpTransportUnits(AIMoveExecutorArmy army)
    {
        int transporting = 0;
        int others = 0;
        int index = 0;
        int last = army.Count - 1;
        for (; index <= last; index += 1)
        {
            if (army.GetUnits(index).Troop.GetTransporting())
            {
                transporting = (transporting | (1 << index)).TruncateToByte();
            }
            else
            {
                others = (others | (1 << index)).TruncateToByte();
            }
        }

        int selection;
        ArmyHexSprite? armyHexSprite;
        MoveControlSettings settings;
        MapField? field;
        bool found;
        if (transporting != 0)
        {
            army.RetrieveArmy(transporting, army: out armyHexSprite, armySelection: out selection);
            settings = RefCountedInitialization.Run(
                () => new MoveControlSettings(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.SetupArmy(armyHexSprite!, selection);
                    built.MovePointsMax = armyHexSprite!.Army.Moves(selection);
                    built.Mode |= MoveModes.LogProcessedMapFields;
                });
            RefCountedInitialization.HandOffAndRelease(settings, handOff: () =>
            {
                GetEngine().StrategicMap.MoveControl.ProcessMove(settings);
                DelphiList<MapField> fields = settings.ProcessedMapFields;
                found = false;
                index = 0;
                field = null;
                while (!found && index != fields.Count)
                {
                    // The index is below the count, and the move control lists only fields.
                    field = fields.List[index]!;
                    if (army.Location.X != field.HexX || army.Location.Y != field.HexY || army.Location.MapLevel != field.HexLevel)
                    {
                        found = CanMoveTo(army, selection: transporting, field.HexX, field.HexY, field.HexLevel) == transporting;
                    }

                    if (!found)
                    {
                        index += 1;
                    }
                }

                if (found)
                {
                    // The loop above left the field that it found.
                    (AIMoveExecutorMove? move, _) = CreateMove(army, selection: transporting, field!.HexX, field.HexY, field.HexLevel, mode: CreateMoveModes.None);
                    if (move is not null)
                    {
                        Executor.ExecuteMoves();
                        army.SetStatus(transporting, status: AIMoveExecutorUnitStatus.Done);
                        army.SetTransportStatus(transporting, status: AIMoveExecutorTransportStatus.Dumped);
                    }
                    else
                    {
                        Executor.Status = AIMoveExecutorStatus.OutOfMovePoints;
                    }
                }
                else
                {
                    army.SetTransportStatus(transporting, status: AIMoveExecutorTransportStatus.Guarding);
                }
            });
        }

        if (transporting == 0 && others != 0)
        {
            army.RetrieveArmy(others, army: out armyHexSprite, armySelection: out selection);
            settings = RefCountedInitialization.Run(
                () => new MoveControlSettings(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.SetupArmy(armyHexSprite!, selection);
                    built.MovePointsMax = armyHexSprite!.Army.Moves(selection);
                    built.Mode |= MoveModes.LogProcessedMapFields;
                });
            RefCountedInitialization.HandOffAndRelease(settings, handOff: () =>
            {
                GetEngine().StrategicMap.MoveControl.ProcessMove(settings);
                field = null;
                DelphiList<MapField> otherFields = settings.ProcessedMapFields;
                found = false;
                index = 0;
                while (!found && index != otherFields.Count)
                {
                    // The index is below the count, and the move control lists only fields.
                    field = otherFields.List[index]!;
                    if (army.Location.X != field.HexX || army.Location.Y != field.HexY || army.Location.MapLevel != field.HexLevel)
                    {
                        found = CanMoveTo(army, selection: others, field.HexX, field.HexY, field.HexLevel) == others;
                    }

                    if (!found)
                    {
                        index += 1;
                    }
                }

                if (found)
                {
                    // The loop above left the field that it found.
                    (AIMoveExecutorMove? move, _) = CreateMove(army, selection: others, field!.HexX, field.HexY, field.HexLevel, mode: CreateMoveModes.None);
                    if (move is not null)
                    {
                        Executor.ExecuteMoves();
                        army.SetStatus(others, status: AIMoveExecutorUnitStatus.Done);
                        army.SetTransportStatus(others, status: AIMoveExecutorTransportStatus.Dumped);
                    }
                    else
                    {
                        Executor.Status = AIMoveExecutorStatus.OutOfMovePoints;
                    }
                }
                else
                {
                    army.SetTransportStatus(others, status: AIMoveExecutorTransportStatus.Guarding);
                }
            });
        }
    }

    // AIGroup.pas:5638
    public void UpdateTransportMeetingPoint()
    {
        // { Addressability survives elimination of this assignment. }
        bool found = false;
        if ((Executor.Mode & (AIMoveExecutorModes.Adjacent | AIMoveExecutorModes.Attack)) != AIMoveExecutorModes.None)
        {
            AIMoveExecutorArmyList aiMoveExecutorArmyList = Executor.CreateArmies(AIMoveExecutorUnitStatuses.Ready);
            int index = aiMoveExecutorArmyList.Count;
            while (!found && index != 0)
            {
                index -= 1;
                AIMoveExecutorArmy army = aiMoveExecutorArmyList.GetArmies(index);
                found = army.TransportStatus is AIMoveExecutorTransportStatus.Boarding or AIMoveExecutorTransportStatus.Transporting;
                if (found)
                {
                    _meetingPoint = aiMoveExecutorArmyList.GetArmies(index).ArrivalPoint;
                }
            }

            if (!found)
            {
                index = aiMoveExecutorArmyList.Count;
            }

            while (!found && index != 0)
            {
                index -= 1;
                AIMoveExecutorArmy army = aiMoveExecutorArmyList.GetArmies(index);
                found = army.TransportStatus is AIMoveExecutorTransportStatus.Arriving or AIMoveExecutorTransportStatus.Done;
                if (found)
                {
                    _meetingPoint = new PathStep(Location: aiMoveExecutorArmyList.GetArmies(index).Location, MoveCost: 0);
                }
            }

            if (found)
            {
                MoveControlSettings settings = RefCountedInitialization.Run(
                    () => new MoveControlSettings(null),
                    initialize: built => built.Holder = CreationHolder());
                RefCountedInitialization.HandOffAndRelease(settings, handOff: () =>
                {
                    aiMoveExecutorArmyList.GetArmies(index).RetrieveArmy(255, army: out ArmyHexSprite? armyHexSprite, armySelection: out int selection);
                    settings.SetupArmy(armyHexSprite!, selection);
                    settings.SetSourcePosition(_meetingPoint.Location);
                    settings.SetDestinationPosition(Executor.Destination);
                    GetEngine().StrategicMap.MoveControl.ProcessMove(settings);
                    if (settings.Path.Count > 4)
                    {
                        _meetingPoint = settings.Path[^2];
                    }

                    foreach (AIMoveExecutorArmy army in aiMoveExecutorArmyList)
                    {
                        if (army.TransportStatus is (>= AIMoveExecutorTransportStatus.Boarding and <= AIMoveExecutorTransportStatus.Arriving) or AIMoveExecutorTransportStatus.Done)
                        {
                            foreach (AIMoveExecutorUnit unit in army)
                            {
                                unit.ArrivalPoint = _meetingPoint;
                            }
                        }
                    }
                });
            }

            aiMoveExecutorArmyList.Dispose();
        }

        if (!found)
        {
            // The location is reset and the cost stays, as the Delphi component writes left the flag byte.
            _meetingPoint = _meetingPoint with { Location = MapCoordinate.None };
        }
    }

    // AIGroup.pas:5691
    public void CalculateTransportPathCallback(object sender)
    {
        AIMoveExecutorArmyList armies = Executor.CreateArmies(AIMoveExecutorUnitStatuses.Ready);
        int index = armies.IndexOf(MoveControl.Settings.ArmyHexSprite, selection: MoveControl.Settings.Selection.TruncateToByte());
        AIMoveExecutorArmy? army = index != -1 ? armies.GetArmies(index) : null;

        if (army is not null && MoveControl.Settings.MovePoints != -1)
        {
            if (MoveControl.Settings.BoardingPoint.X != -1)
            {
                AIMoveControlSettings aiMoveControlSettings = MoveControl.Settings;
                index = aiMoveControlSettings.TransportPath.IndexOfMapCoordinate(aiMoveControlSettings.BoardingPoint.X, aiMoveControlSettings.BoardingPoint.Y, mapLevel: aiMoveControlSettings.BoardingPoint.MapLevel);
                while (true)
                {
                    bool isBlocked = index != aiMoveControlSettings.TransportPath.Count - 1;
                    if (isBlocked)
                    {
                        PathStep stepForY = aiMoveControlSettings.TransportPath[index];
                        PathStep stepForLevel = aiMoveControlSettings.TransportPath[index];
                        isBlocked = CanMoveTo(army, selection: 255, aiMoveControlSettings.TransportPath[index].Location.X, stepForY.Location.Y, stepForLevel.Location.MapLevel) != 255;
                    }

                    if (!isBlocked)
                    {
                        break;
                    }

                    index += 1;
                }

                aiMoveControlSettings.BoardingPoint = aiMoveControlSettings.TransportPath[index].Location;
                index = aiMoveControlSettings.TransportPath.IndexOfMapCoordinate(aiMoveControlSettings.ArrivalPoint.X, aiMoveControlSettings.ArrivalPoint.Y, mapLevel: aiMoveControlSettings.ArrivalPoint.MapLevel);
                while (true)
                {
                    bool isBlocked = index != 0;
                    if (isBlocked)
                    {
                        PathStep stepForY = aiMoveControlSettings.TransportPath[index];
                        PathStep stepForLevel = aiMoveControlSettings.TransportPath[index];
                        isBlocked = CanMoveTo(army, selection: 255, aiMoveControlSettings.TransportPath[index].Location.X, stepForY.Location.Y, stepForLevel.Location.MapLevel) != 255;
                    }

                    if (!isBlocked)
                    {
                        break;
                    }

                    index -= 1;
                }

                aiMoveControlSettings.ArrivalPoint = aiMoveControlSettings.TransportPath[index].Location;
                foreach (AIMoveExecutorUnit unitEntry in army)
                {
                    AIMoveExecutorUnit armyUnit = unitEntry;
                    unitEntry.TransportStatus = armyUnit.Location == Executor.Transporter!.Location
                        ? AIMoveExecutorTransportStatus.Transporting
                        : AIMoveExecutorTransportStatus.Boarding;

                    unitEntry.BoardingPoint = MoveControl.Settings.BoardingPoint;
                    unitEntry.ArrivalPoint = new PathStep(Location: MoveControl.Settings.ArrivalPoint, MoveCost: 0);
                    unitEntry.TransportSource = MoveControl.Settings.TransportSource;
                    unitEntry.TransportDestination = MoveControl.Settings.TransportDestination;
                }
            }
            else
            {
                foreach (AIMoveExecutorUnit unit in army)
                {
                    unit.TransportStatus = AIMoveExecutorTransportStatus.Arriving;
                }
            }
        }
        else
        {
            Executor.Status = AIMoveExecutorStatus.Failed;
        }

        armies.Dispose();
    }
}
