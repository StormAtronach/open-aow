// Translated from AoWE.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Collections;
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

// cycles, group, status, location, army, army sprite, selection, targets, strengths, max
// strength, move table, immunity, predictor, move executer, recruitment, production locations,
// plugin, state
public class AIGroupControl : EngineObject
{

    // AIGroup.pas:973
    public AIGroupControl(CustomNode? owner) : base(owner)
    {
        Targets = new AIGroupControlTargetList(null)
        {
            Holder = CreationHolder(),
            Control = this
        };
        RecruitmentGroups = new AIRecruitmentGroupList(null) { Holder = CreationHolder() };
        ProductionLocations = new AIGroupProductionLocationList(null) { Holder = CreationHolder() };
        CombatPredictor = new CombatPredictor(this);
    }

    private int _processCycles;

    // The group that creates the control sets itself.
    public AIGroup Group { get; set; } = null!;

    // GroupControlClass constructs a control matching its AIGroup subclass.
    protected T GetGroup<T>() where T : AIGroup => (T)Group;

    [SuppressMessage("Style", "IDE0052:Remove unread private members", Justification = "Construction snapshots record this field, and the Delphi field is only written.")]
    private Statuses _status;

    public MapCoordinate Location { get; private set; }
    // Validate finds it on the field of the group. A group whose units left the map has none.
    [AllowNull]
    public Army Army { get => field!; private set; }

    // Validate finds it on the field of the group. A field without an army gives none.
    [AllowNull]
    public ArmyHexSprite ArmyHexSprite { get => field!; private set; }

    public int Selection { get; private set; }

    public AIGroupControlTargetList Targets { get; }

    private readonly int[] _strength = new int[10];

    public int StrengthMax { get; private set; }

    public MovePointTable MovePointTable { get; private set; }

    private DamageTypes _immunityTypes;

    public CombatPredictor CombatPredictor { get; }
    // Activate takes it from the player of the group.
    public AIMoveExecutor MoveExecutor { get; private set; } = null!;
    public AIRecruitmentGroupList RecruitmentGroups { get; }
    public AIGroupProductionLocationList ProductionLocations { get; }

    private AIGroupTask? _aiGroupTask;

    // A group whose move failed plans anew, as in the original. A group that draws its target at random gets another
    // one, so a few tries can still find a move that works. After this many failures without progress the day
    // of the group ends here (docs/specs/deviations.md section 153).
    private const int FailedMoveLimit = 8;

    // The failed moves since the group last made progress, and its move points at the last one. A move that ends
    // without a failure does not start the count again, because it can be a move without cost.
    private int _failedMoveCount;
    private int? _movePointsAtFailedMove;

    public int State { get; set; }

    // AIGroup.pas:983
    public override void Dispose()
    {
        DeactivatePlugin();
        CombatPredictor.Dispose();
        Targets.Dispose();
        RecruitmentGroups.Dispose();
        ProductionLocations.Dispose();
        _ = Group.Release();
        base.Dispose();
    }

    // AIGroup.pas:1084
    public virtual void MoveExecutorDone(object sender)
    {
        if (Group.Transporter is not null && !MoveExecutor.GetTransporting())
        {
            _ = Group.DeleteUnit(Group.Transporter);
        }

        if (MoveExecutor.HasFailed)
        {
            RecordFailedMove();
        }

        if (MoveExecutor.Status == AIMoveExecutorStatus.Invalidated)
        {
            if (_failedMoveCount >= FailedMoveLimit)
            {
                Done();
            }
            else
            {
                State = 0;
            }
        }
        else
        {
            if (MoveExecutor.Status == AIMoveExecutorStatus.Failed)
            {
                if (!Group.Status.Contains(AIGroupStatuses.Split))
                {
                    if (!Split())
                    {
                        Done();
                    }
                }
                else
                {
                    Done();
                }
            }
        }
    }

    // Counts the failed moves in a row that left the group with the same move points. A group that spent move
    // points made progress, so its count starts again.
    private void RecordFailedMove()
    {
        int movePoints = Group.Units.Sum(static troop => troop.GetMovePoints());
        _failedMoveCount = _movePointsAtFailedMove == movePoints ? _failedMoveCount + 1 : 1;
        _movePointsAtFailedMove = movePoints;
    }

    // AIGroup.pas:1165
    public virtual void TargetFoundEvent(AIGroupTargetFinder sender, AIGroupControlTarget target, ref bool searchDone) => Targets.Add(target);

    // AIGroup.pas:1155
    public virtual void RecruitmentGroupFoundEvent(AIRecruitmentGroup group, in bool searchDone) => RecruitmentGroups.Add(group);

    // AIGroup.pas:1160
    public virtual void ProductionLocationFoundEvent(AIGroupProductionLocation location, in bool searchDone) => ProductionLocations.Add(location);

