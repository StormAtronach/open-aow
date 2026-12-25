// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiAssert;

namespace Aow.Game.AI.Groups;

// The original's TAIGroup derives from TUnitUserList. The port's group holds its troops as
// references in its node children (it routes messages to them and notifies their changes) and
// reads them through Units. It does not own the troops. Their owner stays the army or the unit
// list that holds them. The members below that carry a Unit.PAS line are TUnitList's part.
public partial class AIGroup : ObservableNode, IChildList<Troop>, IUnitHolder, IAIGroupClass, ITurnCycle, IEngineAttachment, IRefCounted
{
    // AIGroup.pas:101
    public new const int ClassId = 136_272;

    /// <summary>The troops of this group, in their stored order.</summary>
    public UnitCollection Units => new(this);

    // A group takes troops only.
    protected sealed override bool AcceptsChild(EngineObject child) => child is Troop;

    Troop IOwner<Troop>.this[int index] => Units[index];

    int IChildSink<Troop>.AddChild(Troop child) => AddChild(child);

    // Unit.PAS:2188
    public virtual bool CanAddUnit(Troop troop) => troop.CanAddToList(Units);

    // AIGroup.pas:57
    public AIGroup(CustomNode? owner) : base(owner)
    {
        _refCount = 1;
        Status = AIGroupStatuses.None;
        try
        {
            Productions = new AIGroupProductionList(null) { Holder = CreationHolder() };
        }
        catch
        {
            RefCountedInitialization.ReleaseOnFailure(this);
            throw;
        }

        GroupId = -1;
        Player = null;
        IndependentRelation = -1;
        TransporterId = -1;
        LeaderId = -1;
        ProcessPriority = 10;
        RecruitmentPriority = 10;
    }

    public AIGroupStatuses Status { get; set; }

    // The stored status and unit order of a load. ApplyStoredLoad writes them after activation.
    private bool _hasPendingStatus;
    private AIGroupStatuses _pendingStatus;
    private int[]? _pendingUnitOrder;

    private int _refCount;

    public Troop? Leader { get; private set; }
    public Troop? Transporter { get; private set; }
    public AIGroupProductionList Productions { get; }

    public int GroupId { get; set; }
    public PlayerId? Player { get; set; } = PlayerId.Independent;
    public int LeaderId { get; set; }
    public int TransporterId { get; set; }
    public int IndependentRelation { get; set; }

    // A fresh group is the Delphi zero value, location (0, 0, 0). The initializer runs before the
    // base constructor, so a construction observer sees that location. Null is only the cleared target.
    public MapCoordinate? TargetLocation { get; set; } = new MapCoordinate(0, 0, 0);

    public AIGroupTargetStatus TargetType { get; set; }
    public int GoldBudget { get; set; }
    public int ManaBudget { get; set; }
    public int TargetMovePoints { get; set; }
    public byte TargetMode { get; set; }
    public int ProcessPriority { get; set; }
    public int RecruitmentPriority { get; set; }

    // AIGroup.pas:72
    public override void Dispose()
    {
        // A group that reaches no engine skips this check, which only raises and swallows an exception.
        StrategicMap? strategicMap = FindEngine()?.StrategicMapOrNull;
        if (strategicMap is not null && strategicMap.UnitControlOrNull is null && Units.Count != 0)
        {
            // { Original diagnostic raises and immediately swallows its exception. }
            try
            {
                throw new InvalidOperationException("oohps");
            }
            catch
            {
            }
        }

        if (Status.Contains(AIGroupStatuses.Activated))
        {
            Deactivate();
        }

        Clear();
        // A group whose constructor threw is released half built, so this test is live.
        Productions?.Dispose();
        base.Dispose();
    }

