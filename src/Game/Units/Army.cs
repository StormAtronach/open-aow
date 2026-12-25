// Translated from AoWE.pas.
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.AI;
using Aow.Game.AI.Groups;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiAssert;
using static Aow.Rtl.DelphiRandom;

namespace Aow.Game.Units;

// Status. Mode. Player. location. IndependentRelation. UnfogRange. Upkeep. OnUpdate.
// OldAIBehavior. destination. UserMode. VisibilityRanges. ConcealedUnits
// The original's TArmy derives from TUnitList. The port's army owns its troops as its node
// children (it routes messages to them, notifies their changes, frees them and stores them) and
// reads them through Units. The members below that carry a Unit.PAS line are TUnitList's part.
public class Army(CustomNode? owner) : ObservableNode(owner), IChildList<Troop>, IUnitHolder, ITurnCycle, ISeatedPlayerView, IPlayerListObserver
{
    private const MoveTypes AllMoveTypes = World.Movement.MoveTypes.Walking | World.Movement.MoveTypes.Flying | World.Movement.MoveTypes.Swimming | World.Movement.MoveTypes.Forestry | World.Movement.MoveTypes.CaveCrawling | World.Movement.MoveTypes.Mountaineering | World.Movement.MoveTypes.LavaCrossing | World.Movement.MoveTypes.Tunneling;

    private const MoveTypes ForestryThroughLavaCrossing = World.Movement.MoveTypes.Forestry | World.Movement.MoveTypes.CaveCrawling | World.Movement.MoveTypes.Mountaineering | World.Movement.MoveTypes.LavaCrossing;

    public new const int ClassId = 131_606;

    /// <summary>The troops of this army, in their stored order.</summary>
    public UnitCollection Units => new(this);

    // An army takes troops only.
    protected sealed override bool AcceptsChild(EngineObject child) => child is Troop;

    Troop IOwner<Troop>.this[int index] => Units[index];

    int IChildSink<Troop>.AddChild(Troop child) => AddChild(child);

    public ArmyStatuses Status { get; set; }

    public override string ToString() => Describe(() => string.Create(CultureInfo.InvariantCulture, handler: $"Army P{PlayerIdExtensions.ToOriginal(Player)} status={Status}"));

    public ArmyModes Mode { get; set; }
    public PlayerId? Player { get; set; } = PlayerId.Independent;
    public MapCoordinate Location { get; set; } = new MapCoordinate(-1, -1, -1);

    public int IndependentRelation { get; private set; } = -1;

    private int _unfogRange;
    private int _upkeep;

    private NotifyEvent<object>? _update;

    internal void SetUpdateHandler(NotifyEvent<object>? handler) => _update = handler;

    public GroupBehavior OldAIBehavior { get; set; }
    public MapCoordinate Destination { get; set; } = new MapCoordinate(-1, -1, -1);
    public ArmyUserModes UserMode { get; set; }

    private int _visibilityRanges;

    public int ConcealedUnits { get; private set; }

    // Army.PAS:336
    public override void Dispose()
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (!strategicMap.Status.Contains(HexSpriteMapStatuses.Destroying))
        {
            strategicMap.NotifyArmyDestroyed(this);
        }