    // AIGroup.pas:1266
    public virtual bool Validate()
    {
        if (!Group.Status.Contains(AIGroupStatuses.Done))
        {
            MapCoordinate groupLocation = Group.GetLocation();
            int locationX = groupLocation.X;
            int locationY = groupLocation.Y;
            int locationMapLevel = groupLocation.MapLevel;
            Location = new MapCoordinate((sbyte)locationX, (sbyte)locationY, (sbyte)locationMapLevel);
            if (Location.X != -1)
            {
                ArmyHexSprite = GetEngine().StrategicMap.MapContainer.GetFieldMapCoordinate(Location).GetArmyHexSprite();
                _ = Army;
                _ = (byte)Selection;
                _ = RetrieveGroupArmy(Location.X, Location.Y, mapLevel: Location.MapLevel, out Army? army, out int selection);
                Army = army;
                Selection = selection;
                UpdateGroupChanges();
                return true;
            }
            else
            {
                return false;
            }
        }
        else
        {
            return false;
        }
    }

    // AIGroup.pas:1246
    public virtual void ProcessStates() => Done();

    // AIGroup.pas:1251
    public virtual void ProcessStatesLooped() => Done();

    // AIGroup.pas:1170
    public virtual bool Split()
    {
        int x = default;
        int y = default;
        int mapLevel = default;
        bool result = false;
        bool finished = false;
        while (!finished)
        {
            int index = Group.Units.Count;
            bool found = false;
            while (!found && index != 0)
            {
                index -= 1;
                MapCoordinate strayLocation = Group.Units.GetUnit(index).GetLocation();
                x = strayLocation.X;
                y = strayLocation.Y;
                mapLevel = strayLocation.MapLevel;
                found = x != Location.X || y != Location.Y || mapLevel != Location.MapLevel;
            }

            if (found)
            {
                GroupBehavior behavior = Group.GroupClass.Behavior;
                AIGroup group = GetEngine().StrategicMap.AIGroupManager.CreateGroup(Group.Player, relation: Group.IndependentRelation, behavior);
                RefCountedInitialization.HandOffAndRelease(group, handOff: () =>
                {
                    group.Status |= AIGroupStatuses.Split;
                    index = Group.Units.Count - 1;
                    for (; index >= 0; index -= 1)
                    {
                        MapCoordinate unitLocation = Group.Units.GetUnit(index).GetLocation();
                        int unitX = unitLocation.X;
                        int unitY = unitLocation.Y;
                        int unitMapLevel = unitLocation.MapLevel;
                        if (x == unitX && y == unitY && mapLevel == unitMapLevel)
                        {
                            _ = group.AddUnit(Group.Units.GetUnit(index));
                        }
                    }

                    if (group.Units.Count != 0)
                    {
                        Group.Status |= AIGroupStatuses.Split;
                        result = true;
                    }
                });
            }
            else
            {
                finished = true;
            }
        }

        return result;
    }

    // AIGroup.pas:1214
    public virtual void Activate()
    {
        State = 0;
        StrategicMap strategicMap = GetEngine().StrategicMap;
        MoveExecutor = strategicMap.Players.GetPlayers(Group.Player).AIControl.MoveExecutor;
        strategicMap.AIExecutor.UseProcessTime(100);
        _status |= Statuses.Activated;
    }

    // AIGroup.pas:1222
    public virtual void Deactivate()
    {
        MoveExecutor.SetDoneHandler(null);
        _status &= ~Statuses.Activated;
    }

    // AIGroup.pas:1101
    public virtual void ResetME()
    {
        MoveExecutor.Reset();
        MoveExecutor.SetDoneHandler(MoveExecutorDone);
    }

    // AIGroup.pas:1107
    public virtual void SetupME()
    {
        ResetME();
        Troop? troop = Group.Leader;
        if (troop is not null)
        {
            _ = MoveExecutor.AddUnit(troop);
        }

        for (int i = 0, last = Group.Units.Count - 1; i <= last; i++)
        {
            if (Group.Units.GetUnit(i) != Group.Leader)
            {
                Troop? unit = Group.Units.GetUnit(i);
                _ = MoveExecutor.AddUnit(unit);
            }
        }

        if (!Group.GetAdjacent())
        {
            MoveExecutor.Mode &= ~AIMoveExecutorModes.Adjacent;
        }

        troop = Group.Transporter;
        if (troop is not null)
        {
            MoveExecutor.AddTransporter(troop);
        }
    }

    // AIGroup.pas:1124
    public virtual void ExecuteME(int x, int y, int mapLevel)
    {
        MapField field = GetEngine().StrategicMap.MapContainer.GetField(x, y, mapLevel);
        if (field.GetPlayer() is not null && field.GetPlayer() != Group.Player)
        {
            MoveExecutor.Mode |= AIMoveExecutorModes.Adjacent | AIMoveExecutorModes.Attack;
        }

        _ = MoveExecutor.ExecuteMove(x, y, mapLevel);
    }