    // AIGroup.pas:104
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        GroupId = persister.Int32("GroupId", value: GroupId);
        TransporterId = persister.Int32("TransporterId", value: TransporterId, fallback: -1);
        LeaderId = persister.Int32("LeaderId", value: LeaderId, fallback: -1);
        // Property id 23. A location stores through StoredCoordinateImage with fourth byte 0, and the
        // cleared target stores as -1. A loaded value with any other fourth byte is refused.
        int target = TargetLocation is MapCoordinate location
            ? StoredCoordinateImage.From(location).ToInt32()
            : -1;
        target = persister.Int32("TargetLocation", value: target);
        if (persister.Loading)
        {
            TargetLocation = ReadTargetLocation(persister, stored: target);
        }
        TargetType = persister.Enum("TargetType", value: TargetType);
        Player = persister.OptionalPlayer(name: "Player", value: Player, width: IdWidth.UnsignedByte, fallback: 0);
        IndependentRelation = persister.RawSByte("IndependentRelation", value: IndependentRelation.TruncateToSByte());
        ProcessPriority = persister.Byte("ProcessPriority", value: ProcessPriority.TruncateToByte());
        RecruitmentPriority = persister.Byte("RecruitmentPriority", value: RecruitmentPriority.TruncateToByte());
        GoldBudget = persister.Int32("GoldBudget", value: GoldBudget);
        ManaBudget = persister.Int32("ManaBudget", value: ManaBudget);
        TargetMovePoints = persister.Int32("TargetMovePoints", value: TargetMovePoints);
        TargetMode = persister.Narrow<byte>("TargetMode", persister.RawByte("TargetMode", value: TargetMode));
        _hasPendingStatus = persister.PortSet("Status", live: Status, loaded: out _pendingStatus);
        int[] unitIds = new int[Units.Count];
        for (int index = 0; index < unitIds.Length; index++)
        {
            unitIds[index] = Units[index].UnitId;
        }

