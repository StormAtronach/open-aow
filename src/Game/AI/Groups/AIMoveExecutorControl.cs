// Translated from AoWE.pas.
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;

namespace Aow.Game.AI.Groups;

// move control, executer, state
public partial class AIMoveExecutorControl : EngineObject
{
    // AIGroup.pas:4726
    public AIMoveExecutorControl(CustomNode? owner) : base(owner)
    {
        AIMoveControl moveControl = new(null);
        try
        {
            moveControl.Holder = CreationHolder();
        }
        catch
        {
            moveControl.Dispose();
            throw;
        }

        MoveControl = moveControl;
    }

    public AIMoveControl MoveControl { get; }

    // A free hexagon beside the destination and the move points that reach it. AIGroup.pas:4738
    // kept the pair in a TDoubleItemList, the location packed into column A. The list sorts with
    // the same quicksort on the points, so the order of equal points is the original's.
    private readonly record struct SurroundCandidate(MapCoordinate Location, int MovePoints);

    // The executor sets itself when it activates the control.
    public AIMoveExecutor Executor { get; private set; } = null!;
    public int State { get; protected set; }

    // AIGroup.pas:4732
    public override void Dispose()
    {
        MoveControl.Dispose();
        base.Dispose();
    }

    // AIGroup.pas:4738
    public virtual (AIMoveExecutorMove?, byte MoveResult) CreateMove(AIMoveExecutorArmy army, int selection, int x, int y, int mapLevel, CreateMoveModes mode)
    {
        AIMoveExecutorMove? move = null;
        // The units of the executor stand on the field that their entries name, so the field has their army.
        army.RetrieveArmy(selection, army: out ArmyHexSprite? armyHexSprite, out int armySelection);
        byte moveResult = 0;
        MoveControlSettings settings = RefCountedInitialization.Run(
            () => new MoveControlSettings(null),
            initialize: built => built.Holder = CreationHolder());
        RefCountedInitialization.HandOffAndRelease(settings, handOff: () =>
        {
            int points;
            if (mode.Contains(CreateMoveModes.SurroundNearest))
            {
                settings.MovePointsMax = army.MovePoints(255);
                settings.SetupArmy(armyHexSprite!, selection: armySelection);
                GetEngine().StrategicMap.MoveControl.ProcessMove(settings);
                MapLevel level = GetEngine().StrategicMap.MapContainer.GetMapLevel(mapLevel);
                RecordList<SurroundCandidate> candidates = [];
                HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, x, y, radius: 1);
                while (walk.Radius <= 1)
                {
                    if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
                    {
                        points = settings.GetMovePoints(walk.X, walk.Y, mapLevel);
                        MapField mapField = GetEngine().StrategicMap.MapContainer.GetField(walk.X, walk.Y, mapLevel);
                        if (points != 16777215 && (mapField.GetPlayer() is null || mapField.GetPlayer() == army.Player))
                        {
                            if (CanMoveTo(army, selection, walk.X.TruncateToSByte(), walk.Y.TruncateToSByte(), mapLevel) == selection)
                            {
                                _ = candidates.Add(new SurroundCandidate(Location: new MapCoordinate((sbyte)walk.X, (sbyte)walk.Y, (sbyte)mapLevel), MovePoints: points));
                            }
                        }
                    }

                    HexNumberWalkData.WalkToNextHexNumber(ref walk);
                }

                if (candidates.Count != 0)
                {
                    candidates.Sort(static (in first, in second) => first.MovePoints - second.MovePoints);
                    MapCoordinate location = candidates[0].Location;
                    x = location.X;
                    y = location.Y;
                    mapLevel = location.MapLevel;
                    GetEngine().StrategicMap.MoveControl.CalculatePath(settings, settings.Path, x, y, L: mapLevel);
                }
            }
            else
            {
                settings.MovePointsMax = Executor.MovePointsMax;
                settings.SetupArmy(armyHexSprite!, selection: armySelection);
                settings.SetDestinationPosition(x, y, mapLevel);
                GetEngine().StrategicMap.MoveControl.ProcessMove(settings);
            }
            if (settings.Path.Count != 0)
            {
                points = armyHexSprite!.Army.MovePoints(armySelection);
                int position = settings.Path.MovePointsToPosition(points);
                if (!mode.Contains(CreateMoveModes.Surround) && settings.Path[position].Location.X == Executor.Destination.X && settings.Path[position].Location.Y == Executor.Destination.Y && settings.Path[position].Location.MapLevel == Executor.Destination.MapLevel)
                {
                    army.SetMoveResult(selection, moveResult: 2);
                }

                moveResult = position == 0 ? (byte)2 : (byte)0;

                if (mode.Contains(CreateMoveModes.Surround) && position == 0)
                {
                    position += 1;
                }

                if (position < settings.Path.Count - 1)
                {
                    while (true)
                    {
                        bool isBlocked = position != settings.Path.Count - 1;
                        if (isBlocked)
                        {
                            PathStep stepForY = settings.Path[position];
                            PathStep stepForLevel = settings.Path[position];
                            isBlocked = CanMoveTo(army, selection, settings.Path[position].Location.X, stepForY.Location.Y, stepForLevel.Location.MapLevel) != selection;
                        }

                        if (!isBlocked)
                        {
                            break;
                        }

                        position += 1;
                        if (moveResult == 2)
                        {
                            moveResult = 1;
                        }
                    }

                    if (position < settings.Path.Count - 1)
                    {
                        move = new AIMoveExecutorMove(null) { Holder = CreationHolder() };
                        move.AddUnits(army, selection);
                        for (int i = position, last = settings.Path.Count - 1; i <= last; i++)
                        {
                            PathStep step = settings.Path[i];
                            _ = move.Path.Add(step);
                        }

                        move.MovePoints = points;
                        move.Moves = armyHexSprite.Army.Moves(armySelection);
                        move.Source = new MapCoordinate(armyHexSprite.HexX, armyHexSprite.HexY, armyHexSprite.HexLevel);
                        move.Destination = new MapCoordinate((sbyte)x, (sbyte)y, (sbyte)mapLevel);
                        if (!mode.Contains(CreateMoveModes.DoNotQueue))
                        {
                            move.SetOwner(Executor.Moves);
                            move.SetUnitStatus(AIMoveExecutorUnitStatus.Queued);
                        }
                    }
                }
            }
            else
            {
                moveResult = army.Location.X == x && army.Location.Y == y && army.Location.MapLevel == mapLevel ? (byte)2 : (byte)3;

                if (Executor.Destination.X == settings.Source.X && Executor.Destination.Y == settings.Source.Y && Executor.Destination.MapLevel == settings.Source.MapLevel)
                {
                    army.SetMoveResult(selection, moveResult: 2);
                    army.SetStatus(selection, status: AIMoveExecutorUnitStatus.Done);
                }
            }
        });
        return (move, moveResult);
    }

    // AIGroup.pas:4854
    public virtual int CanMoveTo(AIMoveExecutorArmy army, int selection, int x, int y, int mapLevel)
    {
        int unitCount = 0;
        int transporterCount = 0;
        int capacity = 8;
        bool isAllowed = true;
        MapField mapField = GetEngine().StrategicMap.MapContainer.GetField(x, y, mapLevel);
        ArmyHexSprite? armyHexSprite = mapField.GetArmyHexSprite();
        int result = 0;
        int position;
        if (armyHexSprite is not null && armyHexSprite.Army.Player == army.Player)
        {
            Army existingArmy = armyHexSprite.Army;
            position = 0;
            int last = existingArmy.Units.Count - 1;
            for (; position <= last; position += 1)
            {
                Troop? troop = armyHexSprite.Army.Units.GetUnit(position);
                int index = Executor.Units.IndexOfUnitId(troop.UnitId);
                if (index == -1 || Executor.Units.GetUnits(index).Status != AIMoveExecutorUnitStatus.Queued)
                {
                    unitCount += 1;
                    if (troop.GetTransporter())
                    {
                        transporterCount += 1;
                        if (troop.GetTransportCapacity() + 1 < capacity)
                        {
                            capacity = troop.GetTransportCapacity() + 1;
                        }
                    }
                }
            }
        }
        else
        {
            if ((Executor.Destination.X != x || Executor.Destination.Y != y || Executor.Destination.MapLevel != mapLevel) && mapField.GetPlayer() is not null && mapField.GetPlayer() != army.Player)
            {
                isAllowed = false;
            }
        }

        if (isAllowed)
        {
            position = 0;
            int last = Executor.Moves.Count - 1;
            AIMoveExecutorUnit? transporter;
            for (; position <= last; position += 1)
            {
                AIMoveExecutorMove move = Executor.Moves.GetMoves(position);
                if (move.Path[0].Location.X == x && move.Path[0].Location.Y == y && move.Path[0].Location.MapLevel == mapLevel)
                {
                    unitCount += move.Count;
                    transporter = move.Transporter(255);
                    if (transporter is not null)
                    {
                        transporterCount += 1;
                        if (transporter.Troop.GetTransportCapacity() + 1 < capacity)
                        {
                            capacity = transporter.Troop.GetTransportCapacity() + 1;
                        }
                    }
                }
            }

            transporter = army.Transporter(selection);
            if (transporter is null || transporterCount == 0)
            {
                if (transporter is not null)
                {
                    if (transporter.Troop.GetTransportCapacity() + 1 < capacity)
                    {
                        capacity = transporter.Troop.GetTransportCapacity() + 1;
                    }
                }

                int excess = army.SelectionCount(selection) + unitCount - capacity;
                if (excess > 0)
                {
                    if (transporter is null)
                    {
                        position = 8;
                        selection = army.ValidateSelection(selection);
                        result = selection;
                        while (excess != 0 && result != 0)
                        {
                            position -= 1;
                            if ((selection & 0b1000_0000) != 0)
                            {
                                result &= ~(1 << position);
                                excess -= 1;
                            }

                            selection = (selection & 0b0111_1111) << 1;
                        }
                    }
                    else
                    {
                        result = 0;
                    }
                }
                else
                {
                    result = selection;
                }
            }
            else
            {
                result = 0;
            }
        }

        return !isAllowed ? 0 : result;
    }

    // AIGroup.pas:4952
    public virtual void CalculateMoves() => Done();

    // AIGroup.pas:4942
    public virtual void Activate(AIMoveExecutor executor)
    {
        Executor = executor;
        State = 0;
    }

    // AIGroup.pas:4948
    public virtual void Deactivate()
    {
    }

    // AIGroup.pas:4957
    public virtual void Done() => State = -1;

    // AIGroup.pas:4962
    public virtual bool Process()
    {
        int timeLeft = 5;
        if (MoveControl.Status == AIMoveControlStatus.Processing)
        {
            _ = MoveControl.Process();
        }

        while (MoveControl.Status != AIMoveControlStatus.Processing && timeLeft > 0 && Executor.Status == AIMoveExecutorStatus.Busy && Executor.State == 0 && State != -1)
        {
            CalculateMoves();
            timeLeft = GetEngine().StrategicMap.AIExecutor.ProcessTimeLeft;
        }

        return State != -1;
    }
}