    // AIGroup.pas:994
    public void Done()
    {
        Group.Status |= AIGroupStatuses.Done;
        State = -1;
    }

    // AIGroup.pas:1000
    public int GetStrengthMax(DamageTypes damageTypes)
    {
        int result = 0;
        for (int damageTypeOrdinal = (int)DamageType.Fire; damageTypeOrdinal <= (int)DamageType.NonSpecific; damageTypeOrdinal++)
        {
            DamageType damageType = (DamageType)damageTypeOrdinal;
            if (damageTypes.Contains(damageType.ToFlag()) && result < _strength[(int)damageType])
            {
                result = _strength[(int)damageType];
            }
        }

        return result;
    }

    // AIGroup.pas:1010
    public void UpdateGroupChanges()
    {
        if (Group.Status.Contains(AIGroupStatuses.Changed) || _processCycles == 1)
        {
            _immunityTypes = AbilityRules.AllDamageTypes;
            StrengthMax = 0;
            Array.Clear(_strength);
            if (Group.Units.Count != 0)
            {
                MovePointTable openTable = MovePointTable;
                openTable.Fill(1);
                MovePointTable = openTable;
            }
            else
            {
                MovePointTable closedTable = MovePointTable;
                closedTable.Fill(-1);
                MovePointTable = closedTable;
            }

            for (int i = Group.Units.Count - 1; i >= 0; i--)
            {
                Troop? troop = Group.Units.GetUnit(i);
                _immunityTypes = troop.GetImmunityTypes() & _immunityTypes;
                troop.CreateMovePointTable(out MovePointTable troopTable);
                MovePointTable groupTable = MovePointTable;
                groupTable.Maximize(troopTable);
                MovePointTable = groupTable;
                for (int damageTypeOrdinal = (int)DamageType.Fire; damageTypeOrdinal <= (int)DamageType.NonSpecific; damageTypeOrdinal++)
                {
                    DamageType damageType = (DamageType)damageTypeOrdinal;
                    int strength = troop.GetStrength(damageType);
                    _strength[(int)damageType] += strength;
                }

                int strengthMax = troop.GetStrengthMax(AbilityRules.AllDamageTypes);
                StrengthMax += strengthMax;
            }

            Group.Status &= ~AIGroupStatuses.Changed;
        }
    }

    // AIGroup.pas:1040
    public bool RetrieveGroupArmy(int x, int y, int mapLevel, out Army? army, out int selection)
    {
        ArmyHexSprite? armyHexSprite = GetEngine().StrategicMap.MapContainer.GetField(x, y, mapLevel).GetArmyHexSprite();
        if (armyHexSprite is not null)
        {
            army = armyHexSprite.Army;
            selection = armyHexSprite.Army.GetGroupSelection(Group.GroupId);
            return true;
        }
        else
        {
            selection = 0;
            army = null;
            return false;
        }
    }

    // AIGroup.pas:1059
    public void CombineIdleGroups()
    {
        Player? player = GetEngine().StrategicMap.Players.GetPlayers(Group.Player);
        for (int i = player.AIGroups.Count - 1; i >= 0; i--)
        {
            AIGroup group = player.AIGroups.GetGroups(i);
            if (group != Group && group.EngineClass.ClassId == Group.EngineClass.ClassId && group.Status.Contains(AIGroupStatuses.Done))
            {
                switch (group.TargetType)
                {
                    case AIGroupTargetStatus.Idle:
                        MapCoordinate location = group.GetLocation();
                        if (location.MapLevel == Location.MapLevel && HexGeometry.DeltaHexToRadius(location.X, location.Y, Location.X, Location.Y) <= 1)
                        {
                            _ = Group.AddUnits(group.Units);
                        }

                        break;
                    case AIGroupTargetStatus.None:
                    case AIGroupTargetStatus.Setup:
                    case AIGroupTargetStatus.Execute:
                    default:
                        break;
                }
            }
        }
    }

    // AIGroup.pas:1134
    public void ResetCP()
    {
        CombatPredictor.DeleteOpponents();
        for (int i = CombatPredictor.Sides[0].Count - 1; i >= 0; i--)
        {
            CombatPredictorUnit predictorUnit = CombatPredictor.Sides[0].GetUnits(i);
            if (predictorUnit.Troop is null || predictorUnit.Troop.IsDisposed || Group.Units.IndexOf(predictorUnit.Troop) == -1)
            {
                // A unit has its troop until it leaves the lists of the predictor.
                CombatPredictorUnit departedUnit = CombatPredictor.Sides[0].GetUnits(i);
                CombatPredictor.DeleteUnit(departedUnit.Troop!);
            }
        }

        for (int i = Group.Units.Count - 1; i >= 0; i--)
        {
            Troop? troop = Group.Units.GetUnit(i);
            if (CombatPredictor.Sides[0].IndexOfUnit(troop) == -1)
            {
                Troop? missingTroop = Group.Units.GetUnit(i);
                CombatPredictor.AddUnit(missingTroop);
            }
        }
    }