        _pendingUnitOrder = persister.PortIdList("UnitOrder", liveIds: unitIds);
    }

    /// <summary>
    /// Writes the stored status and unit order after activation. The move runs first, then the
    /// stored status replaces it, so a move does not leave <see cref="AIGroupStatuses.Changed"/>
    /// in place of the stored status.
    /// </summary>
    internal void ApplyStoredLoad()
    {
        int[]? order = _pendingUnitOrder;
        _pendingUnitOrder = null;
        if (order is not null)
        {
            StoredOrder.MoveToFront(
                count: Units.Count,
                idAt: index => Units[index].UnitId,
                move: MoveChild,
                storedIds: order);
        }

        if (_hasPendingStatus)
        {
            Status = _pendingStatus;
            _hasPendingStatus = false;
        }
    }

    /// <summary>Stages a stored load for a reorder test. A null order leaves the live order.</summary>
    internal void StageStoredLoad(int[] unitOrder, bool hasStatus, AIGroupStatuses status)
    {
        _pendingUnitOrder = unitOrder;
        _hasPendingStatus = hasStatus;
        _pendingStatus = status;
    }

    private static MapCoordinate? ReadTargetLocation(IPersister persister, int stored) => stored == -1
        ? null
        : StoredCoordinateImage.FromInt32(stored).ReadCheckedLocation("TargetLocation", ownDocument: persister.OwnDocument());

    // Unit.PAS:2294. The load releases the reference each loaded child took when it was created.
    public override void MainPersist(IPersister persister)
    {
        base.MainPersist(persister);
        if (persister.Loading)
        {
            for (int index = 0, last = Units.Count - 1; index <= last; index++)
            {
                _ = Units[index].Release();
            }
        }
    }

    // Unit.PAS:2184
    public override void DestroyAllChildren() => Clear();

    // Unit.PAS:2162
    public override int RemoveChild(EngineObject? child)
    {
        int result = base.RemoveChild(child);
        if (result != -1)
        {
            // The group held it, so it is a troop.
            _ = child!.Release();
        }

        return result;
    }

    // Unit.PAS:2167
    public override int AddChild(EngineObject? child)
    {
        // The check refuses a child that is not a troop before the troop is read.
        CheckChild(child);
        // As in the original a null fails here.
        if (CanAddUnit((Troop)child!))
        {
            _ = child!.AddRef();
            return base.AddChild(child);
        }

        return -1;
    }

    // AIGroup.pas:88
    public override int AddRef()
    {
        _refCount += 1;
        return _refCount;
    }

    // AIGroup.pas:94
    public override int Release()
    {
        _refCount -= 1;
        int result = _refCount;
        if (_refCount == 0)
        {
            Dispose();
        }

        return result;
    }

    // AIGroup.pas:127
    public override void Clear()
    {
        while (Units.Count != 0)
        {
            _ = DeleteUnit(Units[^1]);
        }

        Troop? transporter = Transporter;
        if (transporter is not null)
        {
            _ = DeleteUnit(transporter);
        }

        Leader = null;
        LeaderId = -1;
    }

    // AIGroup.pas:515
    public virtual void StartTurnAfterChildren(PlayerId? player) => NewTurn(player ?? PlayerId.FromInt32(PlayerId.NoneValue));

    // AIGroup.pas:515
    public virtual void AttachToEngineAfterChildren(GameEngine engine)
    {
        Activate();
        if (!KeepsEmptyGroupOnLoad(engine))
        {
            ValidateEmpty();
        }
    }

    // Play still validates. A load keeps an empty group, and the emulation switch still validates.
    private bool KeepsEmptyGroupOnLoad(GameEngine engine)
        => !GateSwitches.EmulateOriginalBugs
            && (engine.Status & HexSpriteEngineStatuses.LoadingHsm) != HexSpriteEngineStatuses.None;

    // AIGroup.pas:365
    public virtual bool AddUnit(Troop troop)
    {
        bool result;
        if (Units.IndexOf(troop) == -1)
        {
            AIGroup? group = troop.Group;
            _ = (group?.DeleteUnit(troop));

            if (troop.UnitId != TransporterId || !troop.GetTransporter())
            {
                _ = AddChild(troop);
                if (LeaderId == -1)
                {
                    SetLeader(troop);
                }
            }
            else
            {
                _ = troop.AddRef();
                Transporter = troop;
            }

            troop.GroupId = GroupId;
            troop.Group = this;
            Status |= AIGroupStatuses.Changed;
            result = true;
        }
        else
        {
            result = false;
        }

        ValidateEmpty();
        return result;
    }

    // AIGroup.pas:401
    public virtual bool DeleteUnit(Troop troop)
    {
        _ = troop.AddRef();
        bool result;
        if (RemoveChild(troop) != -1)
        {
            troop.GroupId = 0;
            troop.Group = null;
            Troop? leader = Leader;
            if (leader == troop)
            {
                MapCoordinate leaderLocation = leader.GetLocation();
                int leaderX = leaderLocation.X;
                int leaderY = leaderLocation.Y;
                int leaderMapLevel = leaderLocation.MapLevel;
                Leader = null;
                LeaderId = -1;
                int index = Units.Count;
                while (index != 0 && Leader is null)
                {
                    index -= 1;
                    MapCoordinate unitLocation = Units[index].GetLocation();
                    int unitX = unitLocation.X;
                    int unitY = unitLocation.Y;
                    int unitMapLevel = unitLocation.MapLevel;
                    if (leaderX == unitX && leaderY == unitY && leaderMapLevel == unitMapLevel)
                    {
                        SetLeader(Units[index]);
                    }
                }

                if (Leader is null && Units.Count != 0)
                {
                    SetLeader(Units[0]);
                }
            }

            Status |= AIGroupStatuses.Changed;
            result = true;
        }
        else
        {
            if (troop == Transporter)
            {
                troop.GroupId = 0;
                troop.Group = null;
                TransporterId = -1;
                _ = Transporter.Release();
                Transporter = null;
                Status |= AIGroupStatuses.Changed;
                result = true;
            }
            else
            {
                result = false;
            }
        }

        ValidateEmpty();
        _ = troop.Release();
        return result;
    }

    // AIGroup.pas:391
    public virtual bool AddUnits(UnitCollection units)
    {
        // The pin ends in a finally, so a throw from AddUnit does not keep it. The original ends
        // the pin only after the loop returns.
        _ = AddRef();
        try
        {
            for (int i = units.Count - 1; i >= 0; i--)
            {
                _ = AddUnit(units.GetUnit(i));
            }
        }
        finally
        {
            _ = Release();
        }

        return true;
    }

    // AIGroup.pas:212
    public virtual int GetGoldBudget() => GoldBudget;

    // AIGroup.pas:216
    public virtual int GetManaBudget() => ManaBudget;

    // AIGroup.pas:148
    void IUnitHolder.NotifyChildChanged(Troop child) => NotifyChildChanged(child);

    public virtual MapCoordinate GetLocation()
    {
        MapCoordinate location;
        // { Reach the leader through its field. }
        if (Leader is not null)
        {
            MapCoordinate leaderLocation = Leader.GetLocation();
            int locationX = leaderLocation.X;
            int locationY = leaderLocation.Y;
            int locationMapLevel = leaderLocation.MapLevel;
            location = new MapCoordinate((sbyte)locationX, (sbyte)locationY, (sbyte)locationMapLevel);
        }
        else
        {
            location = MapCoordinate.None;
        }

        return location;
    }

    // AIGroup.pas:510
    public virtual void NewTurn(PlayerId player)
    {
        if (player == Player)
        {
            // AIGroup.pas:512. AoWEPACK.dpl 0x55737CA0 holds 0x12 (Done | Split).
            Status &= ~(AIGroupStatuses.Done | AIGroupStatuses.Split);
        }
    }

    // AIGroup.pas:138
    public virtual AIGroupControl CreateGroupControl()
    {
        AIGroupControl result = GroupControlClass().Create<AIGroupControl>(null, holder: CreationHolder());
        _ = AddRef();
        result.Group = this;
        return result;
    }

    // AIGroup.pas:463
    public virtual bool DefendLocation(MapCoordinate location, DefensePriority priority)
    {
        MapCoordinate groupLocation = GetLocation();
        return location.MapLevel == groupLocation.MapLevel && HexGeometry.DeltaHexToRadius(location.X, location.Y, groupLocation.X, groupLocation.Y) <= 1;
    }

    // AIGroup.pas:459
    public virtual bool CooperateWithGroup(AIGroup group, AIGroupControlTarget target) => group.GroupClass.Behavior == GroupClass.Behavior;

    // AIGroup.pas:473
    public virtual bool GetRecruitableUnits(AIGroup recruiter, UnitUserList units, UnitUserList recruitable) => false;

    // AIGroup.pas:144
    public int GetProcessPriority() => Units.Count + (ProcessPriority << 16);

    // AIGroup.pas:171
    public bool GetAdjacent()
    {
        MapCoordinateList locations = [];
        for (int i = Units.Count - 1; i >= 0; i--)
        {
            MapCoordinate unitLocation = Units.GetUnit(i).GetLocation();
            int x = unitLocation.X;
            int y = unitLocation.Y;
            int mapLevel = unitLocation.MapLevel;
            _ = locations.Add(new MapCoordinate((sbyte)x, (sbyte)y, (sbyte)mapLevel));
        }

        bool result = MapCoordinateList.LocationsConnected(locations);
        locations.Dispose();
        return result;
    }

    // AIGroup.pas:186
    public void SetLeader(Troop? troop)
    {
        if (Units.IndexOf(troop) != -1)
        {
            Leader = troop;
            // The group holds the troop, so there is one.
            LeaderId = troop!.UnitId;
        }
    }

    // AIGroup.pas:194. The seed is the answer for an empty group and the cap. GetMovePoints returns a field.
    public int GetMovePointsMin() => Units.Select(static troop => troop.GetMovePoints()).Prepend(50).Min();

    // AIGroup.pas:203
    public int GetMovesMin() => Units.Select(static troop => troop.Moves).Prepend(50).Min();

    // AIGroup.pas:220
    public void ResetTargetExpense()
    {
        GoldBudget = 0;
        ManaBudget = 0;
    }

    // AIGroup.pas:225
    public void ReturnTargetExpense()
    {
        if (GoldBudget > 0 || ManaBudget > 0)
        {
            _ = GetEngine().StrategicMap.Players.GetPlayers(Player).AIBudget.ReturnExpense(GoldBudget, mana: ManaBudget);
            GoldBudget = 0;
            ManaBudget = 0;
        }
    }

    // AIGroup.pas:234
    public bool RequestTargetExpense(int gold, int mana)
    {
        int missingGold = gold - GoldBudget;
        int missingMana = mana - ManaBudget;
        StrategicMap strategicMap = GetEngine().StrategicMap;
        Player? player = strategicMap.Players.GetPlayers(Player);
        return strategicMap.Players.GetPlayers(Player).AIBudget.RequestBudgetExpense(missingGold, mana: missingMana, budget: player.AIBudget.DefaultBudget, usePool: true);
    }

    // AIGroup.pas:243
    public bool MakeTargetExpense(int gold, int mana)
    {
        bool result;
        if (RequestTargetExpense(gold, mana))
        {
            ReturnTargetExpense();
            StrategicMap strategicMap = GetEngine().StrategicMap;
            Player? player = strategicMap.Players.GetPlayers(Player);
            result = strategicMap.Players.GetPlayers(Player).AIBudget.BudgetExpenseMade(gold, mana, budget: player.AIBudget.DefaultBudget, mode: AIBudgetManager.ExpenseMode.PoolThenBudget);
            if (result)
            {
                GoldBudget = gold;
                ManaBudget = mana;
            }
        }
        else
        {
            return false;
        }

        return result;
    }

    // The transporter that a target names by its id. A transporter that was sunk or changed its player since the
    // finder chose it is gone (docs/specs/deviations.md section 152).
    internal Troop? FindTargetTransporter(int transporterId)
        => GetEngine().StrategicMap.UnitControl.FindUnit(transporterId) is { } troop && !troop.UnitStatus.Contains(UnitStatuses.Killed) && troop.Player == Player ? troop : null;

    // AIGroup.pas:258
    public bool SetupTarget(MapCoordinate location, int movePoints, AIGroupTargetStatus targetType, int mode, int transporterId, int gold, int mana)
    {
        Troop? targetTransporter = null;
        if (location != MapCoordinate.None && transporterId != -1)
        {
            targetTransporter = FindTargetTransporter(transporterId);
            if (targetTransporter is null)
            {
                return DropTarget();
            }
        }

        bool result;
        if (location != MapCoordinate.None)
        {
            TargetLocation = location;
            TargetType = targetType;
            TargetMovePoints = movePoints;
            TargetMode = (byte)(mode << 0);
            if (targetType == AIGroupTargetStatus.Execute)
            {
                int movePointsMin = GetMovePointsMin();
                TargetMovePoints -= movePointsMin;
            }

            result = MakeTargetExpense(gold, mana);
        }
        else
        {
            TargetLocation = MapCoordinate.None;
            TargetType = targetType;
            TargetMode = (byte)(mode << 0);
            TargetMovePoints = 0;
            ReturnTargetExpense();
            result = true;
        }

        if (targetTransporter is not null)
        {
            AddTransporter(targetTransporter);
        }
        else
        {
            Troop? transporter = Transporter;
            if (transporter is not null)
            {
                _ = DeleteUnit(transporter);
            }
        }

        return result;
    }

    // AIGroup.pas:290
    public bool SetupTarget(AIGroupControlTarget? target, AIGroupTargetStatus targetType, int mode)
    {
        Troop? targetTransporter = null;
        if (target is not null && target.TransporterId != -1)
        {
            targetTransporter = FindTargetTransporter(target.TransporterId);
            if (targetTransporter is null)
            {
                return DropTarget();
            }
        }

        bool result;
        if (target is not null)
        {
            TargetLocation = target.Location;
            TargetType = targetType;
            TargetMovePoints = target.MovePoints;
            TargetMode = (byte)mode;
            if (targetType == AIGroupTargetStatus.Execute)
            {
                int movePointsMin = GetMovePointsMin();
                TargetMovePoints -= movePointsMin;
            }
            result = MakeTargetExpense(mana: target.TargetMana, gold: target.TargetGold);
        }
        else
        {
            TargetLocation = MapCoordinate.None;
            TargetType = targetType;
            TargetMode = (byte)mode;
            TargetMovePoints = 0;
            ReturnTargetExpense();
            result = true;
        }

        if (targetTransporter is not null)
        {
            AddTransporter(targetTransporter);
        }
        else
        {
            Troop? transporter = Transporter;
            if (transporter is not null)
            {
                _ = DeleteUnit(transporter);
            }
        }

        return result;
    }

    // A target whose transporter is gone cannot be reached, so the group has no target.
    private bool DropTarget()
    {
        _ = SetupTarget(null, targetType: AIGroupTargetStatus.None, mode: 0);
        return false;
    }

    // AIGroup.pas:321
    public void ValidateEmpty()
    {
        bool isEmpty = Units.Count == 0 && TransporterId == -1;
        if (isEmpty && !Status.Contains(AIGroupStatuses.Empty))
        {
            Status |= AIGroupStatuses.Empty;
            _ = Release();
        }
        else
        {
            if (!isEmpty && Status.Contains(AIGroupStatuses.Empty))
            {
                Status &= ~AIGroupStatuses.Empty;
                _ = AddRef();
            }
        }
    }

    // AIGroup.pas:337
    public void AddTransporter(Troop troop)
    {
        Troop? oldTransporter = Transporter;
        if (oldTransporter != troop)
        {
            if (oldTransporter is not null)
            {
                oldTransporter.Group = null;
                oldTransporter.GroupId = 0;
                _ = oldTransporter.Release();
            }

            AIGroup? group = troop.Group;
            if (group is not null)
            {
                _ = group.DeleteUnit(troop);
                troop.GroupId = 0;
            }

            TransporterId = troop.UnitId;
            _ = troop.AddRef();
            Transporter = troop;
            troop.GroupId = GroupId;
            troop.Group = this;
            ValidateEmpty();
        }
    }

    // AIGroup.pas:446
    public void UnitProduced(ProductionControl control, Troop troop)
    {
        if (Leader is not null)
        {
            MapCoordinate groupLocation = GetLocation();
            int groupX = groupLocation.X;
            int groupY = groupLocation.Y;
            int groupMapLevel = groupLocation.MapLevel;
            MapCoordinate troopLocation = troop.GetLocation();
            int troopX = troopLocation.X;
            int troopY = troopLocation.Y;
            int troopMapLevel = troopLocation.MapLevel;
            if (groupMapLevel == troopMapLevel && HexGeometry.DeltaHexToRadius(groupX, groupY, troopX, troopY) <= 2)
            {
                _ = AddUnit(troop);
            }
        }

        // The original keeps the entry of a group without a leader. The unit is no longer in production, and the
        // entry would go on to name it after its death.
        Productions.DeleteUnit(troop);
    }

    // AIGroup.pas:475
    public void Activate()
    {
        Assert(!Status.Contains(AIGroupStatuses.Activated), message: "", file: "AIGroup.pas", line: 479);
        Status |= AIGroupStatuses.Activated;
        sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(Player);
        if (playerNumber != -1)
        {
            _ = GetEngine().StrategicMap.Players.GetPlayers(playerNumber).AIGroups.AddChild(this);
        }

        Leader = Units.FindId(LeaderId);
        Assert(Transporter is not null || TransporterId == -1, message: "", file: "AIGroup.pas", line: 485);
    }

    // AIGroup.pas:488
    public void Deactivate()
    {
        if (!Status.Contains(AIGroupStatuses.Activated))
        {
            // { Preserve the original assertion diagnostic. }
            Assert(false, message: "Assertion failure", file: "D:\\AoWDev\\AoWE\\inc\\AIGroup.pas", line: 24094);
        }

        Status &= ~AIGroupStatuses.Activated;
        sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(Player);
        if (playerNumber != -1)
        {
            _ = GetEngine().StrategicMap.Players.GetPlayers(playerNumber).AIGroups.RemoveChild(this);
        }
    }

    // AIGroup.pas:498
    public void SetPlayer(PlayerId? player)
    {
        if (player != Player)
        {
            if (Status.Contains(AIGroupStatuses.Activated) && Player is not null)
            {
                _ = GetEngine().StrategicMap.Players.GetPlayers(Player).AIGroups.RemoveChild(this);
            }

            Player = player;
            if (Status.Contains(AIGroupStatuses.Activated) && Player is not null)
            {
                _ = GetEngine().StrategicMap.Players.GetPlayers(Player).AIGroups.AddChild(this);
            }
        }
    }

    // AIGroup.pas:123
    public virtual EngineClass GroupControlClass() => EngineClass.Of<AIGroupControl>();

    public virtual bool HuntingPlayer(PlayerId? player) => false;

    // AIGroup.pas:121
    public static GroupBehavior Behavior => GroupBehavior.None;

    Troop IReadOnlyList<Troop>.this[int index] => Units[index];
}