        _update = null;
        base.Dispose();
    }

    private bool _hasPendingIndependentRelation;
    private int _pendingIndependentRelation;

    // Army.PAS:1898
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        Player = persister.OptionalPlayer(name: "Player", value: Player, width: IdWidth.UnsignedByte, fallback: 0);
        Location = persister.Coordinate(name: "Location", value: Location, width: CoordinateWidth.Byte);
        // An army that reaches no engine has no map, and writes the two fields as the original did
        // when no map was set.
        GameEngine? engine = FindEngine();
        if (persister.Loading || engine?.StrategicMapOrNull is null || engine.StrategicMap.ConnectionType != PlayerConnectionType.Network)
        {
            Destination = persister.Coordinate(name: "Destination", value: Destination, width: CoordinateWidth.Byte);
            UserMode = persister.Set("UserMode", value: UserMode);
        }

        OldAIBehavior = persister.Enum("OldAIBehavior", value: OldAIBehavior);
        Mode = persister.Set("Mode", value: Mode);
        // The translate stream's mode holds read, so the original clears the flag there too.
        if ((persister.Loading || persister.Translating()) && Mode.Contains(ArmyModes.Moving))
        {
            Mode &= ~ArmyModes.Moving;
        }

        _hasPendingIndependentRelation = persister.PortInt32(
            "IndependentRelation",
            live: IndependentRelation,
            loaded: out _pendingIndependentRelation,
            storeWhen: IndependentRelation != -1);
    }

    internal void ApplyStoredLoad()
    {
        if (_hasPendingIndependentRelation)
        {
            IndependentRelation = _pendingIndependentRelation;
            _hasPendingIndependentRelation = false;
        }
    }

    protected override void AfterCopy() => ApplyStoredLoad();

    public override void Assign(EngineObject source, GameEngine? engine)
    {
        base.Assign(source, engine);
        ApplyStoredLoad();
    }

    // Army.PAS:2259. The army handles a turn start around its troops: it locks its change events
    // before them and unlocks after.
    public virtual NodeWalk StartTurnBeforeChildren(PlayerId? player)
    {
        LockChanged();
        return NodeWalk.Continue;
    }

    // Army.PAS:2261
    public virtual NodeWalk CompleteTurnStartBeforeChildren(PlayerId? player)
    {
        NewTurnDone(player ?? PlayerId.FromInt32(PlayerId.NoneValue));
        return NodeWalk.Continue;
    }

    // Army.PAS:2264
    public virtual void StartTurnAfterChildren(PlayerId? player)
    {
        UnlockChanged();
        NewTurn(player ?? PlayerId.FromInt32(PlayerId.NoneValue));
    }

    // A unit that fails at the start of a turn ends the walk before the army unlocks its change events. An army
    // that keeps the lock never updates again (deviations.md section 261).
    protected internal override void GuardWalk(EngineNotice notice, Action walkNode)
    {
        if (notice != ITurnCycle.StartTurnNotice)
        {
            base.GuardWalk(notice, walkNode);
            return;
        }

        int lockCount = UpdateCount;
        try
        {
            base.GuardWalk(notice, walkNode);
        }
        catch
        {
            while (!IsDisposed && UpdateCount > lockCount)
            {
                UnlockChanged();
            }

            throw;
        }
    }

    // Army.PAS:2265
    public virtual void PlayersChangedAfterChildren() => SetPlayer(Player);

    // Army.PAS:2266
    public virtual void UpdateForSeatedPlayerAfterChildren()
    {
        if (GetEngine().StrategicMap.SeatedPlayer is not null)
        {
            UpdateUnfog();
            UpdateConcealment();
        }
    }

    /// <summary>Drops the remembered unfog radius. The fog plane stays as it is.</summary>
    public virtual void ForgetRememberedUnfog() => _unfogRange = 0;

    // Army.PAS:2271
    public virtual void UpdateVisibilityAfterChildren()
    {
        UpdateVisibilityRanges();
        UpdateExploration();
        if (GetEngine().StrategicMap.SeatedPlayer is not null)
        {
            UpdateUnfog();
            UpdateConcealment();
        }
    }

    // Army.PAS:2279
    public virtual void StartDayAfterChildren() => NewDay();

    // Army.PAS:2280
    public virtual void CompleteTurnStartAfterChildren(PlayerId? player)
    {
        if (PlayerIdExtensions.ToOriginal(player) == PlayerIdExtensions.ToOriginal(Player))
        {
            _ = ValidateCrusaders();
        }
    }

    // Unit.PAS:2294
    public override void MainPersist(IPersister persister)
    {
        base.MainPersist(persister);
        if (persister.Loading)
        {
            for (int i = 0, last = Units.Count - 1; i <= last; i++)
            {
                _ = Units[i].Release();
            }
        }
    }

    // Unit.PAS:2177
    public override void Clear()
    {
        // An empty map army disposes its sprite from the update, and that disposes this army
        // before Clear returns. The reentrant dispose already cleared the slots.
        for (int i = Units.Count - 1; !IsDisposed && i >= 0; i--)
        {
            Troop troop = Units[i];
            // A battle hold only detaches. Its battle unit retires it. Every other leaver ends here.
            troop.ReleaseFromClearingHolder();
        }

        if (!IsDisposed)
        {
            ClearChildren();
        }

        IndependentRelation = -1;
        _hasPendingIndependentRelation = false;
        _pendingIndependentRelation = -1;
    }

    // Unit.PAS:2184
    public override void DestroyAllChildren() => Clear();

    // Army.PAS:1844
    public override int RemoveChild(EngineObject? child)
    {
        int result;
        using (BeginUpdate())
        {
            // The army is asked to remove a troop it holds, never an empty slot.
            EngineObject unit = child!;
            _ = unit.AddRef();

            result = RemoveUnitChild(child);
            EngineObject unit2 = child!;
            _ = unit2.Release();

        }
        return result;
    }

    // Unit.PAS:2162, the unit list's part of RemoveChild.
    private int RemoveUnitChild(EngineObject? child)
    {
        int result = base.RemoveChild(child);
        if (result != -1)
        {
            // Found in the list, so it is a troop.
            _ = child!.Release();
        }

        return result;
    }

    // Army.PAS:1853
    public override int AddChild(EngineObject? child)
    {
        // The check refuses a child that is not a troop before the troop is read.
        CheckChild(child);
        // An army takes a troop, never an empty slot.
        Troop troop = (Troop)child!;
        Debug.Assert(!troop.IsScopeTemporary && !troop.IsProductionPrototype && !troop.IsPredictorOwned, message: "Only a counted troop joins an army.");
        int result;
        if (!Status.Contains(ArmyStatuses.Activated) || troop.CanActivate())
        {
            result = AddUnitChild(troop);
            if (result != -1)
            {
                if (Status.Contains(ArmyStatuses.Activated) && !troop.UnitStatus.Contains(UnitStatuses.Activated))
                {
                    troop.Activate();
                }

                troop.SetPlayer(Player);
            }
        }
        else
        {
            return -1;
        }

        return result;
    }

    // Unit.PAS:2167, the unit list's part of AddChild.
    private int AddUnitChild(Troop troop)
    {
        if (CanAddUnit(troop))
        {
            _ = troop.AddRef();
            return base.AddChild(troop);
        }

        return -1;
    }

    // Army.PAS:716
    protected override void OnChange() => Update();

    // Army.PAS:1241
    public PlayerId? GetPlayer() => Player;

    // Army.PAS:1874
    public virtual MapCoordinate GetLocation() => Status.Contains(ArmyStatuses.Activated) ? Location : MapCoordinate.None;

    void IUnitHolder.NotifyChildChanged(Troop child) => NotifyChildChanged(child);

    // Army.PAS:1719
    public virtual bool CanAddUnit(Troop troop)
    {
        bool result;
        if (Status.Contains(ArmyStatuses.Activated))
        {
            result = Units.Count < MaxSize() && troop.CanAddToList(Units);
            bool hasTransporter = IndexOfTransporter(255) != -1;
            if (result && !hasTransporter && Location.X != -1 && Location.X != 0 && !Mode.Contains(ArmyModes.DisableTerrainValidation))
            {
                // { Original skips terrain validation on the zero X column. }
                MapField field = GetEngine().StrategicMap.MapContainer.GetField(checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel));
                result = troop.ValidTerrain(terrainType: field.TerrainNumber, overlayType: field.OverlayType.ToOriginal());
            }

            if (result && troop.GetTransporter())
            {
                return !hasTransporter && troop.GetTransportCapacity() >= Units.Count;
            }
        }
        else
        {
            return true;
        }

        return result;
    }

    // Army.PAS:1836
    public virtual bool CanDeleteUnit(Troop troop) => IndexOfTransporter(255) == -1 || !troop.GetTransporter() || UnitsInTransporter() == 0;

    // Army.PAS:1868
    public bool AddUnit(Troop troop)
    {
        troop.SetOwner(this);
        return this == troop.Owner;
    }

    /// <summary>
    /// Takes a unit that a failure left without an army. The army lists the unit before it asks the unit for anything,
    /// so a unit or an army that fails again keeps its place (deviations.md section 260).
    /// </summary>
    internal void TakeBack(Troop troop)
    {
        TeardownSequence takeBack = new();
        if (troop.Owner is { } holder && holder != this)
        {
            takeBack.Step("leave the old army", step: () => troop.SetOwner(null));
        }

        if (IsDisposed || troop.IsDisposed || troop.IsRetired || (troop.Owner is { } owner && owner != this))
        {
            takeBack.Finish();
            return;
        }

        if (FindChildIndex(troop) == -1)
        {
            _ = AppendChild(troop);
        }

        troop.SetOwnerWithoutNotify(this);
        if (Status.Contains(ArmyStatuses.Activated) && !troop.UnitStatus.Contains(UnitStatuses.Activated))
        {
            takeBack.Step("activate the unit", step: troop.Activate);
        }

        takeBack.Step("give the unit its player", step: () => troop.SetPlayer(Player));
        takeBack.Step("update the army", step: () =>
        {
            if (UpdateCount == 0)
            {
                RaiseChange(ObservableChange.Added(IndexOfChild(troop), item: troop));
            }
        });
        takeBack.Finish();
    }

    /// <summary>Ends a unit that this army refused after its old army gave it up. Nobody holds it any more, so the log names it.</summary>
    internal void RetireRefused(Troop troop, [CallerMemberName] string location = "")
    {
        HostLog.UnitRefused(
            RtlHost.LoggerFor("OpenAoW.Engine"),
            location: location,
            unitCount: Units.Count,
            units: string.Join(", ", values: Units.Select(static unit => string.Create(CultureInfo.InvariantCulture, handler: $"#{unit.UnitId}"))),
            player: PlayerIdExtensions.ToOriginal(Player),
            x: Location.X,
            y: Location.Y,
            mapLevel: Location.MapLevel,
            unitName: troop.GetName(),
            unit: troop.ToString());
        troop.RetireForLeavePlay();
    }

    // Army.PAS:1770
    public bool AddUnits(UnitCollection units)
    {
        bool result = CanAddUnits(units) == AddUnitsResult.Ok;
        if (result)
        {
            using (BeginUpdate())
            {
                for (int i = units.Count - 1; i >= 0; i--)
                {
                    // The transporter pre-check tests capacity only. A false add has already
                    // cleared the old owner, so the troop ends here.
                    Troop troop = units.GetUnit(i);
                    if (!AddUnit(troop))
                    {
                        RetireRefused(troop);
                    }
                }
            }
        }

        return result;
    }

    // Unit.PAS:2208
    public bool DeleteUnit(Troop troop)
    {
        if (CanDeleteUnit(troop))
        {
            troop.SetOwner(null);
        }
        else
        {
            return false;
        }

        return true;
    }

    // Army.PAS:1269
    public virtual bool GetConcealedForPlayer(PlayerId? player)
    {
        PlayerId? normalizedPlayer = player.NormalizeOptional();
        if (normalizedPlayer is not null)
        {
            MapLevel level = GetEngine().StrategicMap.MapContainer.MapLevels[Location.MapLevel];
            HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, Location.X, Location.Y, radius: 0);
            while (walk.Radius < 8)
            {
                if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
                {
                    if (level.GetField(walk.X, walk.Y).TrueSightFor(normalizedPlayer, radius: walk.Radius))
                    {
                        return false;
                    }
                }

                HexNumberWalkData.WalkToNextHexNumber(ref walk);
            }

            return true;
        }
        else
        {
            return false;
        }
    }

    // Army.PAS:343
    public void Kill(int selection)
    {
        using (BeginUpdate())
        {
            for (int unitIndex = Units.Count - 1; unitIndex >= 0; unitIndex--)
            {
                if (((selection >>> unitIndex) & 1) != 0)
                {
                    Units[unitIndex].Killed();
                }
            }
        }
    }

    // Army.PAS:352
    public int GetStrength(int selection, DamageType damageType)
    {
        int result = 0;
        for (int unitIndex = Units.Count - 1; unitIndex >= 0; unitIndex--)
        {
            if (((1 << unitIndex) & selection) != 0)
            {
                result += Units[unitIndex].GetStrength(damageType);
            }
        }

        return result;
    }

    // Army.PAS:361
    public int GetStrengthMax(int selection, DamageTypes damageTypes)
    {
        int result = 0;
        for (int unitIndex = Units.Count - 1; unitIndex >= 0; unitIndex--)
        {
            if (((1 << unitIndex) & selection) != 0)
            {
                result += Units[unitIndex].GetStrengthMax(damageTypes);
            }
        }

        return result;
    }

    // Army.PAS:370
    public void ReturnBattleFieldInfo(ref BattleFieldInfo info)
    {
        DiplomaticRelation relation = AbilityRules.DiplomaticRelation(info.Player, info.IndependentRelation, otherPlayer: Player, otherIndependentRelation: IndependentRelation, engine: GetEngine());
        for (int i = Units.Count - 1; i >= 0; i--)
        {
            Troop troop = Units[i];
            GroupBehavior behavior = troop.Group is not null ? troop.Group.GroupClass.Behavior : GroupBehavior.Passive;

            // A default collection has no holder and counts every troop, as a missing list did.
            bool includeUnit = info.Units.Holder is null || info.Units.IndexOf(troop) == -1;
            if (includeUnit && info.Requests.Contains(BattleFieldInfoRequests.IgnorePassiveIndependents))
            {
                includeUnit = troop.Player != PlayerId.Independent || (troop.Group is not null && troop.Group.GroupClass.Behavior != GroupBehavior.Passive && troop.Group.GroupClass.Behavior != GroupBehavior.Guard);
            }

            if (includeUnit && info.Requests.Contains(BattleFieldInfoRequests.IgnoreIndependents) && troop.Player == PlayerId.Independent)
            {
                includeUnit = false;
            }

            if (includeUnit)
            {
                int strength = troop.GetStrengthMax(info.DamageTypes);
                if (info.FriendlyRelations.Contains(relation.ToFlag()))
                {
                    info.FriendlyStrength += strength;
                }

                if (info.EnemyRelations.Contains(relation.ToFlag()) || behavior == GroupBehavior.GuardArea)
                {
                    info.Strength += strength;
                }
            }
        }
    }

    // Army.PAS:394
    public bool HealUnits(int selection)
    {
        bool result = false;
        for (int i = 0, last = Units.Count - 1; i <= last; i++)
        {
            if ((selection & 1) != 0)
            {
                Troop troop = Units[i];
                if (troop.GetHitPoints() != troop.GetHits())
                {
                    result = true;
                    troop.SetHitPoints((sbyte)troop.GetHits());
                }
            }

            selection >>>= 1;
        }

        return result;
    }

    // Army.PAS:410
    public int CreateGroupId(int selection)
    {
        int unitIndex = 0;
        while ((selection & 1) == 0 && unitIndex != Units.Count)
        {
            unitIndex += 1;
            selection >>>= 1;
        }

        return unitIndex != Units.Count ? Units[unitIndex].UnitId : 0;
    }

    // Army.PAS:423
    public AIGroup? GetGroup(int selection)
    {
        AIGroup? result = null;
        bool hasDifferentGroups = false;
        int unitIndex = 0;
        bool found = false;
        while (unitIndex != Units.Count && !hasDifferentGroups)
        {
            if ((selection & 1) != 0)
            {
                if (!found)
                {
                    result = Units[unitIndex].Group;
                    found = true;
                }
                else
                {
                    hasDifferentGroups = result != Units[unitIndex].Group;
                }
            }

            selection >>>= 1;
            unitIndex += 1;
        }

        return !found || hasDifferentGroups ? null : result;
    }

    // Army.PAS:445
    public void SetGroup(int selection, AIGroup group)
    {
        for (int i = 0, last = Units.Count - 1; i <= last; i++)
        {
            if ((selection & 1) != 0)
            {
                _ = group.AddUnit(Units[i]);
            }

            selection >>>= 1;
        }
    }

    // Army.PAS:455
    public int GetGroupSelection(int groupId)
    {
        int result = 0;
        foreach (Troop troop in Units.Reverse())
        {
            result = (result << 1).TruncateToByte();
            if (groupId == troop.GroupId)
            {
                result |= 1;
            }
        }

        return result;
    }

    // Army.PAS:466
    public GroupBehavior GetBehavior(int selection)
    {
        AIGroup? group = GetGroup(selection);
        return group is not null ? group.GroupClass.Behavior : GroupBehavior.None;
    }

    // Army.PAS:473
    public void SetBehavior(int selection, GroupBehavior behavior)
    {
        AIGroup? group = GetEngine().StrategicMap.AIGroupManager.CreateGroup(Player, relation: IndependentRelation, behavior);
        if (group is not null)
        {
            RefCountedInitialization.HandOffAndRelease(group, handOff: () =>
            {
                for (int i = 0, last = Units.Count - 1; i <= last; i++)
                {
                    if ((selection & 1) != 0)
                    {
                        _ = group.AddUnit(Units[i]);
                    }

                    selection >>>= 1;
                }
            });
        }
    }

    // Army.PAS:488
    public GroupBehavior GetOldAIBehavior()
    {
        GroupBehavior result = GroupBehavior.None;
        int unitIndex = Units.Count;
        while (result == GroupBehavior.None && unitIndex != 0)
        {
            unitIndex -= 1;
            result = (GroupBehavior)Units.GetUnit(unitIndex).LegacyGroupBehavior;
        }

        return result;
    }

    // Army.PAS:500
    public void InitializeGroupBehavior()
    {
        int selection = 255;
        Hero? hero = Hero(selection, types: HeroTypes.Leader | HeroTypes.HeroLeader);
        int index;
        if (hero is not null)
        {
            index = Units.IndexOf(hero);
            if (index != -1)
            {
                SetBehavior((1 << index).TruncateToByte(), behavior: GroupBehavior.Fortify);
                selection &= ~(1 << index);
            }
        }

        index = IndexOfTransporter(selection);
        if (index != -1 && OldAIBehavior == GroupBehavior.None)
        {
            selection &= ~(1 << index);
        }

        if (selection != 0)
        {
            GroupBehavior behavior = OldAIBehavior;
            if (behavior == GroupBehavior.None)
            {
                behavior = Player == PlayerId.Independent && GetEngine().StrategicMap.IndependentAIMode != StrategicMapIndependentAIMode.Off
                    ? Location.X != -1 && GetEngine().StrategicMap.MapContainer.GetField(checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel)).FindNoneTransparentHexSprite(typeof(PlayerStructure)) is null
                        ? IndependentRelation >= 0 ? GroupBehavior.Patrol : GroupBehavior.GuardArea
                        : GroupBehavior.Passive
                    : GetEngine().StrategicMap.Players.GetPlayers(Player).AIControl.GetRandomGroupBehavior();
            }

            SetBehavior(selection, behavior);
        }
    }

    // Army.PAS:533
    public void UpdateGroupBehavior()
    {
        int selection = GetGroupSelection(0);
        if (selection != 0)
        {
            int index = IndexOfTransporter(selection);
            if (index != -1)
            {
                selection &= ~(1 << index);
                if (Units[index].GroupId == 0)
                {
                    SetBehavior((1 << index).TruncateToByte(), behavior: GroupBehavior.Transport);
                }
            }

            GroupBehavior behavior = GroupBehavior.Passive;
            if (Player == PlayerId.Independent && Hero(selection, types: HeroTypes.Hero) is not null)
            {
                behavior = GroupBehavior.Scout;
            }
            else
            {
                if (Player == PlayerId.Independent && GetEngine().StrategicMap.IndependentAIMode != StrategicMapIndependentAIMode.Off && Location.X != -1)
                {
                    if (GetEngine().StrategicMap.MapContainer.GetField(checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel)).FindNoneTransparentHexSprite(typeof(PlayerStructure)) is null)
                    {
                        behavior = IndependentRelation >= 0 ? GroupBehavior.Patrol : GroupBehavior.GuardArea;
                    }
                }
            }

            if (selection != 0)
            {
                index = Units.IndexOfBehavior(behavior);
                if (index == -1)
                {
                    SetBehavior(selection, behavior);
                }
                else
                {
                    // IndexOfBehavior finds units with a group only.
                    SetGroup(selection, Units[index].Group!);
                }
            }
        }
    }

    // Army.PAS:560
    public ArmyId CreateId(int selection)
    {
        ArmyId id = new(null)
        {
            Holder = CreationHolder(),
            Location = new MapCoordinate(checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel)),
            Player = Player
        };
        foreach (Troop troop in Units)
        {
            if ((selection & 1) != 0)
            {
                id.UnitIds.Add(troop.UnitId);
            }

            selection >>>= 1;
        }

        return id;
    }

    // Army.PAS:579
    public ArmyHexSprite? GetArmyHexSprite()
    {
        MapCoordinate location = GetLocation();
        int x = location.X;
        int y = location.Y;
        int mapLevel = location.MapLevel;
        return x != -1 ? GetEngine().StrategicMap.MapContainer.GetField(x, y, mapLevel).GetArmyHexSprite() : null;
    }

    // Army.PAS:591
    public void AssignSettings(Army army)
    {
        Destination = new MapCoordinate(army.Destination.X, army.Destination.Y, army.Destination.MapLevel);
        Player = army.Player;
    }

    // Army.PAS:599
    public void SetFullyConcealed(bool isFullyConcealed)
    {
        if (isFullyConcealed != Status.Contains(ArmyStatuses.FullyConcealed))
        {
            Status = isFullyConcealed
                ? Status | ArmyStatuses.FullyConcealed
                : Status & ~ArmyStatuses.FullyConcealed;

            if (Status.Contains(ArmyStatuses.Activated) && Location.X != -1)
            {
                GetEngine().StrategicMap.ScannerIconsChangedRadius(checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel), radius: 0);
            }
        }
    }

    // Army.PAS:610
    public bool FullyConcealed => Status.Contains(ArmyStatuses.FullyConcealed);

    // Army.PAS:613
    public void UpdateConcealment()
    {
        if (Status.Contains(ArmyStatuses.Activated))
        {
            bool isConcealed = ConcealedUnits != 0 && GetEngine().StrategicMap.SeatedPlayer != Player && !GetEngine().StrategicMap.Status.Contains(HexSpriteMapStatuses.Editting) && GetConcealedForPlayer(GetEngine().StrategicMap.SeatedPlayer);

            Leader? leader = Leader(255);
            bool showCrown = leader is not null;
            if (showCrown && isConcealed)
            {
                int indexOf = Units.IndexOf(leader);
                if (((ConcealedUnits >>> indexOf) & 1) != 0)
                {
                    showCrown = false;
                }
            }

            bool hasChanged = false;
            Status = showCrown
                ? Status | ArmyStatuses.ShowCrown
                : Status & ~ArmyStatuses.ShowCrown;

            if (isConcealed != Status.Contains(ArmyStatuses.Concealed))
            {
                Status = isConcealed
                    ? Status | ArmyStatuses.Concealed
                    : Status & ~ArmyStatuses.Concealed;

                hasChanged = true;
            }

            isConcealed = isConcealed && Units.Count == ConcealedUnitsCount();
            if (isConcealed != FullyConcealed)
            {
                SetFullyConcealed(isConcealed);
                hasChanged = true;
            }

            if (hasChanged)
            {
                TriggerOnUpdateEvent();
            }
        }
    }

    // Army.PAS:639
    public void SetMapCoordinate(MapCoordinate location)
    {
        Location = location;
        if (UpdateCount == 0)
        {
            UpdateConcealedUnits();
        }
    }

    public void SetMapCoordinate(int x, int y, int level)
        => SetMapCoordinate(new MapCoordinate((sbyte)x, (sbyte)y, (sbyte)level));

    // Army.PAS:647
    public int GetRace(int selection)
    {
        int result = -1;
        bool isSameRace = true;
        foreach (Troop troop in Units)
        {
            if ((selection & 1) != 0)
            {
                int unitRaceIndex = troop.GetRace();
                if (unitRaceIndex != -1)
                {
                    if (result != -1)
                    {
                        isSameRace = isSameRace && unitRaceIndex == result;
                    }
                    else
                    {
                        result = unitRaceIndex;
                    }
                }
            }

            selection >>>= 1;
        }

        return !isSameRace ? -1 : result;
    }

    // Army.PAS:666
    public int GetUpkeep() => _upkeep;

    // Army.PAS:669
    public void ResetDestinationPosition() => Destination = new MapCoordinate(-1, -1, -1);

    // Army.PAS:672
    public void SetDestinationPosition(int x, int y, int mapLevel) => Destination = new MapCoordinate((sbyte)x, (sbyte)y, (sbyte)mapLevel);

    // Army.PAS:675
    public int ConcealedUnitsCount()
    {
        int selection = ConcealedUnits;
        int result = 0;
        while (selection != 0)
        {
            if ((selection & 1) != 0)
            {
                result += 1;
            }

            selection >>>= 1;
        }

        return result;
    }

    // Army.PAS:687
    public void UpdateConcealedUnits()
    {
        if (Location.X != -1 && Location.MapLevel != -1 && Status.Contains(ArmyStatuses.Activated))
        {
            ConcealedUnits = 0;
            int unitIndex = Units.Count;
            MapField field = GetEngine().StrategicMap.MapContainer.GetField(checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel));
            while (unitIndex != 0)
            {
                unitIndex -= 1;
                ConcealedUnits = (ConcealedUnits << 1).TruncateToByte();
                if (Units[unitIndex].ConcealedOnMapField(field))
                {
                    ConcealedUnits |= 1;
                }
            }
        }
    }

    // Army.PAS:705
    public void UpdateUpkeep()
    {
        int upkeep = 0;
        for (int i = 0, last = Units.Count - 1; i <= last; i++)
        {
            upkeep = CountDomain.AddByte(upkeep, other: Units[i].GetUpkeep());
        }

        int previous = _upkeep;
        if (previous != upkeep && Status.Contains(ArmyStatuses.Activated))
        {
            int delta = upkeep - previous;
            StrategicMap strategicMap = GetEngine().StrategicMap;
            Player player = strategicMap.Players.GetPlayers(Player);
            strategicMap.Players.GetPlayers(Player).SetArmyUpkeep(player.ArmyUpkeep + delta);
        }

        _upkeep = upkeep;
    }

    // Army.PAS:719
    public void ValidateTerrain(int terrainType, int overlayType, PlayerId? player)
    {
        Troop? transport = Transporter(255);
        int selection;
        if (transport is null || !transport.ValidTerrain(terrainType, overlayType))
        {
            selection = 0;
            for (int i = Units.Count - 1; i >= 0; i--)
            {
                selection = (selection << 1).TruncateToByte();
                if (!Units[i].ValidTerrain(terrainType, overlayType))
                {
                    selection |= 1;
                }
            }
        }
        else
        {
            selection = 0;
        }

        if (selection != 0)
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            if (!strategicMap.Status.Contains(HexSpriteMapStatuses.Editting) && strategicMap.Day != 0)
            {
                using (BeginUpdate())
                {
                    ArmyEventLog log = RefCountedInitialization.Run(
                        () => new ArmyEventLog(null, holder: CreationHolder()),
                        initialize: built =>
                        {
                            built.Player = player;
                        });
                    RefCountedInitialization.HandOffAndRelease(log, handOff: () =>
                    {
                        if (terrainType is (sbyte)TerrainType.Water or (sbyte)TerrainType.UndergroundWater)
                        {
                            log.ArmyText = AbilityRules.TranslateResourceString(GetEngine(), S: s_unitsDrownText);
                            string unitsDrown = AbilityRules.TranslateResourceString(GetEngine(), S: s_unitsDrownText);
                            _ = log.ArmyMessages.Add(unitsDrown);
                            log.ArmyIcon = 3;
                        }
                        else
                        {
                            switch (terrainType)
                            {
                                case (sbyte)TerrainType.Lava:
                                    log.ArmyText = AbilityRules.TranslateResourceString(GetEngine(), S: s_unitsBurnedText);
                                    string unitsBurned = AbilityRules.TranslateResourceString(GetEngine(), S: s_unitsBurnedText);
                                    _ = log.ArmyMessages.Add(unitsBurned);
                                    log.ArmyIcon = 0;
                                    break;
                                default:
                                    log.ArmyText = AbilityRules.TranslateResourceString(GetEngine(), S: s_unitsCrushedText);
                                    string translatedText = AbilityRules.TranslateResourceString(GetEngine(), S: s_unitsCrushedText);
                                    _ = log.ArmyMessages.Add(translatedText);
                                    log.ArmyIcon = 2;
                                    break;
                            }
                        }

                        log.ArmyView.Setup(this, selection: 255);
                        for (int i = 0, last = Units.Count - 1; i <= last; i++)
                        {
                            Troop troop = Units.GetUnit(i);
                            if (((selection >>> i) & 1) != 0)
                            {
                                int hitPoints = troop.GetHitPoints();
                                log.DamageValues.Add(hitPoints.TruncateToByte());
                                log.DamageTypes.Add(9);
                                troop.SetHitPoints(0);
                            }
                            else
                            {
                                log.DamageValues.Add(0);
                                log.DamageTypes.Add(9);
                            }
                        }

                        log.ValidateGameOver();
                        EventLog.DistributeLocationEventLog(log, Player, checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel), execute: true);
                    });
                }
            }

            Validate();
        }
    }

    // Army.PAS:785
    public void ValidateTerrain(int terrainType, int overlayType) => ValidateTerrain(terrainType, overlayType, Player);

    // Army.PAS:790
    public void Validate()
    {
        using (GetEngine().StrategicMap.LockGameOverEvent())
        using (BeginUpdate())
        {
            for (int i = Units.Count - 1; i >= 0; i--)
            {
                Troop troop = Units[i];
                if (troop.GetHitPoints() == 0)
                {
                    if (troop.GetAbilityEnabled(AbilityId.Possessed))
                    {
                        Unit newUnit = new(null) { Holder = CreationHolder() };
                        newUnit.SetUnitResource(GetEngine().GamePack.UnitResources.GetUnitResource(152));
                        troop.Killed();
                        // Army.PAS:801 adds this replacement and does not release it. The original
                        // leaks a refusal. A leak is not game state, so a refusal ends the replacement.
                        if (!AddUnit(newUnit))
                        {
                            RetireRefused(newUnit);
                        }
                    }
                    else
                    {
                        troop.Killed();
                    }
                }
            }
        }
    }

    // Army.PAS:812
    public void UpdateFormation()
    {
        string sourceName = "";
        int level = 0;
        Troop troop;
        for (int i = Units.Count - 1; i >= 0; i--)
        {
            troop = Units[i];
            _ = (sbyte)troop.UpdateMoraleValue();
            if (troop.GetAbilityEnabled(AbilityId.Leadership) || troop.GetAbilityLevel(AbilityId.Leadership) > 0)
            {
                GetEngine().GamePack.AbilityControl.GetAbility<LeadershipAbility>(AbilityId.Leadership).ResetExternalSource(troop);
                int unitLevel = troop.GetAbilityLevel(AbilityId.Leadership);
                if (unitLevel > level)
                {
                    level = unitLevel;
                    // The troop has the ability at this level, so one of its owners holds it.
                    sourceName = troop.GetAbilityOwner(AbilityId.Leadership)!.GetOwnerName();
                    if (sourceName == AbilityRules.TranslateResourceString(GetEngine(), S: GameText.InherentText))
                    {
                        sourceName = troop.GetName();
                    }
                }
            }
        }

        if (level > 0)
        {
            for (int i = Units.Count - 1; i >= 0; i--)
            {
                troop = Units[i];
                if (troop.GetAbilityLevel(AbilityId.Leadership) < level)
                {
                    GetEngine().GamePack.AbilityControl.GetAbility<LeadershipAbility>(AbilityId.Leadership).SetExternalSource(troop, level: level.TruncateToByte(), sourceName);
                }
            }
        }
    }

    // Army.PAS:841
    public void Update()
    {
        if (UpdateCount == 0 && Status.Contains(ArmyStatuses.Activated))
        {
            LockChanged();
            try
            {
                Units.Sort();
                UpdateVisibilityRanges();
                UpdateUnfog();
                UpdateUpkeep();
                UpdateConcealedUnits();
                UpdateConcealment();
                UpdateFormation();
                UpdateIndependentRelation();
                StrategicMap strategicMap = GetEngine().StrategicMap;
                if (strategicMap.Status.Contains(HexSpriteMapStatuses.Editting) && Location.X != -1)
                {
                    strategicMap.ScannerIconsChangedRadius(checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel), radius: 0);
                }
            }
            finally
            {
                // An army that keeps the lock never updates again (deviations.md section 261).
                UnlockChanged();
            }

            TriggerOnUpdateEvent();
        }
    }

    // Army.PAS:861
    public void TriggerOnUpdateEvent()
    {
        if (UpdateCount == 0 && Status.Contains(ArmyStatuses.Activated))
        {
            GetEngine().StrategicMap.NotifyArmyChanged(this);
            _update?.Invoke(this);
        }
    }

    // Army.PAS:870
    public void Activate()
    {
        Assert(!Status.Contains(ArmyStatuses.Activated), message: "Army already activated", file: "Army.PAS", line: 1171);
        if (OldAIBehavior == GroupBehavior.None)
        {
            OldAIBehavior = GetOldAIBehavior();
        }

        // The original walks the live list from the last unit down. The port copies the units and
        // walks that copy from the first unit up. A dispose during Activate leaves the copy intact.
        // An army whose unit fails here is on the map all the same (deviations.md section 260).
        TeardownSequence activation = new();
        activation.Step("activate the units", step: GateSwitches.EmulateOriginalBugs ? ActivateUnitsInDescendingIndexOrder : ActivateUnitsInAscendingIndexOrder);
        Status |= ArmyStatuses.Activated;
        _upkeep = 0;
        if (Player is not null)
        {
            _ = GetEngine().StrategicMap.Players.GetPlayers(Player).Armies.AddChild(this);
        }

        // { Original treats X = 0 as an unset location. }
        if (Location.X == 0)
        {
            Location = new MapCoordinate(-1, -1, -1);
        }

        activation.Step("update the army", step: Update);
        activation.Finish();
    }

    // The live descending loop. Unit.Activate can remove the current unit, and the next lower index stays put.
    private void ActivateUnitsInDescendingIndexOrder()
    {
        for (int index = Units.Count - 1; index >= 0; index--)
        {
            Troop troop = Units[index];
            if (!troop.UnitStatus.Contains(UnitStatuses.Activated))
            {
                troop.Activate();
            }
        }
    }

    // A copy in ascending index order. Activate can dispose a unit and change the live list under the walk.
    private void ActivateUnitsInAscendingIndexOrder()
    {
        TeardownSequence activation = new();
        int count = Units.Count;
        Troop[] troops = new Troop[count];
        for (int index = 0; index < count; index++)
        {
            troops[index] = Units[index];
        }

        for (int index = 0; index < troops.Length; index++)
        {
            Troop troop = troops[index];
            if (!troop.UnitStatus.Contains(UnitStatuses.Activated))
            {
                activation.Step("activate the unit", step: troop.Activate);
            }
        }

        activation.Finish();
    }

    // Army.PAS:1186
    public void Deactivate()
    {
        if (Status.Contains(ArmyStatuses.Activated))
        {
            if (_unfogRange != 0)
            {
                _ = GetEngine().StrategicMap.FogArea(checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel), range: _unfogRange);
                _unfogRange = 0;
            }

            for (int i = Units.Count - 1; i >= 0; i--)
            {
                Troop troop = Units[i];
                if (troop.UnitStatus.Contains(UnitStatuses.Activated))
                {
                    troop.Deactivate();
                }
            }

            if (Player is not null)
            {
                _ = GetEngine().StrategicMap.Players.GetPlayers(Player).Armies.RemoveChild(this);
                StrategicMap strategicMap = GetEngine().StrategicMap;
                Player player = strategicMap.Players.GetPlayers(Player);
                strategicMap.Players.GetPlayers(Player).SetArmyUpkeep(player.ArmyUpkeep - _upkeep);
            }

            Status &= ~ArmyStatuses.Activated;
        }
    }

    // Army.PAS:1211
    public int ValidateSelection(int selection) => selection & AbilityRules.ArmySelectionMasks[Units.Count];

    // Army.PAS:1216
    public int SelectionCount(int selection)
    {
        selection &= AbilityRules.ArmySelectionMasks[Units.Count];
        int result = 0;
        while (selection != 0)
        {
            if ((selection & 1) != 0)
            {
                result += 1;
            }

            selection >>>= 1;
        }

        return result;
    }

    // Army.PAS:1227
    public int ValidateMoveSelection(int selection)
    {
        int result = ValidateSelection(selection);
        if (IndexOfTransporter(255) != -1 && (UnitsInTransporter() & ~selection) != 0 && Transporter(selection) is not null)
        {
            Troop? transporter = Transporter(255);
            return result & ~(1 << IndexOfChild(transporter));
        }

        return result;
    }

    // Army.PAS:1235
    public void Select() => Status |= ArmyStatuses.Selected;

    // Army.PAS:1238
    public void Unselect() => Status &= ~ArmyStatuses.Selected;

    // Army.PAS:1244
    public bool GetUnitConcealed(int index)
    {
        MapField field = GetEngine().StrategicMap.MapContainer.GetField(checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel));
        return Units[index].ConcealedOnMapField(field);
    }

    // Army.PAS:1262
    public bool GetUnitsConcealedForPlayer(int selection, PlayerId? player)
    {
        selection = ValidateSelection(selection);
        return selection == (ConcealedUnits & selection) && GetConcealedForPlayer(player);
    }

    // Army.PAS:1298
    public void SetPlayer(PlayerId? player)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.Players.FindPlayer(player) is null)
        {
            player = PlayerId.Independent;
        }

        if (player != Player)
        {
            using (BeginUpdate())
            {
                if (Status.Contains(ArmyStatuses.Activated))
                {
                    if (Player is not null)
                    {
                        Player previousPlayer = strategicMap.Players.GetPlayers(Player);
                        strategicMap.Players.GetPlayers(Player).SetArmyUpkeep(previousPlayer.ArmyUpkeep - _upkeep);
                        _ = GetEngine().StrategicMap.Players.GetPlayers(Player).Armies.RemoveChild(this);
                    }

                    Player = player;
                    if (Player is not null)
                    {
                        StrategicMap engineStrategicMap = GetEngine().StrategicMap;
                        Player newPlayer = engineStrategicMap.Players.GetPlayers(Player);
                        engineStrategicMap.Players.GetPlayers(Player).SetArmyUpkeep(newPlayer.ArmyUpkeep + _upkeep);
                        _ = GetEngine().StrategicMap.Players.GetPlayers(Player).Armies.AddChild(this);
                    }

                    for (int i = Units.Count - 1; i >= 0; i--)
                    {
                        Units[i].SetPlayer(Player);
                    }

                    if (Location.X != -1)
                    {
                        GetEngine().StrategicMap.ScannerIconsChangedRadius(checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel), radius: 0);
                    }

                    if (PlayerIdExtensions.ToOriginal(Player) > 0 && GetEngine().StrategicMap.Day > 0)
                    {
                        if (GetEngine().StrategicMap.Players.GetPlayers(player).PlayerType != PlayerType.Human)
                        {
                            SetBehavior(255, behavior: GroupBehavior.Passive);
                        }
                    }

                    UpdateUnfog();
                    UpdateExploration();
                }
                else
                {
                    Player = player;
                }
            }
        }
    }

    // Army.PAS:1332
    public DamageTypes ImmunityTypes(int selection)
    {
        DamageTypes result = AbilityRules.AllDamageTypes;
        int unitIndex = 0;
        while (result != DamageTypes.None && unitIndex != Units.Count)
        {
            if ((selection & 1) != 0)
            {
                result &= Units[unitIndex].GetImmunityTypes();
            }

            selection >>>= 1;
            unitIndex += 1;
        }

        return result;
    }

    // Army.PAS:1346
    public int ObtainValue(int selection)
    {
        int result = 0;
        foreach (Troop troop in Units)
        {
            if ((selection & 1) != 0)
            {
                result += troop.GetObtainValue();
            }

            selection >>>= 1;
        }

        return result;
    }

    // Army.PAS:1357
    public int MovePoints(int selection)
    {
        Troop? transport = Transporter(selection);
        int result;
        if (transport is not null)
        {
            return transport.GetMovePoints();
        }
        else
        {
            if (selection != 0)
            {
                result = 50;
                foreach (Troop listedTroop in Units)
                {
                    if ((selection & 1) != 0)
                    {
                        Troop troop = listedTroop;
                        if (troop.GetMovePoints() < result)
                        {
                            result = troop.GetMovePoints();
                        }
                    }

                    selection >>>= 1;
                }
            }
            else
            {
                return 0;
            }
        }

        return result;
    }

    // Army.PAS:1378
    public int Moves(int selection)
    {
        Troop? transport = Transporter(selection);
        int result;
        if (transport is not null)
        {
            return transport.Moves;
        }
        else
        {
            if (selection != 0)
            {
                result = 50;
                foreach (Troop listedTroop in Units)
                {
                    if ((selection & 1) != 0)
                    {
                        Troop troop = listedTroop;
                        if (troop.Moves < result)
                        {
                            result = troop.Moves;
                        }
                    }

                    selection >>>= 1;
                }
            }
            else
            {
                return 0;
            }
        }

        return result;
    }

    // Army.PAS:1399
    public MoveTypes MoveTypes(int selection)
    {
        Troop? transport = Transporter(selection);
        MoveTypes result;
        if (transport is not null)
        {
            return transport.GetMoveTypes();
        }
        else
        {
            result = World.Movement.MoveTypes.None;
            for (int i = 0, last = Units.Count - 1; i <= last; i++)
            {
                if ((selection & 1) != 0)
                {
                    result |= Units[i].GetMoveTypes();
                }

                selection >>>= 1;
            }
        }

        return result;
    }

    // Army.PAS:1416
    public MoveTypes GetPartyMoves(int selection)
    {
        MoveTypes result = default;
        Troop? transport = Transporter(selection);
        if (transport is null)
        {
            MoveTypes common = AllMoveTypes;
            int moveType = (int)MoveType.Flying;
            for (int unitIndex = 0, last = Units.Count - 1; unitIndex <= last; unitIndex++)
            {
                if (((1 << unitIndex) & selection) != 0)
                {
                    MoveTypes moves = Units[unitIndex].GetMoveTypes();
                    common &= moves;
                    if (moveType != -1)
                    {
                        if ((MoveType)moveType == MoveType.Flying)
                        {
                            if (!moves.Contains(World.Movement.MoveTypes.Flying))
                            {
                                moveType = moves.Contains(World.Movement.MoveTypes.Swimming) ? (int)MoveType.Swimming : (int)MoveType.Walking;
                            }
                        }
                        else
                        {
                            if ((MoveType)moveType == MoveType.Swimming)
                            {
                                if (((World.Movement.MoveTypes.Flying | World.Movement.MoveTypes.Swimming) & moves) == World.Movement.MoveTypes.None)
                                {
                                    moveType = (int)MoveType.Walking;
                                }
                            }
                            else
                            {
                                if ((MoveType)moveType == MoveType.Walking)
                                {
                                    if (((World.Movement.MoveTypes.Walking | World.Movement.MoveTypes.Flying | ForestryThroughLavaCrossing) & moves) == World.Movement.MoveTypes.None)
                                    {
                                        moveType = -1;
                                    }
                                }
                            }
                        }
                    }
                }
            }

            // { Original leaves Result uninitialized when the units share no movement mode. }
            if (moveType != -1)
            {
                result = ((MoveType)moveType).ToFlag();
            }

            result |= common;
        }
        else
        {
            return transport.GetMoveTypes();
        }

        return result;
    }

    // Army.PAS:1450
    public int MoveOnMovePoints(int selection, int terrainType, int overlayType)
    {
        MovePointTable table = default;
        table.Fill(1);
        Troop? transport = Transporter(selection);
        if (transport is not null)
        {
            transport.CreateMovePointTable(out table);
        }
        else
        {
            for (int i = 0, last = Units.Count - 1; i <= last; i++)
            {
                if ((selection & 1) != 0)
                {
                    Units[i].CreateMovePointTable(out MovePointTable unitTable);
                    table.Maximize(unitTable);
                }

                selection >>>= 1;
            }
        }

        return table[terrainType][overlayType - MovementTables.FirstOverlay];
    }

    // Army.PAS:1469
    public MovePointTable CreateMovePointTable(int selection)
    {
        int count = 0;
        MovePointTable table = default;
        table.Fill(1);
        Troop? transport = Transporter(selection);
        if (transport is not null)
        {
            transport.CreateMovePointTable(out table);
            count += 1;
        }
        else
        {
            for (int i = 0, last = Units.Count - 1; i <= last; i++)
            {
                if ((selection & 1) != 0)
                {
                    Units[i].CreateMovePointTable(out MovePointTable unitTable);
                    table.Maximize(unitTable);
                    count += 1;
                }

                selection >>>= 1;
            }
        }

        if (count == 0)
        {
            table.Fill(-1);
        }
        return table;
    }

    // Army.PAS:1494
    public bool ValidTerrain(int selection, int terrainType, int overlayType)
    {
        Troop? transport = Transporter(selection);
        bool result;
        if (transport is null)
        {
            int unitIndex = 0;
            result = true;
            while (unitIndex != Units.Count && result)
            {
                if (((1 << unitIndex) & selection) != 0)
                {
                    result = Units[unitIndex].ValidTerrain(terrainType, overlayType);
                }

                unitIndex += 1;
            }
        }
        else
        {
            return transport.ValidTerrain(terrainType, overlayType);
        }

        return result;
    }

    // Army.PAS:1512
    public bool ValidTerrain(int terrainType, int overlayType)
    {
        Troop? transport = Transporter(255);
        bool result;
        if (transport is null)
        {
            int unitIndex = 0;
            result = true;
            while (unitIndex != Units.Count && result)
            {
                result = Units[unitIndex].ValidTerrain(terrainType, overlayType);
                unitIndex += 1;
            }
        }
        else
        {
            return transport.ValidTerrain(terrainType, overlayType);
        }

        return result;
    }

    // Army.PAS:1529
    public bool CanPlace(int x, int y, int mapLevel)
    {
        MapField field = GetEngine().StrategicMap.MapContainer.GetField(x, y, mapLevel);
        bool result = ValidTerrain(terrainType: field.TerrainNumber, overlayType: field.OverlayType.ToOriginal());
        if (!Status.Contains(ArmyStatuses.Activated))
        {
            int unitIndex = 0;
            while (result && unitIndex != Units.Count)
            {
                result = Units[unitIndex].CanActivate();
                unitIndex += 1;
            }
        }

        return result;
    }

    // Army.PAS:1543
    public void MovedTo(MapField? oldField, MapField newField, int maxCost)
    {
        using (BeginUpdate())
        {
            UserMode &= ~ArmyUserModes.Guard;
            Troop? troop = Transporter(255);
            if (troop is null)
            {
                for (int i = Units.Count - 1; i >= 0; i--)
                {
                    Units[i].MovedTo(oldField, newField, maxCost);
                }
            }
            else
            {
                troop.MovedTo(oldField, newField, maxCost);
                for (int i = Units.Count - 1; i >= 0; i--)
                {
                    troop = Units[i];
                    if (!troop.GetTransporter())
                    {
                        troop.MovedTo(oldField, newField, maxCost: 0);
                    }
                }
            }

            UpdateExploration();
        }
    }

    // Army.PAS:1565
    public int MaxSize()
        => Units.Select(static troop => troop.GetTransportCapacity())
            .Where(static capacity => capacity != 0)
            .Select(static capacity => capacity + 1)
            .Prepend(8)
            .Min();

    // Army.PAS:1576
    public Hero? Hero(int selection, HeroTypes types)
    {
        int unitIndex = 0;
        Hero? result = null;
        while (unitIndex != Units.Count && result is null)
        {
            if ((selection & 1) != 0)
            {
                Troop troop = Units[unitIndex];
                if (troop is Hero hero && types.Contains(hero.HeroType.ToFlag()))
                {
                    result = hero;
                }
            }

            selection >>>= 1;
            unitIndex += 1;
        }

        return result;
    }

    // Army.PAS:1593
    public Leader? Leader(int selection)
    {
        int unitIndex = 0;
        Leader? result = null;
        while (unitIndex != Units.Count && result is null)
        {
            if ((selection & 1) != 0)
            {
                // Class id 131634 is registered only for Leader. GetType matches that class exactly.
                // A pattern match on its own also matches a subclass. No subclass exists today.
                // A null unit fails at GetType.
                Troop troop = Units[unitIndex];
                if (troop.GetType() == typeof(Leader) && troop is Leader leader)
                {
                    result = leader;
                }
            }

            selection >>>= 1;
            unitIndex += 1;
        }

        return result;
    }

    // Army.PAS:1608
    public Troop? Transporter(int selection)
    {
        int unitIndex = 0;
        Troop? result = null;
        while (unitIndex != Units.Count && result is null)
        {
            if ((selection & 1) != 0)
            {
                if (Units[unitIndex].GetTransporter())
                {
                    result = Units[unitIndex];
                }
            }

            selection >>>= 1;
            unitIndex += 1;
        }

        return result;
    }

    // Army.PAS:1623
    public int IndexOfTransporter(int selection)
    {
        int result = Units.Count;
        while (result != 0)
        {
            result -= 1;
            if (((1 << result) & selection) != 0 && Units[result].GetTransporter())
            {
                return result;
            }
        }

        return -1;
    }

    // Army.PAS:1634
    public int UnitsInTransporter()
    {
        int result;
        if (Location.X != -1)
        {
            MapField field = GetEngine().StrategicMap.MapContainer.GetField(checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel));
            int unitIndex = 0;
            result = 0;
            while (unitIndex != Units.Count)
            {
                if (!Units[unitIndex].ValidTerrain(terrainType: field.TerrainNumber, overlayType: field.OverlayType.ToOriginal()))
                {
                    result = (result + (1 << unitIndex)).TruncateToByte();
                }

                unitIndex += 1;
            }
        }
        else
        {
            return 0;
        }

        return result;
    }

    // Army.PAS:1652
    public void UpdateVisibilityRanges()
    {
        int vision = 0;
        int trueVision = 0;
        for (int i = 0, last = Units.Count - 1; i <= last; i++)
        {
            int range = Units[i].VisibilityRange().TruncateToByte();
            if (range > vision)
            {
                vision = range;
            }

            range = Units[i].TrueVisionRange().TruncateToByte();
            if (range > trueVision)
            {
                trueVision = range;
            }
        }

        _visibilityRanges = ((trueVision << 4) + vision).TruncateToByte();
    }

    // Army.PAS:1667
    public int VisibilityRange() => _visibilityRanges & 0xF;

    // Army.PAS:1670
    public int TrueVisionRange() => _visibilityRanges >>> 4;

    // Army.PAS:1673
    public void TurnUnFogOff()
    {
        if (Status.Contains(ArmyStatuses.Activated))
        {
            int range = _unfogRange;
            if (range != 0)
            {
                _ = GetEngine().StrategicMap.FogArea(checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel), range);
                _unfogRange = 0;
            }
        }
    }

    // Army.PAS:1687
    public void UpdateExploration()
    {
        if (Status.Contains(ArmyStatuses.Activated))
        {
            for (int playerNumber = 1, last = GetEngine().StrategicMap.Players.GetCount() - 1; playerNumber <= last; playerNumber++)
            {
                if (playerNumber == PlayerIdExtensions.ToOriginal(Player) || GetEngine().StrategicMap.Players.GetPlayers(Player).DiplomaticRelations.GetDiplomaticRelation(PlayerId.FromOriginal((sbyte)playerNumber)) == DiplomaticRelation.Alliance)
                {
                    int visibilityRange = VisibilityRange();
                    _ = GetEngine().StrategicMap.ExploreArea(checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel), player: PlayerId.FromOriginal((sbyte)playerNumber), range: visibilityRange);
                }
            }
        }
    }

    // Army.PAS:1697
    public void UpdateUnfog()
    {
        if (Status.Contains(ArmyStatuses.Activated))
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            int range = strategicMap.SeatedPlayer is not null && (strategicMap.SeatedPlayer == Player || strategicMap.Players.GetPlayers(Player).DiplomaticRelations.GetDiplomaticRelation(strategicMap.SeatedPlayer) == DiplomaticRelation.Alliance)
                ? VisibilityRange()
                : 0;

            if (range != _unfogRange)
            {
                if (_unfogRange != 0)
                {
                    _ = strategicMap.FogArea(checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel), range: _unfogRange);
                }

                _unfogRange = range.TruncateToByte();
                if (Location.X != -1)
                {
                    if (_unfogRange != 0)
                    {
                        _ = GetEngine().StrategicMap.UnFogArea(checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel), range: _unfogRange);
                    }
                }
                else
                {
                    _unfogRange = 0;
                }
            }
        }
    }

    // Army.PAS:1739
    public AddUnitsResult CanAddUnits(UnitCollection units)
    {
        int transportCount = units.Count(static troop => troop.GetTransporter());

        if (IndexOfTransporter(255) != -1)
        {
            transportCount += 1;
        }
        if (transportCount <= 1)
        {
            if (transportCount == 1)
            {
                Troop? transport = Transporter(255);
                if (transport is null)
                {
                    int unitIndex = 0;
                    int limit = units.Count - 1;
                    for (; unitIndex <= limit; unitIndex += 1)
                    {
                        if (units.GetUnit(unitIndex).GetTransporter())
                        {
                            transport = units.GetUnit(unitIndex);
                        }
                    }
                }

                // One transporter was counted, in this army or in the units.
                return units.Count + Units.Count <= transport!.GetTransportCapacity() + 1 ? AddUnitsResult.Ok : AddUnitsResult.TooManyUnits;
            }
            else
            {
                if (units.Count + Units.Count <= 8)
                {
                    // { Original repeats the list count test before testing each candidate. }
                    return units.FindIndex(troop => !CanAddUnit(troop)) >= 0 ? AddUnitsResult.InvalidMoveType : AddUnitsResult.Ok;
                }
                else
                {
                    return AddUnitsResult.TooManyUnits;
                }
            }
        }
        else
        {
            return AddUnitsResult.MultipleTransporters;
        }
    }

    // Army.PAS:1782
    public AddUnitsResult CanAddUnitSelection(UnitCollection units, int selection)
    {
        DelphiList<Troop> list = [];
        int unitIndex = 0;
        int last = units.Count - 1;
        for (; unitIndex <= last; unitIndex += 1)
        {
            if ((selection & 1) != 0)
            {
                _ = list.Add(units.GetUnit(unitIndex));
            }

            selection >>>= 1;
        }

        // The loop above adds units only, so no entry of the list is empty.
        int transportCount = list.Count(static troop => troop!.GetTransporter());

        if (IndexOfTransporter(255) != -1)
        {
            transportCount += 1;
        }

        AddUnitsResult result;
        if (transportCount <= 1)
        {
            if (transportCount == 1)
            {
                Troop? transport = Transporter(255);
                if (transport is null)
                {
                    unitIndex = 0;
                    int lastListIndex = list.Count - 1;
                    for (; unitIndex <= lastListIndex; unitIndex += 1)
                    {
                        if (list[unitIndex]!.GetTransporter())
                        {
                            transport = list[unitIndex];
                        }
                    }
                }

                int count = Units.Count;
                // One transporter was counted, in this army or in the list.
                int transportCapacity = transport!.GetTransportCapacity();
                result = list.Count + count <= transportCapacity + 1 ? AddUnitsResult.Ok : AddUnitsResult.TooManyUnits;
            }
            else
            {
                int count = Units.Count;
                result = list.Count + count <= 8
                    ? list.FindIndex(troop => !CanAddUnit(troop!)) >= 0 ? AddUnitsResult.InvalidMoveType : AddUnitsResult.Ok
                    : AddUnitsResult.TooManyUnits;
            }
        }
        else
        {
            result = AddUnitsResult.MultipleTransporters;
        }
        return result;
    }

    // Army.PAS:1818
    public AddUnitsResult AddUnitSelection(UnitCollection units, int selection)
    {
        AddUnitsResult result = CanAddUnitSelection(units, selection);
        if (result == AddUnitsResult.Ok)
        {
            UnitUserList list;
            using (units.Holder.BeginUpdate())
            {
                list = new UnitUserList(null) { Holder = CreationHolder() };
                for (int unitIndex = units.Count - 1; unitIndex >= 0; unitIndex--)
                {
                    if (((1 << unitIndex) & selection) != 0)
                    {
                        Troop troop = units.GetUnit(unitIndex);
                        if (troop.GetTransporter())
                        {
                            // The transporter pre-check tests capacity only. A false add has
                            // already cleared the old owner, so the troop ends here.
                            if (!AddUnit(troop))
                            {
                                RetireRefused(troop);
                            }
                        }
                        else
                        {
                            // UnitUserList.AddUnit returns false only when CanAddToList is false,
                            // and that method returns true. A false result leaves the old owner.
                            _ = list.AddUnit(troop);
                        }
                    }
                }

                for (int i = list.GetCount() - 1; i >= 0; i--)
                {
                    Troop troop = list.GetUnit(i);
                    if (!AddUnit(troop))
                    {
                        RetireRefused(troop);
                    }
                }
            }
            list.Dispose();
        }

        return result;
    }

    // Army.PAS:1881
    public Troop? SelectionUnit(int selection, int index)
    {
        Troop? result = null;
        int unitIndex = 0;
        while (unitIndex != Units.Count && result is null)
        {
            if ((selection & 1) != 0)
            {
                if (index == 0)
                {
                    result = Units[unitIndex];
                }

                index -= 1;
            }

            selection >>>= 1;
            unitIndex += 1;
        }

        return result;
    }

    // Army.PAS:1919
    public void MakeIndependent(int selection, ArmyHSList armies)
    {
        int locationX;
        int locationY;
        int locationMapLevel;
        ArmyHexSprite? PlaceIndependentArmy(int x, int y, int mapLevel, Army army)
        {
            if (army.Units.Count == 0)
            {
                return null;
            }

            ArmyHexSprite? result = null;
            try
            {
                result = new ArmyHexSprite(null) { Holder = CreationHolder() };
                Army independentArmy = result.Army;
                _ = independentArmy.BeginUpdate();
                try
                {
                    _ = independentArmy.AddUnits(army.Units);
                    if (result.Place(locationX, locationY, locationMapLevel, mode: ArmyPlaceModes.Safe | ArmyPlaceModes.ScanArea))
                    {
                        result.Activate();
                    }
                    else
                    {
                        independentArmy.Kill(255);
                        result.Dispose();
                    }
                }
                catch (Exception error)
                {
                    HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
                }
                finally
                {
                    // An army that keeps the lock never updates again (deviations.md section 261).
                    independentArmy.EndUpdate();
                }
            }
            catch (Exception error)
            {
                // { Original suppresses placement failures without releasing a partly built army. }
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            }

            // An army that failed after it got its hex is on the map.
            return result is { OwnerOrNull: not null } ? result : null;
        }

        Army? goodArmy;
        Army? evilArmy;
        DelphiList<Army> raceArmies;
        DelphiList<Troop> units;
        using (BeginUpdate())
        {
            goodArmy = null;
            evilArmy = null;
            raceArmies = [];
            units = [];
            try
            {
                for (int i = 0, last = Units.Count - 1; i <= last; i++)
                {
                    if ((selection & 1) != 0)
                    {
                        _ = units.Add(Units[i]);
                    }

                    selection >>>= 1;
                }

                // The loop above adds units only, so no entry of units is empty. A race index that is set
                // names a filled entry of raceArmies.
                Troop troop;
                for (int i = units.Count - 1; i >= 0; i--)
                {
                    troop = units.List[i]!;
                    if (troop.GetRace() != -1 && !troop.GetAbilityEnabled(AbilityId.Possessed))
                    {
                        if (troop.GetRace() >= raceArmies.Count)
                        {
                            raceArmies.Count = troop.GetRace() + 1;
                        }

                        int raceIndex = troop.GetRace();
                        if (raceArmies.List[raceIndex] is null)
                        {
                            Army raceArmy = new(null) { Holder = CreationHolder() };
                            int raceIndexForArmy = troop.GetRace();
                            raceArmies.List[raceIndexForArmy] = raceArmy;
                        }

                        int raceIndexForUnit = troop.GetRace();
                        _ = raceArmies.List[raceIndexForUnit]!.AddUnit(troop);
                        units.Delete(i);
                    }
                }

                for (int i = units.Count - 1; i >= 0; i--)
                {
                    troop = units.List[i]!;
                    Alignment alignment = troop.GetAlignment();
                    int bestRaceIndex = -1;
                    for (int raceIndex = raceArmies.Count - 1; raceIndex >= 0; raceIndex--)
                    {
                        if (raceArmies.List[raceIndex] is not null && GetEngine().GamePack.RaceResources.GetRaceResource(raceIndex).Alignments.Contains(alignment.ToFlag()))
                        {
                            // { Original chooses the largest compatible race group. }
                            if (bestRaceIndex == -1 || raceArmies.List[bestRaceIndex]!.Units.Count <= raceArmies.List[raceIndex]!.Units.Count)
                            {
                                bestRaceIndex = raceIndex;
                            }
                        }
                    }

                    if (bestRaceIndex != -1)
                    {
                        _ = raceArmies.List[bestRaceIndex]!.AddUnit(troop);
                        units.Delete(i);
                    }
                    else
                    {
                        if (AlignmentTables.GoodAlignments.Contains(alignment.ToFlag()) && (!AlignmentTables.EvilAlignments.Contains(alignment.ToFlag()) || (goodArmy is not null && evilArmy is null) || (goodArmy is null && evilArmy is null) || (goodArmy is not null && evilArmy is not null && goodArmy.Units.Count >= evilArmy.Units.Count)))
                        {
                            goodArmy ??= new Army(null) { Holder = CreationHolder() };

                            _ = goodArmy.AddUnit(troop);
                            units.Delete(i);
                        }
                        else
                        {
                            evilArmy ??= new Army(null) { Holder = CreationHolder() };

                            _ = evilArmy.AddUnit(troop);
                            units.Delete(i);
                        }
                    }
                }
            }
            catch
            {
                // Units that wait in an army without a hex are lost with it (deviations.md section 260).
                List<Army> waitingArmies = [.. raceArmies.List.Append(goodArmy).Append(evilArmy).OfType<Army>()];
                TeardownSequence giveBack = new();
                foreach (Troop waitingTroop in waitingArmies.SelectMany(static army => army.Units).ToList())
                {
                    giveBack.Step("give a unit back", step: () => TakeBack(waitingTroop));
                }

                foreach (Army army in waitingArmies)
                {
                    giveBack.Step("dispose an army", step: army.Dispose);
                }

                try
                {
                    giveBack.Finish();
                }
                catch (Exception error)
                {
                    HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
                }

                throw;
            }

            locationX = Location.X;
            locationY = Location.Y;
            locationMapLevel = Location.MapLevel;
        }
        ArmyHexSprite? armyHexSprite;
        for (int i = 0, last = raceArmies.Count - 1; i <= last; i++)
        {
            if (raceArmies.List[i] is not null)
            {
                armyHexSprite = PlaceIndependentArmy(locationX, locationY, mapLevel: locationMapLevel, army: raceArmies.List[i]!);
                if (armies is not null && armyHexSprite is not null)
                {
                    _ = armies.AddChild(armyHexSprite);
                }

                raceArmies.List[i]?.Dispose();
                raceArmies.List[i] = null;
            }
        }

        if (goodArmy is not null)
        {
            armyHexSprite = PlaceIndependentArmy(locationX, locationY, mapLevel: locationMapLevel, army: goodArmy);
            if (armies is not null && armyHexSprite is not null)
            {
                _ = armies.AddChild(armyHexSprite);
            }

            goodArmy.Dispose();
        }

        if (evilArmy is not null)
        {
            armyHexSprite = PlaceIndependentArmy(locationX, locationY, mapLevel: locationMapLevel, army: evilArmy);
            if (armies is not null && armyHexSprite is not null)
            {
                _ = armies.AddChild(armyHexSprite);
            }

            evilArmy.Dispose();
        }
    }

    // Army.PAS:2029
    public void UpdateIndependentRelation()
    {
        if (Player == PlayerId.Independent)
        {
            int relation = -1;
            bool isSameRace = true;
            int unitIndex = Units.Count;
            while (isSameRace && unitIndex != 0)
            {
                unitIndex -= 1;
                int unitRaceIndex = !Units[unitIndex].GetAbilityEnabled(AbilityId.Possessed) ? Units[unitIndex].GetRace() : -1;

                if (unitRaceIndex != -1 && unitRaceIndex != relation)
                {
                    if (relation == -1)
                    {
                        relation = unitRaceIndex.TruncateToSByte();
                    }
                    else
                    {
                        isSameRace = false;
                    }
                }
            }

            if (isSameRace && relation == -1)
            {
                if (Location.X != -1)
                {
                    relation = IndependentRelation;
                    IndependentRelation = -1;
                    IndependentRelation = GetEngine().StrategicMap.MapContainer.GetField(checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel)).GetIndependentRelation().TruncateToSByte();
                    if (IndependentRelation >= 0)
                    {
                        relation = IndependentRelation;
                    }
                    else
                    {
                        IndependentRelation = relation;
                        relation = -1;
                    }
                }

                if (relation == -1)
                {
                    if (IndependentRelation >= 0)
                    {
                        relation = IndependentRelation;
                    }
                    else
                    {
                        isSameRace = false;
                    }
                }
            }

            unitIndex = Units.Count;
            while (isSameRace && unitIndex != 0)
            {
                unitIndex -= 1;
                bool isCompatible = relation == Units[unitIndex].GetRace();
                if (!isCompatible)
                {
                    Alignment alignment = Units[unitIndex].GetAlignment();
                    isCompatible = GetEngine().GamePack.RaceResources.GetRaceResource(relation).Alignments.Contains(alignment.ToFlag());
                }

                isSameRace = isCompatible;
            }

            if (!isSameRace)
            {
                bool isEvil = true;
                bool isGood = true;
                bool isNeutral = true;
                unitIndex = 0;
                int last = Units.Count - 1;
                for (; unitIndex <= last; unitIndex += 1)
                {
                    Troop troop = Units[unitIndex];
                    Alignment alignmentAlignment = troop.GetAlignment();
                    isEvil = isEvil && AlignmentTables.EvilAlignments.Contains(alignmentAlignment.ToFlag()) && (troop.GetRace() == -1 || alignmentAlignment is Alignment.Evil or Alignment.PureEvil);
                    isGood = isGood && AlignmentTables.GoodAlignments.Contains(alignmentAlignment.ToFlag()) && (troop.GetRace() == -1 || alignmentAlignment is Alignment.PureGood or Alignment.Good);
                    isNeutral = isNeutral && AlignmentTables.NeutralAlignments.Contains(alignmentAlignment.ToFlag());
                }

                IndependentRelation = isGood && !isEvil ? -2 : isEvil && !isGood ? -4 : -3;
            }
            else
            {
                IndependentRelation = relation;
            }
        }
        else
        {
            IndependentRelation = -1;
        }
    }

    // Army.PAS:2091
    public void Desert(int selection)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        using (strategicMap.LockGameOverEvent())
        {
            DelphiList<Troop> units = [];
            int count = SelectionCount(selection);
            ArmyInfoEventLog log = new(null, holder: CreationHolder());
            RefCountedInitialization.HandOffAndRelease(log, handOff: () =>
            {
                log.ArmyView.Setup(this, selection: 255);
                log.Selection = selection;
                log.Player = Player;
                log.Title = AbilityRules.TranslateResourceString(GetEngine(), S: s_desertionText);
                log.Triggers = ExecuteTriggers.User;
                if (strategicMap.PlayMode == PlayMode.Turn && GetEngine().Registry.GetClassicWindowPopupEvents().Contains(WindowPopupEvents.Rebellion))
                {
                    log.Triggers |= ExecuteTriggers.Event;
                    if (strategicMap.RequestCombatType)
                    {
                        log.Triggers |= ExecuteTriggers.NewTurn;
                    }
                }

                if (strategicMap.PlayMode == PlayMode.Simultaneous && GetEngine().Registry.GetSimultaneousWindowPopupEvents().Contains(WindowPopupEvents.Rebellion))
                {
                    log.Triggers |= ExecuteTriggers.Event | ExecuteTriggers.NewTurn;
                }

                log.Description = AbilityRules.TranslateResourceString(GetEngine(), S: s_leaderOfPartyStepsForwardText);
                log.Text = count == 1
                    ? AbilityRules.TranslateResourceString(GetEngine(), S: s_oneUnitDesertedText)
                    : AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_unitsDesertedFormat), arguments: [count.ToString(CultureInfo.InvariantCulture)]);

                StrategicMap engineStrategicMap = GetEngine().StrategicMap;
                if (engineStrategicMap.Players.GetPlayers(Player).Gems == 0 && engineStrategicMap.Players.GetPlayers(Player).GetUpkeep() > engineStrategicMap.Players.GetPlayers(Player).Income)
                {
                    if (count == 1)
                    {
                        string desertUnitNoUpkeep = AbilityRules.TranslateResourceString(GetEngine(), S: s_desertUnitNoUpkeepText);
                        log.Messages.Text = desertUnitNoUpkeep;
                    }
                    else
                    {
                        string desertUnitsNoUpkeep = AbilityRules.TranslateResourceString(GetEngine(), S: s_desertUnitsNoUpkeepText);
                        log.Messages.Text = desertUnitsNoUpkeep;
                    }
                }
                else
                {
                    if (ValidateSelection(255) == selection)
                    {
                        if (count == 1)
                        {
                            string desertUnitLowMorale = AbilityRules.TranslateResourceString(GetEngine(), S: s_desertUnitLowMoraleText);
                            log.Messages.Text = desertUnitLowMorale;
                        }
                        else
                        {
                            string desertUnitsLowMorale = AbilityRules.TranslateResourceString(GetEngine(), S: s_desertUnitsLowMoraleText);
                            log.Messages.Text = desertUnitsLowMorale;
                        }
                    }
                    else
                    {
                        if (count == 1)
                        {
                            string desertUnitLowMoraleSplit = AbilityRules.TranslateResourceString(GetEngine(), S: s_desertUnitLowMoraleSplitText);
                            log.Messages.Text = desertUnitLowMoraleSplit;
                        }
                        else
                        {
                            string desertUnitsLowMoraleSplit = AbilityRules.TranslateResourceString(GetEngine(), S: s_desertUnitsLowMoraleSplitText);
                            log.Messages.Text = desertUnitsLowMoraleSplit;
                        }
                    }
                }

                EventLog.DistributeLocationEventLog(log, player: null, checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel), execute: true);
            });

            for (int unitIndex = Units.Count - 1; unitIndex >= 0; unitIndex--)
            {
                int bit = 1 << unitIndex;
                if ((bit & selection) != 0 && Units.GetUnit(unitIndex).GetAbilityEnabled(AbilityId.Summoned))
                {
                    _ = units.Add(Units.GetUnit(unitIndex));
                    selection &= ~(byte)bit;
                }
            }

            using ArmyHSList armies = new(null) { Holder = CreationHolder() };
            sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(Player);
            MakeIndependent(selection, armies);
            while (units.Count != 0)
            {
                // The loop above adds units only.
                Troop troop = units[0]!;
                units.Delete(0);
                if (troop is Hero { Registered: true })
                {
                    _ = troop.AddRef();
                    troop.Killed();
                    troop.SetOwner(null);
                    _ = troop.Release();
                }
                else
                {
                    using (troop.PinOperation())
                    {
                        troop.Retire();
                        troop.Killed();
                        troop.SetOwner(null);
                    }
                }
            }

            for (int i = 0, last = armies.GetCount() - 1; i <= last; i++)
            {
                if (AbilityRules.DiplomaticRelation(PlayerId.Independent, armies[i].Army.IndependentRelation, otherPlayer: PlayerId.FromOriginal(playerNumber), otherIndependentRelation: 0, engine: GetEngine()) == DiplomaticRelation.War)
                {
                    armies[i].Army.SetBehavior(255, behavior: GroupBehavior.Raid);
                }
                else
                {
                    armies[i].Army.SetBehavior(255, behavior: GroupBehavior.Scout);
                }
            }
        }
    }

    // Army.PAS:2155
    public PartyStatus GetPartyStatus(int selection)
    {
        int morale = 100;
        int count = 0;
        CombatPredictor predictor = new(this);
        for (int i = 0, last = Units.Count - 1; i <= last; i++)
        {
            if ((selection & 1) != 0)
            {
                Troop troop = Units[i];
                int unitMorale = troop.MoraleValue;
                if (troop.GetUnitType() != UnitType.Machine)
                {
                    if (unitMorale < morale)
                    {
                        morale = unitMorale;
                    }

                    count += 1;
                }

                if (unitMorale <= 40)
                {
                    predictor.AddOpponent(troop, behindWall: 0);
                }
                else
                {
                    predictor.AddUnit(troop);
                }
            }

            selection >>>= 1;
        }

        PartyStatus result = predictor.Execute() == CombatResult.Defeat
            ? predictor.GetSuperiority() < 50 ? PartyStatus.Unruly : PartyStatus.Unrest
            : count == 0 || morale <= 60 ? PartyStatus.Stable : morale <= 80 ? PartyStatus.Content : PartyStatus.Cheerful;

        predictor.Dispose();
        return result;
    }

    // Army.PAS:2185
    public void UpdateDesertion()
    {
        if (Location.X != -1 && Player != PlayerId.Independent)
        {
            PartyStatus status = GetPartyStatus(255);
            if (status is PartyStatus.Unruly or PartyStatus.Unrest)
            {
                int chance = status == PartyStatus.Unrest ? 10 : 50;

                if (chance > GetEngine().StrategicMap.Random(100))
                {
                    int selection = 0;
                    foreach (Troop troop in Units.Reverse())
                    {
                        selection = (selection << 1).TruncateToByte();
                        if (troop.MoraleValue <= 40)
                        {
                            selection |= 1;
                        }
                    }

                    if (selection != 0)
                    {
                        Desert(selection);
                    }
                }
            }
        }
    }

    // Army.PAS:2208
    public bool ValidateCrusaders()
    {
        bool result = Units.FindLastIndex(static troop => troop.GetAbilityEnabled(AbilityId.Crusader)) >= 0;
        if (result)
        {
            using (BeginUpdate())
            {
                for (int i = Units.Count - 1; i >= 0; i -= 1)
                {
                    if (Units[i].GetAbilityEnabled(AbilityId.Crusader))
                    {
                        Units[i].ValidateCrusader();
                    }
                }

                return Units.Count != 0;
            }
        }
        else
        {
            return true;
        }
    }

    // Army.PAS:2230
    public void NewTurn(PlayerId player)
    {
        if (player == Player)
        {
            UserMode &= ~ArmyUserModes.TurnDone;
            if (ValidateCrusaders())
            {
                UpdateDesertion();
            }
        }
    }

    // Army.PAS:2239
    public void NewTurnDone(PlayerId player)
    {
        if (player == Player)
        {
            if (GetEngine().StrategicMap.Players.GetPlayers(Player).PlayerType != PlayerType.Human)
            {
                UpdateGroupBehavior();
            }
        }
    }

    // Army.PAS:2245
    public void NewDay()
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.Day == 1)
        {
            ResetDestinationPosition();
            if (Location.X != -1 && PlayerIdExtensions.ToOriginal(Player) > 0)
            {
                int visibilityRange = VisibilityRange();
                _ = strategicMap.ExploreArea(checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel), Player, range: visibilityRange);
                int visibilityRange2 = VisibilityRange();
                int trueVisionRange = TrueVisionRange();
                GetEngine().StrategicMap.UpdatePlayerSeen(Player, Location.X, Location.Y, L: Location.MapLevel, sightRadius: visibilityRange2, radius: trueVisionRange);
            }

            InitializeGroupBehavior();
        }
    }

    // Army.PAS:2283
    public bool CanActivate() => true;

    // Army.PAS:2288
    public MoveAction GetMoveAction(PlayerId? player)
    {
        if (player != Player)
        {
            if (GetEngine().StrategicMap.Players.GetPlayers(player).PlayerType == PlayerType.Human)
            {
                if (!Status.Contains(ArmyStatuses.FullyConcealed))
                {
                    return Player == PlayerId.Independent && GetJoinSelection(player) != 0 ? MoveAction.Negotiate : MoveAction.Attack;
                }
            }
            else
            {
                return Player == PlayerId.Independent && GetJoinSelection(player) != 0 ? MoveAction.Negotiate : MoveAction.Attack;
            }
        }
        else
        {
            return MoveAction.Combine;
        }

        return MoveAction.Normal;
    }

    // Army.PAS:2306
    public int GetCanJoinSelection(PlayerId? player)
    {
        int result;
        if (PlayerIdExtensions.ToOriginal(player) > 0)
        {
            result = 0;
            for (int i = Units.Count - 1; i >= 0; i--)
            {
                result = (result << 1).TruncateToByte();
                Troop troop = Units[i];
                if (troop.CanJoin(player))
                {
                    result |= 1;
                }
            }

            if (IndexOfTransporter(255) != -1)
            {
                if (result != ValidateSelection(255))
                {
                    return 0;
                }
            }
        }
        else
        {
            return 0;
        }

        return result;
    }

    // Army.PAS:2324
    public int GetJoinSelection(PlayerId? player)
    {
        if (PlayerIdExtensions.ToOriginal(player) > 0)
        {
            bool wantsJoin = false;
            int unitIndex = Units.Count;
            while (!wantsJoin && unitIndex != 0)
            {
                unitIndex -= 1;
                wantsJoin = Units[unitIndex].OfferToJoin(player);
            }
            if (wantsJoin)
            {
                return GetCanJoinSelection(player);
            }
        }

        return 0;
    }

    // Army.PAS:2341
    public int JoinAmount(PlayerId? player, int selection)
    {
        int result = 0;
        for (int i = 0, last = Units.Count - 1; i <= last; i++)
        {
            if ((selection & 1) != 0)
            {
                result += Units[i].JoinAmount(player);
            }

            selection >>>= 1;
        }

        return result;
    }

    // Army.PAS:2353
    public bool IncomingNegotiateRequest(NegotiateRequestEventLog log)
    {
        if (Player == PlayerId.Independent)
        {
            log.SetupJoinArmy(this, log.Player, joinMode: JoinMode.Default);
            log.Object = NegotiateObject.Army;
            log.Text = AbilityRules.TranslateResourceString(GetEngine(), S: s_partyJoinHeaderText);
            return log.Selection != 0;
        }

        return false;
    }

    // Army.PAS:2365
    public bool IncomingNegotiateOffer(NegotiateTokenEvent offer)
    {
        if (offer.Object == NegotiateObject.Army)
        {
            if (offer.Result == NegotiateTokenEvent.NegotiateResult.Accept)
            {
                int selection = GetJoinSelection(offer.Player);
                int joinCount = SelectionCount(selection);
                if (offer.Mode.Contains(NegotiateModes.PrisonerJoin) || JoinAmount(offer.Player, selection) <= offer.Gold)
                {
                    using (BeginUpdate())
                    {
                        offer.Mode |= NegotiateModes.MoveOnAccept;
                        ArmyInfoEventLog log = new(null, holder: CreationHolder());
                        RefCountedInitialization.HandOffAndRelease(log, handOff: () =>
                        {
                            log.ArmyView.Setup(this, selection);
                            log.Selection = 255;
                            log.Description = "";
                            log.Title = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.PartyJoinText);
                            log.Triggers = ExecuteTriggers.User;
                            Hero? hero = Hero(selection, types: HeroTypes.Hero);
                            if (hero is null)
                            {
                                if (joinCount == 1)
                                {
                                    log.Text = AbilityRules.TranslateResourceString(GetEngine(), S: s_oneUnitJoinedText);
                                    string name = GetEngine().StrategicMap.Players.GetPlayers(offer.Player).GetName();
                                    string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_unitJoinedForcesFormat), arguments: [name]);
                                    log.Messages.Text = format;
                                }
                                else
                                {
                                    log.Text = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_unitsJoinedFormat), arguments: [joinCount.ToString(CultureInfo.InvariantCulture)]);
                                    int selectionCount = SelectionCount(selection);
                                    string name = GetEngine().StrategicMap.Players.GetPlayers(offer.Player).GetName();
                                    string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_unitsJoinedForcesFormat), arguments: [selectionCount, name]);
                                    log.Messages.Text = format;
                                }
                            }
                            else
                            {
                                log.Text = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_joinedFormat), arguments: [hero.HeroName]);
                                string name = GetEngine().StrategicMap.Players.GetPlayers(offer.Player).GetName();
                                string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_joinedForcesFormat), arguments: [hero.HeroName, name]);
                                log.Messages.Text = format;
                            }

                            EventLog.DistributeLocationEventLog(log, player: null, checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel), execute: false);
                        });
                        if (ValidateSelection(255) != selection)
                        {
                            MapCoordinateList locations = [];
                            if (offer.ArmyHexSprite is not null)
                            {
                                int hexY = offer.ArmyHexSprite.HexY;
                                int hexX = offer.ArmyHexSprite.HexX;
                                int direction = HexGeometry.DeltaHexToHexNumberFast(Location.X, Location.Y, hexX, hexY);
                                if (direction is > 0 and <= 6)
                                {
                                    _ = locations.AddMapCoordinate(checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel));
                                    int side = direction + 1;
                                    if (side > 6)
                                    {
                                        side = 1;
                                    }

                                    // { Original sign extends the wrapped byte coordinates here. }
                                    int x = default;
                                    int y = default;
                                    HexGeometry.CenterHexNumberToHex(offer.Location.X, offer.Location.Y, hexNumber: side, ref x, ref y);
                                    _ = locations.AddMapCoordinate(x.TruncateToSByte(), y.TruncateToSByte(), Location.MapLevel);
                                    side = direction - 1;
                                    if (side == 0)
                                    {
                                        side = 6;
                                    }

                                    HexGeometry.CenterHexNumberToHex(offer.Location.X, offer.Location.Y, hexNumber: side, ref x, ref y);
                                    _ = locations.AddMapCoordinate(x.TruncateToSByte(), y.TruncateToSByte(), Location.MapLevel);
                                }
                            }

                            int locationIndex = 0;
                            int unitIndex = Units.Count;
                            while (unitIndex != 0)
                            {
                                unitIndex -= 1;
                                if ((selection & (1 << unitIndex)) != 0)
                                {
                                    bool isPlaced = false;
                                    while (!isPlaced && locationIndex < locations.Count)
                                    {
                                        MapCoordinate locationForLevel = locations[locationIndex];
                                        MapCoordinate locationForY = locations[locationIndex];
                                        MapCoordinate locationForX = locations[locationIndex];
                                        isPlaced = Units.GetUnit(unitIndex).Place(locationForX.X, locationForY.Y, L: locationForLevel.MapLevel, offer.Player, mode: UnitPlaceModes.None) is not null;
                                        if (!isPlaced)
                                        {
                                            locationIndex += 1;
                                        }
                                    }

                                    if (!isPlaced)
                                    {
                                        _ = Units.GetUnit(unitIndex).Place(Location.X, Location.Y, L: Location.MapLevel, offer.Player, mode: UnitPlaceModes.ScanArea);
                                    }
                                }
                            }

                            locations.Dispose();
                        }
                        else
                        {
                            SetPlayer(offer.Player);
                        }
                    }
                    offer.Accept();
                }
                else
                {
                    offer.Mode = NegotiateModes.AttackOnReject;
                    offer.Reject();
                }
            }
            else
            {
                if (offer.Result == NegotiateTokenEvent.NegotiateResult.Reject && !offer.Mode.Contains(NegotiateModes.PrisonerJoin))
                {
                    offer.Reject();
                }
            }

            return true;
        }
        else
        {
            return false;
        }
    }

    // Army.PAS:2468
    public void TriggerFireDamage()
    {
        RandSeed = GetEngine().StrategicMap.Random(16777215);
        ArmyEventLog log = RefCountedInitialization.Run(
            () => new ArmyEventLog(null, holder: CreationHolder()),
            initialize: built =>
            {
                built.ArmyText = AbilityRules.TranslateResourceString(GetEngine(), S: s_fireDamageText);
                // The original asks the hex for its army. While this one crosses the hex of an ally, that can be the
                // other one (deviations.md section 220).
                built.Player = Player;
            });
        RefCountedInitialization.HandOffAndRelease(log, handOff: releaseLog =>
        {
            string fireDamage = AbilityRules.TranslateResourceString(GetEngine(), S: s_fireDamageText);
            _ = log.ArmyMessages.Add(fireDamage);
            log.ArmyIcon = 0;
            log.ArmyView.Setup(this, selection: 255);
            using (BeginUpdate())
            {
                bool isDamaged = false;
                for (int i = 0, last = Units.Count - 1; i <= last; i++)
                {
                    Troop troop = Units.GetUnit(i);
                    if (!troop.GetImmunityTypes().Contains(DamageTypes.Fire))
                    {
                        int damage = troop.ExecuteDamageRole(4, damage: 4, damageTypes: DamageTypes.Fire);
                        if (damage > troop.GetHitPoints())
                        {
                            damage = troop.GetHitPoints();
                        }

                        if (damage != 0)
                        {
                            isDamaged = true;
                            troop.SetHitPoints((sbyte)(troop.GetHitPoints() - (sbyte)damage));
                        }

                        log.DamageValues.Add(damage.TruncateToByte());
                        log.DamageTypes.Add(((int)DamageType.Fire).TruncateToByte());
                    }
                    else
                    {
                        log.DamageValues.Add(0);
                        log.DamageTypes.Add(((int)DamageType.NonSpecific).TruncateToByte());
                    }
                }

                log.ValidateGameOver();
                if (isDamaged)
                {
                    EventLog.DistributeLocationEventLog(log, player: null, checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel), execute: true);
                }

                releaseLog();
                Validate();
            }
        });
    }

    // Army.PAS:2508
    public void RetrieveStormDamageInfo(StormType storm, int distance, ref StormDamageInfo info)
    {
        int relation = ((int)AbilityRules.DiplomaticRelation(info.Player, info.IndependentRelation, otherPlayer: Player, otherIndependentRelation: IndependentRelation, engine: GetEngine())).TruncateToByte();
        if (info.FriendlyRelations.Contains(((DiplomaticRelation)relation).ToFlag()) || info.EnemyRelations.Contains(((DiplomaticRelation)relation).ToFlag()))
        {
            int attack;
            int damage;
            switch (storm)
            {
                case StormType.Ice:
                    attack = 7;
                    damage = 5;
                    break;
                case StormType.Lightning:
                    attack = 8;
                    damage = 7;
                    break;
                case StormType.Death:
                    attack = 7;
                    damage = 4;
                    break;
                case StormType.Holy:
                    attack = 7;
                    damage = 5;
                    break;
                case StormType.Fire:
                    attack = 7;
                    damage = 5;
                    break;
                case StormType.Pestilence:
                    attack = 4;
                    damage = 3;
                    break;
                case StormType.None:
                default:
                    attack = 0;
                    damage = 0;
                    break;
            }

            for (int i = Units.Count - 1; i >= 0; i--)
            {
                Troop troop = Units.GetUnit(i);
                if (troop.Player != PlayerId.Independent || (troop.Group is not null && troop.Group.GroupClass.Behavior != GroupBehavior.Passive))
                {
                    troop.RetrieveDamageInfo(attack.TruncateToSByte(), damage: damage.TruncateToSByte(), damageTypes: StormDamageType[(int)storm].ToFlag(), damageValue: out int damageValue, obtainValue: out int amount);
                    if (info.FriendlyRelations.Contains(((DiplomaticRelation)relation).ToFlag()))
                    {
                        info.FriendlyDamage += amount;
                        // { Original assigns the second return to damage. }
                        info.FriendlyValue += damageValue;
                    }

                    if (info.EnemyRelations.Contains(((DiplomaticRelation)relation).ToFlag()))
                    {
                        info.EnemyDamage += amount;
                        info.EnemyValue += damageValue;
                    }
                }
            }
        }
    }

    // Army.PAS:2538
    public void IncomingStorm(StormType storm, int distance, PlayerId? player)
    {
        RandSeed = GetEngine().StrategicMap.Random(16777215);
        ArmyEventLog log = RefCountedInitialization.Run(
            () => new ArmyEventLog(null, holder: CreationHolder()),
            initialize: built =>
            {
                built.ArmyText = AbilityRules.TranslateResourceString(GetEngine(), S: GameTables.StormTypeTexts[(int)storm]);
                built.Player = player;
            });
        RefCountedInitialization.HandOffAndRelease(log, handOff: releaseLog =>
        {
            // { Original appends the storm message. }
            string stormType = AbilityRules.TranslateResourceString(GetEngine(), S: GameTables.StormTypeTexts[(int)storm]);
            _ = log.ArmyMessages.Add(stormType);
            log.ArmyIcon = 2;
            log.ArmyView.Setup(this, selection: 255);
            using (BeginUpdate())
            {
                bool isDamaged = false;
                for (int i = 0, last = Units.Count - 1; i <= last; i++)
                {
                    int damage = Units[i].ExecuteStormDamage(storm, distance);
                    if (damage != 0)
                    {
                        isDamaged = true;
                    }

                    log.DamageValues.Add(damage.TruncateToByte());
                    log.DamageTypes.Add(((int)StormDamageType[(int)storm]).TruncateToByte());
                }

                if (isDamaged)
                {
                    log.ValidateGameOver();
                    EventLog.DistributeLocationEventLog(log, Player, checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel), execute: true);
                }

                releaseLog();
                Validate();
            }
        });
    }

    // Army.PAS:2567
    public void UpdateAITarget(in AITargetInfo info, ref AITargetData data)
    {
        switch (info.Mode)
        {
            case AITargetMode.Attack:
            case AITargetMode.Raid:
            case AITargetMode.AttackArmies:
                if (!GetUnitsConcealedForPlayer(255, info.Player) && info.Player != Player)
                {
                    if (PlayerIdExtensions.ToOriginal(Player) > 0)
                    {
                        data.Priority = AbilityRules.ValidAttackRelation(info.Player, info.IndependentRelation, targetPlayer: Player, targetRace: IndependentRelation, engine: GetEngine()) || info.Mode == AITargetMode.Raid
                            ? info.Player != PlayerId.Independent && Leader(255) is not null
                                ? 300
                                : info.Player != PlayerId.Independent && Hero(255, types: HeroTypes.Hero) is not null ? 100 : 50
                            : 0;
                    }
                    else
                    {
                        if (Player == PlayerId.Independent)
                        {
                            int selection = GetJoinSelection(info.Player);
                            if (selection != 0)
                            {
                                int joinAmount = JoinAmount(info.Player, selection);
                                data.Cost = joinAmount;
                                data.TargetType = AITargetType.Negotiate;
                            }
                            else
                            {
                                if (AbilityRules.ValidAttackRelation(info.Player, info.IndependentRelation, targetPlayer: Player, targetRace: IndependentRelation, engine: GetEngine()))
                                {
                                    data.Priority = 50;
                                }
                            }
                        }
                    }
                }

                break;
            case AITargetMode.GuardArea:
                data.Priority = !GetUnitsConcealedForPlayer(255, info.Player) && info.Player != Player ? 50 : 0;

                break;
            case AITargetMode.Hunt:
                data.Priority = 10;
                break;
            case AITargetMode.Recruit:
                if (info.Player == Player && (Player != PlayerId.Independent || AbilityRules.DiplomaticRelation(info.Player, info.IndependentRelation, otherPlayer: Player, otherIndependentRelation: IndependentRelation, engine: GetEngine()) != DiplomaticRelation.War))
                {
                    data.Priority |= 1;
                }

                break;
            case AITargetMode.Produce:
            case AITargetMode.Fortify:
            case AITargetMode.Defend:
            default:
                break;
        }
    }

    // Army.PAS:2605
    public int AIMovePriority()
    {
        int result = 0;
        if (Leader(255) is not null)
        {
            result += 50_000;
        }

        if (Hero(255, types: HeroTypes.Hero | HeroTypes.HeroLeader) is not null)
        {
            result += 10_000;
        }

        result += ObtainValue(255);
        return result;
    }

    // Army.PAS:2613
    public void ResetMoveDone()
    {
        foreach (Troop troop in Units.Reverse())
        {
            troop.UnitStatus &= ~UnitStatuses.MoveDone;
        }
    }

    // Army.PAS:2623
    public bool CanCombine(Army army, int selection)
    {
        selection = army.ValidateSelection(selection);
        int unitCount = 0;
        int temporary = selection;
        while (temporary != 0)
        {
            if ((temporary & 1) != 0)
            {
                unitCount += 1;
            }

            temporary >>>= 1;
        }

        Troop? ownTransporter = Transporter(255);
        int maxCount = ownTransporter is not null ? ownTransporter.GetTransportCapacity() + 1 : 8;

        unitCount += Units.Count;
        if (unitCount <= maxCount)
        {
            Troop? otherTransporter = army.Transporter(selection);
            return otherTransporter is null || (unitCount <= otherTransporter.GetTransportCapacity() + 1 && ownTransporter is null);
        }
        else
        {
            return false;
        }
    }

    // Army.PAS:1251
    public virtual bool GetUnitConcealedForPlayer(int index, PlayerId? player)
    {
        if (player == Player || player is null || Location.X == -1)
        {
            return false;
        }

        MapField field = GetEngine().StrategicMap.MapContainer.GetField(checked((sbyte)Location.X), checked((sbyte)Location.Y), checked((sbyte)Location.MapLevel));
        return Units.GetUnit(index).ConcealedOnMapField(field) && GetConcealedForPlayer(player);
    }

    internal static ReadOnlySpan<DamageType> StormDamageType => [
        DamageType.NonSpecific,
        DamageType.Fire,
        DamageType.Death,
        DamageType.Holy,
        DamageType.Cold,
        DamageType.Lightning,
        DamageType.Poison
    ];

    private static readonly string s_unitsDrownText = "Units Drowned";
    private static readonly string s_unitsBurnedText = "Units Burned";
    private static readonly string s_unitsCrushedText = "Units Crushed";
    private static readonly string s_desertionText = "Desertion";
    private static readonly string s_leaderOfPartyStepsForwardText = "The leader of the party steps forward";
    private static readonly string s_oneUnitDesertedText = "1 unit deserted";
    private static readonly string s_unitsDesertedFormat = "%s units deserted";
    private static readonly string s_desertUnitNoUpkeepText = "This one abandons you, refusing a voucher for pay.";
    private static readonly string s_desertUnitsNoUpkeepText = "Without sufficient funds for support, these troops desert you.";
    private static readonly string s_desertUnitLowMoraleText = "With no common cause, this one deserts you.";
    private static readonly string s_desertUnitsLowMoraleText = "No longer sharing your cause, these desert you.";
    private static readonly string s_desertUnitLowMoraleSplitText = "Lacking faith, this one abandons your ranks";
    private static readonly string s_desertUnitsLowMoraleSplitText = "Troubled and weary, these abandon your ranks.";
    private static readonly string s_partyJoinHeaderText = "The leader of the party steps forward:";
    private static readonly string s_oneUnitJoinedText = "1 unit joined";
    private static readonly string s_unitJoinedForcesFormat = "A unit joined the forces of %s";
    private static readonly string s_unitsJoinedFormat = "%s units joined";
    private static readonly string s_unitsJoinedForcesFormat = "%d units joined the forces of %s";
    private static readonly string s_joinedFormat = "%s joined";
    private static readonly string s_joinedForcesFormat = "%0:s joined the forces of %1:s";
    private static readonly string s_fireDamageText = "Fire Damage";

    public enum PartyStatus : byte
    {
        Unruly = 0, Unrest = 1, Stable = 2, Content = 3, Cheerful = 4
    }

    Troop IReadOnlyList<Troop>.this[int index] => Units[index];
}