    // AIGroup.pas:1147
    public void SetupCP(AIGroupControlTarget target)
    {
        ResetCP();
        if (GetEngine().StrategicMap.MapContainer.GetFieldMapCoordinate(target.Location).GetMoveAction(Group.Player) != MoveAction.Negotiate)
        {
            CombatPredictor.InitializeAdjacentOpponents((byte)PlayerIdExtensions.ToOriginal(Group.Player), relation: Group.IndependentRelation.TruncateToByte(), target.Location.X, target.Location.Y, mapLevel: target.Location.MapLevel);
        }
    }

    // AIGroup.pas:1228
    public void ActivatePlugin(AIGroupTask aiGroupTask)
    {
        DeactivatePlugin();
        _ = aiGroupTask.AddRef();
        _aiGroupTask = aiGroupTask;
        _ = _aiGroupTask.Activate(this);
    }

    // AIGroup.pas:1236
    public void DeactivatePlugin()
    {
        _ = (_aiGroupTask?.Release());
        _aiGroupTask = null;
    }

    // AIGroup.pas:1256
    public void MainProcessStates(bool looped)
    {
        UpdateGroupChanges();
        if (looped)
        {
            ProcessStatesLooped();
        }
        else
        {
            ProcessStates();
        }
    }

    // AIGroup.pas:1285
    public bool Process(bool looped)
    {
        _processCycles += 1;
        if (Validate())
        {
            try
            {
                bool busy = false;
                while (!busy && !Group.Status.Contains(AIGroupStatuses.Done) && GetEngine().StrategicMap.AIExecutor.ProcessTimeLeft >= 0 && MoveExecutor.Status != AIMoveExecutorStatus.Busy)
                {
                    if (_aiGroupTask is not null)
                    {
                        busy = _aiGroupTask.MainProcess();
                        if (!busy)
                        {
                            DeactivatePlugin();
                            if (GetEngine().StrategicMap.AIExecutor.ProcessTimeLeft >= 0 && !Group.Status.Contains(AIGroupStatuses.Done))
                            {
                                MainProcessStates(looped);
                            }
                        }
                    }
                    else
                    {
                        MainProcessStates(looped);
                    }
                }
            }
            catch (Exception error)
            {
                HostLog.DebugFallback(RtlHost.Logger, error: error, location: "AIGroupControl.Process");
                Done();
            }

            return !Group.Status.Contains(AIGroupStatuses.Done);
        }
        else
        {
            Done();
            return false;
        }
    }

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    private readonly record struct TransporterCandidate(Troop Troop, int Distance)
    {
        public bool Equals(TransporterCandidate other)
            => throw new NotSupportedException("TransporterCandidate does not support value equality or identity hashing (issue 417).");

        public override int GetHashCode()
            => throw new NotSupportedException("TransporterCandidate does not support identity hashing on the game thread (issue 417).");
    }

    // AIGroup.pas:1323
    public Troop? FindAvailableTransporter()
    {
        List<TransporterCandidate> list = [];
        Player? player = GetEngine().StrategicMap.Players.GetPlayers(Group.Player);
        for (int i = 0, last = player.Armies.Count - 1; i <= last; i++)
        {
            Troop? troop = player.Armies.GetArmy(i).Transporter(255);
            if (troop is not null && (troop.Group is null || troop.Group.EngineClass.ClassId == TransportAIGroup.ClassId))
            {
                MapCoordinate troopLocation = troop.GetLocation();
                int locationX = troopLocation.X;
                int locationY = troopLocation.Y;
                int locationMapLevel = troopLocation.MapLevel;
                MapCoordinate location = new((sbyte)locationX, (sbyte)locationY, (sbyte)locationMapLevel);
                int distance = HexGeometry.DeltaHexToRadius(location.X, location.Y, Location.X, Location.Y);
                if (Location.MapLevel == location.MapLevel && distance < 30)
                {
                    list.Add(new TransporterCandidate(troop, Distance: distance));
                }
            }
        }

        Troop? result;
        if (list.Count != 0)
        {
            list.SortDelphiAscending(key: candidate => candidate.Distance);
            result = list[0].Troop;
        }
        else
        {
            result = null;
        }
        return result;
    }

    [Flags]
    public enum Statuses : byte
    {
        None = 0,
        Activated = 1 << 0,
        Loop = 1 << 1,
    }
}
