// Translated from AoWE.pas.
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Aow.Engine;
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.AI;
using Aow.Game.AI.Groups;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw.Images;
using Aow.Game.Events;
using Aow.Game.Host;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiAssert;
using static Aow.Rtl.DelphiRandom;
using static Aow.Rtl.DelphiRounding;
using static Aow.Rtl.DelphiStrings;

namespace Aow.Game.Session;

// update count, events, structures, victory locations, armies, messages, legacy relations,
// diplomacy, game over, player status, busy count, morale, leader setup, statistics, income
// sources, known structures, heroes, groups, AI control, budget, diplomatic actions, attack
// players, seen days, PBEM, emerging hero, participating, initial gold, base income, hero join
// days, upkeep. end turn, view, password, turn number, base hero level, emerging hero ID,
// emerge day, highest hero level, settings/description
public sealed class Player : EngineObject, IOwned<PlayerCollection>, IOwnedSink<PlayerCollection>, IEngineAttachment, ITurnCycle, IMapValidation, IPlayerListObserver
{
    // The list that holds the player. AcceptsOwner admits only that list, so the cast never fails.
    public new PlayerCollection Owner => GetOwner<PlayerCollection>();

    protected sealed override bool AcceptsOwner(CustomNode owner) => owner is PlayerCollection;

    void IOwnedSink<PlayerCollection>.SetOwner(PlayerCollection owner) => SetOwner(owner);

    public new const int ClassId = 131_104;

    // Player.PAS:261
    public Player(CustomNode? owner) : base(owner)
    {
        Structures = new PlayerStructureList(null)
        {
            Holder = CreationHolder(),
            Player = this
        };
        _armies = new ArmyList(null) { Holder = CreationHolder() };
        AIControl = new AIPlayerControl(null)
        {
            Holder = CreationHolder(),
            Player = this
        };
        AIBudget = new AIBudgetManager(null)
        {
            Holder = CreationHolder(),
            Player = this
        };
        AIGroups = new AIGroupList(null) { Holder = CreationHolder() };
        MagicControl = new PlayerMagicControl(null)
        {
            Holder = CreationHolder(),
            Player = this
        };
        Statistics = new PlayerStatistics(null) { Holder = CreationHolder() };
        _armies.Player = this;
        _armies.Changed += ArmiesChanged;
        Heroes = new HeroList(null) { Holder = CreationHolder() };
        InitialGold = 250;
        BaseIncome = 0;
        PlayerIndex = null;
        Participating = false;
        EventLogbook = new EventLogbook(null) { Holder = CreationHolder() };
        EventLogbook.Changed += (sender, _) => LogbookChangedEvent(sender);
        DiplomaticRelations = new PlayerDiplomaticRelations(null)
        {
            Holder = CreationHolder(),
            Player = this
        };
        LegacyNewRelations = [];
        ProductionControls = new ProductionControlList();
        _incomeSources = new IncomeSourceList(null) { Holder = CreationHolder() };
        LeaderSetup = new Leader(null) { Holder = CreationHolder() };
        Status = PlayerStatus.Idle;
        GameOverStatus = GameOverStatus.None;
        FirstDaySeen = [];
        _lastDaySeen = [];
        _victoryLocations = new PlayerStructureList(null) { Holder = CreationHolder() };
        KnownStructures = new PlayerStructureList(null) { Holder = CreationHolder() };
        _messages = [];
        DiplomaticActions = new DiplomaticActionList(null) { Holder = CreationHolder() };
        AIValidAttackPlayers = [];
        PbemSettings = new PbemPlayerSettings(null) { Holder = CreationHolder() };
        LegacyRelations = [];
        HeroEmerging = false;
        BaseHeroJoinDay = -1;
        HeroJoinDay = -1;
        PlayerRace = -1;
        {
            View = View with { X = -1 };
            View = View with { Y = -1 };
        }
    }

    private int _updateCount;

    public event EventHandler? GemsChanged;

    public event EventHandler? IncomeChanged;

    public event EventHandler? UpkeepChanged;

    public event EventHandler? LogbookChanged;

    public PlayerStructureList Structures { get; }

    // The stored orders of a load. ApplyStoredLoad writes them after activation.
    private int[]? _pendingStructureOrder;
    private int[]? _pendingGroupOrder;
    private int[]? _pendingHeroesOrder;
    private int[]? _pendingArmyOrder;

    private readonly PlayerStructureList _victoryLocations;

    public ProductionControlList ProductionControls { get; }

    private readonly ArmyList _armies;

    /// <summary>The armies registered with this player, in the list's child slots.</summary>
    public ArmyCollection Armies => new(_armies);
    public bool SingleProcessCycle { get; private set; }

    public MapCoordinate View { get; set; }

    private string _password = "";
    private DelphiStringList _messages;

    /// <summary>
    /// The relations of an old save, by player index, read on load only and never saved. A player
    /// past the items is Unknown. The stored default is not kept: nothing reads it.
    /// </summary>
    public List<byte> LegacyRelations { get; }

    /// <summary>
    /// The relations of an old save that <see cref="PlayerDiplomaticRelations"/> takes over after
    /// the load, read on load only and never saved. The load resets the default to Unknown, so the
    /// stored default is not kept.
    /// </summary>
    public List<byte> LegacyNewRelations { get; }

    public PlayerDiplomaticRelations DiplomaticRelations { get; }

    public GameOverStatus GameOverStatus { get; private set; }
    public PlayerStatus Status { get; set; }

    private int _busyCount;

    public string Name { get; set; } = "";

    public int MoraleValue { get; set; }

    public PlayerMagicControl MagicControl { get; }
    public Leader LeaderSetup { get; }

    public int Day { get; set; }

    public PlayerStatistics Statistics { get; }

    private readonly IncomeSourceList _incomeSources;

    public PlayerStructureList KnownStructures { get; }

    public int BaseHeroJoinLevel { get; private set; }

    private int _lastHeroJoinDay;

    public int EmergingHeroId { get; private set; }

    private int _lastHeroEmergeDay;
    private int _highestHeroLevel;

    public HeroList Heroes { get; }
    public AIGroupList AIGroups { get; }
    public AIPlayerControl AIControl { get; }
    public AIBudgetManager AIBudget { get; }

    // The constructor sets the two members below. Only a disposed player has none, and a reader that asks for
    // that state reads the nullable twin.
    [AllowNull]
    public DiplomaticActionList DiplomaticActions { get => field!; private set; }
    public DiplomaticActionList? DiplomaticActionsOrNull => DiplomaticActions;
    [AllowNull]
    public BitList AIValidAttackPlayers { get => field!; private set; }
    public BitList? AIValidAttackPlayersOrNull => AIValidAttackPlayers;

    /// <summary>The day each player was first seen, by player index. A player not yet seen is -1.</summary>
    public List<int> FirstDaySeen { get; }

    /// <summary>
    /// The stored default of <see cref="FirstDaySeen"/>, -1 from the constructor. A negative index
    /// reads it, and a growing write fills the gap with it.
    /// </summary>
    public int FirstDaySeenDefault { get; set; } = -1;

    private readonly List<int> _lastDaySeen;

    /// <summary>
    /// The stored default of the last-day list, -1 from the constructor. A negative index reads it,
    /// and a growing write fills the gap with it.
    /// </summary>
    public int LastDaySeenDefault { get; set; } = -1;

    // The constructor sets it. Only a disposed player has none, and a reader that asks for that state reads
    // the nullable twin.
    [AllowNull]
    public PbemPlayerSettings PbemSettings { get => field!; private set; }
    public PbemPlayerSettings? PbemSettingsOrNull => PbemSettings;

    public bool HeroEmerging { get; set; }
    public sbyte PlayerRace { get; set; }
    public PlayerId? PlayerIndex { get; set; } = PlayerId.Independent;
    public PlayerType PlayerType { get; set; }

    public override string ToString() => Describe(() => string.Create(CultureInfo.InvariantCulture, handler: $"Player {(string.IsNullOrEmpty(Name) ? "<no name>" : Name)} idx={PlayerIdExtensions.ToOriginal(PlayerIndex)} {PlayerType}"));

    public PlayerBehavior Behavior { get; set; }
    public bool Participating { get; private set; }
    public int InitialGold { get; set; }
    public int BaseIncome { get; private set; }
    public int BaseHeroJoinDay { get; set; }

    public int HeroJoinDay { get; set; }

    public string Settings { get; set; } = "";

    private string _description = "";

    public int Gems { get; private set; }

    public int ArmyUpkeep { get; private set; }

    private int _magicUpkeep;

    public int Income { get; private set; }

    public Leader? Leader { get; set; }

    public EventLogbook EventLogbook { get; }

    // Player.PAS:315
    public override void Dispose()
    {
        try
        {
            IncomeChanged = null;
            GemsChanged = null;
            UpkeepChanged = null;
            try
            {
                StrategicMap? strategicMap = FindEngine()?.StrategicMapOrNull;
                if (strategicMap is not null && strategicMap.Status.Contains(HexSpriteMapStatuses.Destroying))
                {
                    Assert(_victoryLocations.Count == 0, message: "Victory Locations not correctly cleared (TPlayer)", file: "Player.PAS", line: 326);
                    Assert(Structures.Count == 0, message: "Registered Player Structures not correctly cleared (TPlayer)", file: "Player.PAS", line: 327);
                    Assert(Armies.Count == 0, message: "Registered Player Armies not correctly cleared (TPlayer)", file: "Player.PAS", line: 328);
                }
                else
                {
                    PlayerStructureList structures = Structures;
                    for (int i = structures.Count - 1; i >= 0; i--)
                    {
                        Structures.GetStructure(i).SetPlayer(PlayerId.Independent);
                    }

                    ArmyCollection armies = Armies;
                    for (int i = armies.Count - 1; i >= 0; i--)
                    {
                        Armies.GetArmy(i).SetPlayer(PlayerId.Independent);
                    }
                }
            }
            catch (Exception error)
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            }
            // Nothing reads the messages of a disposed player.
            _messages = null!;
            try
            {
                DiplomaticActionsOrNull?.Dispose();
            }
            catch (Exception error)
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            }

            DiplomaticActions = null;
            AIValidAttackPlayers = null;
            try
            {
                LogbookChanged = null;
                EventLogbook.Dispose();
                LogbookChanged = null;
            }
            catch (Exception error)
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            }

            try
            {
                DiplomaticRelations.Dispose();
            }
            catch (Exception error)
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            }

            try
            {
                AIControl.Dispose();
            }
            catch (Exception error)
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            }

            try
            {
                Statistics.Dispose();
            }
            catch (Exception error)
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            }

            try
            {
                MagicControl.Dispose();
            }
            catch (Exception error)
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            }

            try
            {
                LeaderSetup.Dispose();
            }
            catch (Exception error)
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            }

            try
            {
                Heroes.Dispose();
            }
            catch (Exception error)
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            }

            try
            {
                _armies.Dispose();
                AIGroups.Dispose();
                AIBudget.Dispose();
                Structures.Dispose();
                _victoryLocations.Dispose();
                _incomeSources.Dispose();
                KnownStructures.Dispose();
            }
            catch (Exception error)
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            }

            try
            {
                base.Dispose();
            }
            catch (Exception error)
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            }

            try
            {
                PbemSettingsOrNull?.Dispose();
            }
            catch (Exception error)
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            }

            PbemSettings = null;
            IncomeChanged = null;
            GemsChanged = null;
            UpkeepChanged = null;
        }
        catch (Exception error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
        }
    }

    // Player.PAS:1023
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        // The translate stream's mode is read and text only. The original ReadWrite leaves out the
        // settings there, visits and registers the leader, keeps the view, visits the leader setup
        // and does the work of the read branch.
        bool isTranslating = persister.Translating();
        PlayerRace = persister.Narrow<sbyte>("PlayerRace", persister.UnsignedByte(name: "PlayerRace", value: PlayerRace));
        PlayerType = persister.Enum("PlayerType", value: PlayerType);
        Participating = persister.Boolean("Participating", value: Participating);
        InitialGold = persister.Int32("InitialGold", value: InitialGold);
        BaseIncome = persister.Int32("BaseIncome", value: BaseIncome);
        Status = persister.Enum("Status", value: Status);
        if (!isTranslating)
        {
            Settings = persister.String("Settings", value: Settings);
        }

        _description = persister.String("Description", value: _description);
        Gems = persister.Int32("Gems", value: Gems);
        PlayerIndex = persister.OptionalPlayer(name: "PlayerIndex", value: PlayerIndex, width: IdWidth.UnsignedByte, fallback: 0);
        if ((GetEngine().Status & (HexSpriteEngineStatuses.LoadingHsm | HexSpriteEngineStatuses.SavingHsm)) != HexSpriteEngineStatuses.None || isTranslating)
        {
            if (persister.Loading || isTranslating)
            {
                Leader = persister.Created("Leader", objectValue: Leader);
                if (Leader is not null && !persister.Preview)
                {
                    Leader.Player = PlayerIndex;
                    _ = GetEngine().StrategicMap.HeroControl.RegisterHero(Leader);
                }
            }
        }
        else
        {
            persister.Skip("Leader");
        }

        if (!persister.Loading && !isTranslating)
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            if (strategicMap.SeatedPlayer == PlayerIndex && strategicMap.ConnectionType != PlayerConnectionType.Network)
            {
                strategicMap.GetViewCenter(out int x, out int y, out int mapLevel);
                View = new MapCoordinate(x, y, mapLevel);
                View = persister.Coordinate(name: "View", value: View, width: CoordinateWidth.Byte);
            }
        }
        else
        {
            View = persister.Coordinate(name: "View", value: View, width: CoordinateWidth.Byte);
        }

        if (!persister.Preview)
        {
            persister.Object("EventLogbook", objectValue: EventLogbook);
        }
        else
        {
            persister.Skip("EventLogbook");
        }

        _password = persister.String("Password", value: _password);
        GameOverStatus = persister.Enum("GameOverStatus", value: GameOverStatus);
        if (persister.Loading)
        {
            _ = persister.ByteList(name: "LegacyNewRelations", list: LegacyNewRelations, defaultValue: (byte)DiplomaticRelation.Unknown);
        }

        MoraleValue = persister.UnsignedByte(name: "MoraleValue", value: MoraleValue);
        persister.Object("AIControl", objectValue: AIControl);
        Behavior = persister.Enum("Behavior", value: Behavior);
        if (PlayerIndex != PlayerId.Independent)
        {
            if (!persister.Loading && !isTranslating && GetEngine().StrategicMap.Status.Contains(HexSpriteMapStatuses.Editting) && Leader is not null)
            {
                persister.Object("LeaderSetup", objectValue: Leader);
            }
            else
            {
                persister.Object("LeaderSetup", objectValue: LeaderSetup);
            }
        }
        else
        {
            persister.Skip("LeaderSetup");
        }

        persister.Object("MagicControl", objectValue: MagicControl);
        FirstDaySeenDefault = persister.Int32List(name: "FirstDaySeen", list: FirstDaySeen, defaultValue: FirstDaySeenDefault);
        LastDaySeenDefault = persister.Int32List(name: "LastDaySeen", list: _lastDaySeen, defaultValue: LastDaySeenDefault);
        Day = persister.Int32("Day", value: Day);
        persister.Object("Statistics", objectValue: Statistics);
        BaseHeroJoinLevel = persister.Int32("BaseHeroJoinLevel", value: BaseHeroJoinLevel);
        _lastHeroJoinDay = persister.Int32("LastHeroJoinDay", value: _lastHeroJoinDay);
        _lastHeroEmergeDay = persister.Int32("LastHeroEmergeDay", value: _lastHeroEmergeDay);
        _highestHeroLevel = persister.Int32("HighestHeroLevel", value: _highestHeroLevel);
        if (persister.Loading || isTranslating)
        {
            SetRace(PlayerRace);
            EventLogbook.Player = PlayerIndex;
        }

        persister.Lines(name: "Messages", lines: _messages);
        if (persister.Loading)
        {
            _ = persister.ByteList(name: "LegacyRelations", list: LegacyRelations, defaultValue: (byte)DiplomaticRelation.Unknown);
        }

        EmergingHeroId = persister.Int32("EmergingHeroId", value: EmergingHeroId);
        persister.Object("AIBudget", objectValue: AIBudget);
        persister.Object("DiplomaticActions", objectValue: DiplomaticActions);
        BitListImage? attackPlayers = persister.BitList(name: "AIValidAttackPlayers", list: AIValidAttackPlayers);
        persister.Object("PbemSettings", objectValue: PbemSettings);
        HeroEmerging = persister.Boolean("HeroEmerging", value: HeroEmerging);
        if (persister.Loading || isTranslating || GetEngine().StrategicMap.ConnectionType != PlayerConnectionType.Network)
        {
            BaseHeroJoinDay = persister.Int32("BaseHeroJoinDay", value: BaseHeroJoinDay);
        }

        persister.Object("DiplomaticRelations", objectValue: DiplomaticRelations);
        // The stream load of the list reads the start of the data stored after it, the members
        // from PbemSettings on, into the bits past a stored count that does not fill 32 bits. The
        // port fixes that bug, and only a load that emulates it rebuilds those bytes (deviations.md).
        if (attackPlayers != null)
        {
            persister.BitListOverRead(list: AIValidAttackPlayers, stored: attackPlayers, owner: this, following: tail =>
            {
                tail.Object("PbemSettings", objectValue: PbemSettings);
                _ = tail.Boolean("HeroEmerging", value: HeroEmerging);
                _ = tail.Int32("BaseHeroJoinDay", value: BaseHeroJoinDay);
                tail.Object("DiplomaticRelations", objectValue: DiplomaticRelations);
            });
        }

        int[] structureIds = new int[Structures.GetCount()];
        for (int index = 0; index < structureIds.Length; index++)
        {
            structureIds[index] = Structures[index].StructureId;
        }

        _pendingStructureOrder = persister.PortIdList("StructureOrder", liveIds: structureIds);
        _pendingGroupOrder = persister.PortIdList("GroupOrder", liveIds: GroupIds());
        // HeroesOrder is membership. An empty list is stored, so a later load can tell it from an absent member.
        _pendingHeroesOrder = persister.PortIdList("HeroesOrder", liveIds: HeroIds(), storeEmpty: true);
        _pendingArmyOrder = persister.PortIdList("ArmyOrder", liveIds: ArmyIds());

        if (PlayerIndex == PlayerId.Independent)
        {
            PlayerType = PlayerType.Independent;
        }
    }

    /// <summary>
    /// Drops heroes a stored hero list does not name, then moves each stored id list to the front
    /// and lines production controls up with the structures. An absent list leaves that live order.
    /// A stored hero list is membership, and an empty one drops every rebuilt hero.
    /// </summary>
    internal void ApplyStoredLoad()
    {
        DropHeroesTheStoredListOmits();
        MovePending(order: _pendingStructureOrder, count: Structures.GetCount(), idAt: index => Structures[index].StructureId, move: Structures.MoveChild);
        _pendingStructureOrder = null;
        MovePending(order: _pendingGroupOrder, count: AIGroups.Count, idAt: index => AIGroups[index].GroupId, move: AIGroups.MoveChild);
        _pendingGroupOrder = null;
        MovePending(order: _pendingHeroesOrder, count: Heroes.Count, idAt: index => Heroes[index].UnitId, move: Heroes.MoveChild);
        _pendingHeroesOrder = null;
        MovePending(order: _pendingArmyOrder, count: _armies.Count, idAt: index => ArmyKey(_armies[index]), move: _armies.MoveChild);
        _pendingArmyOrder = null;
        RestoreProductionControls();
        MagicControl.ApplyStoredLoad();
    }

    // Hero.Activate registers a hero whose player and owner are both set. An emerged hero who has
    // not joined has that shape and is still absent from Player.Heroes. The stored list is the
    // membership play held. The power source is unregistered with the hero.
    private void DropHeroesTheStoredListOmits()
    {
        int[]? stored = _pendingHeroesOrder;
        if (stored is null)
        {
            return;
        }

        for (int index = Heroes.Count - 1; index >= 0; index--)
        {
            Hero hero = Heroes[index];
            if (StoredListNames(stored, unitId: hero.UnitId))
            {
                continue;
            }

            _ = MagicControl.UnregisterPowerSource(hero.PowerSource);
            _ = Heroes.RemoveChild(hero);
        }
    }

    private static bool StoredListNames(int[] stored, int unitId)
    {
        for (int index = 0; index < stored.Length; index++)
        {
            if (stored[index] == unitId)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Stages stored orders for a reorder test. A null argument leaves that pending list.</summary>
    internal void StageStoredLoad(int[]? structureOrder = null, int[]? groupOrder = null, int[]? heroesOrder = null, int[]? armyOrder = null)
    {
        if (structureOrder is not null)
        {
            _pendingStructureOrder = structureOrder;
        }

        if (groupOrder is not null)
        {
            _pendingGroupOrder = groupOrder;
        }

        if (heroesOrder is not null)
        {
            _pendingHeroesOrder = heroesOrder;
        }

        if (armyOrder is not null)
        {
            _pendingArmyOrder = armyOrder;
        }
    }

    private static void MovePending(int[]? order, int count, Func<int, int> idAt, Action<int, int> move)
    {
        if (order is null)
        {
            return;
        }

        StoredOrder.MoveToFront(count: count, idAt: idAt, move: move, storedIds: order);
    }

    internal int[] GroupIds()
    {
        int[] ids = new int[AIGroups.Count];
        for (int index = 0; index < ids.Length; index++)
        {
            ids[index] = AIGroups[index].GroupId;
        }

        return ids;
    }

    private int[] HeroIds()
    {
        int[] ids = new int[Heroes.Count];
        for (int index = 0; index < ids.Length; index++)
        {
            ids[index] = Heroes[index].UnitId;
        }

        return ids;
    }

    internal int[] ArmyIds()
    {
        int[] ids = new int[_armies.Count];
        for (int index = 0; index < ids.Length; index++)
        {
            ids[index] = ArmyKey(_armies[index]);
        }

        return ids;
    }

    // A unit id when the army has a unit. An empty army uses a negative packed location, which
    // does not collide with a unit id. Two empty armies on one hex share a key.
    private static int ArmyKey(Army army)
    {
        if (army.Units.Count > 0)
        {
            return army.Units[0].UnitId;
        }

        MapCoordinate location = army.Location;
        return unchecked((int)0x8000_0000)
            | ((location.X & 0xFF) << 16)
            | ((location.Y & 0xFF) << 8)
            | (location.MapLevel & 0xFF);
    }

    // Play appends a structure and its control in the same call. The load walk reverses both,
    // and the stored structure order puts the structures back. The controls follow that order.
    private void RestoreProductionControls()
    {
        int place = 0;
        for (int index = 0; index < Structures.GetCount(); index++)
        {
            ProductionControl? control = ControlOf(Structures[index]);
            if (control is null)
            {
                continue;
            }

            int foundIndex = ProductionControls.IndexOf(control);
            if (foundIndex < 0)
            {
                continue;
            }

            if (foundIndex != place)
            {
                ProductionControls.Move(current: foundIndex, target: place);
            }

            place++;
        }
    }

    private static ProductionControl? ControlOf(PlayerStructure structure)
        => structure switch
        {
            City city => city.Production,
            ProductionPlace place when place.GetMagicSphere() == MagicSphere.None => place.ProductionControl,
            _ => null,
        };

    // Player.PAS:974. The relations come before this player's own handling, the magic control,
    // AI, budget and logbook after it.
    protected internal override void ForEachForward(EngineNotice notice, Action<EngineObject> visit, Action runAfterChildren)
    {
        visit(DiplomaticRelations);
        runAfterChildren();
        visit(MagicControl);
        visit(AIControl);
        visit(AIBudget);
        visit(EventLogbook);
    }

    // Player.PAS:978, 1011
    public void AttachToEngineAfterChildren(GameEngine engine)
    {
        if (GetEngine().StrategicMap.Day == 0)
        {
            FirstDaySeen.Clear();
            _lastDaySeen.Clear();
        }

        if (GetEngine().StrategicMap.Day == 0)
        {
            View = new MapCoordinate(-1, -1, -1);
        }
    }

    // Player.PAS:983
    public void PlayersChangedAfterChildren() => ValidateLeader();

    // Player.PAS:984
    public void StartDayAfterChildren()
    {
        try
        {
            UpdateLogbook();
            StrategicMap strategicMap = GetEngine().StrategicMap;
            if (strategicMap.Day == 1)
            {
                View = View with { X = -1 };
                if (strategicMap.GameType != GameType.Campaign && !strategicMap.FixedLeaders && Leader is not null)
                {
                    Leader.Owner = null;
                    _ = MagicControl.UnregisterPowerSource(Leader.PowerSource);
                    // HeroList admits a Hero only, so the original call passes the player and drops nothing.
                    // The port passes the leader. A reload already lacks that leader (deviations.md).
                    _ = Heroes.RemoveChild(GateSwitches.EmulateOriginalBugs ? this : Leader);
                }

                UpdateAlliedPlayersSeen();
                SetupAIValidAttackPlayers();
            }
        }
        catch (Exception error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
        }
    }

    // Player.PAS:1002
    public void ValidateMapAfterChildren(MapValidationReport report)
    {
        if (!Validate(report.Messages))
        {
            report.Fail();
        }
    }

    // Player.PAS:1005
    public void StartTurnAfterChildren(PlayerId? player)
    {
        if (PlayerIdExtensions.ToOriginal(player) == PlayerIdExtensions.ToOriginal(PlayerIndex))
        {
            UpdateAlliedPlayersSeen();
        }
    }

    // Player.PAS:1006
    public void CompleteTurnStartAfterChildren(PlayerId? player)
    {
        if (PlayerIdExtensions.ToOriginal(player) == PlayerIdExtensions.ToOriginal(PlayerIndex))
        {
            UpdateTurnInfo();
            if (PlayerIndex != PlayerId.Independent)
            {
                UpdateHeroJoin();
            }
        }
    }

    // Player.PAS:394
    public bool GetBusy()
    {
        bool result = _busyCount != 0 || !GetEngine().StrategicMap.TokenManager.PlayerReady(PlayerIndex);
        result = result || (GetEngine().StrategicMap.Combat is null && GetEngine().StrategicMap.PlayMode == PlayMode.Turn && GetEngine().StrategicMap.CurrentPlayer != PlayerIndex);
        // The first read of the battle tests it, and nothing runs between the reads.
        result = result || (GetEngine().StrategicMap.Combat is not null && GetEngine().StrategicMap.Combat!.CombatData.Players.GetPlayers((sbyte)GetEngine().StrategicMap.Combat!.CombatData.CurrentPlayer).Player != PlayerIdExtensions.ToOriginal(PlayerIndex));
        result = result || GameOverStatus != GameOverStatus.None || !GetLocal();
        return result || (PlayerType == PlayerType.Human && GetEngine().StrategicMap.TurnTimerEnabled && GetEngine().StrategicMap.TurnTimeLeft <= 0);
    }

    // Player.PAS:406
    public int Superiority
    {
        get
        {
            if (Statistics.TurnInfo.Count != 0)
            {
                int count = Statistics.TurnInfo.Count;
                return Statistics.TurnInfo.GetTurnInfo(count - 1).Superiority;
            }
            else
            {
                return 0;
            }
        }
    }

    // Player.PAS:412
    public int GetUnitCount() => Armies.Sum(static army => army.Units.Count);

    // Player.PAS:420
    public void SetPlayerIndex(PlayerId? playerIndex)
    {
        PlayerIndex = playerIndex;
        EventLogbook.Player = playerIndex;
    }

    // Player.PAS:425
    public void SetGameOverStatus(GameOverStatus status)
    {
        HeadlessHooks.BeforeSetGameOverStatus?.Invoke(this, status);
        if (status != GameOverStatus && GameOverStatus == GameOverStatus.None)
        {
            GameOverStatus = status;
            GetEngine().StrategicMap.AIExecutor.DeactivatePlayer(PlayerIndex);
            StrategicMap strategicMap = GetEngine().StrategicMap;
            if (strategicMap.GameType == GameType.Campaign && PlayerType == PlayerType.Human)
            {
                Campaign? campaign;
                if (GameOverStatus == GameOverStatus.Lost)
                {
                    strategicMap.GameResult = StrategicMapGameResult.Failed;
                    campaign = GetEngine().Campaign;
                    campaign?.RestartScenario();
                }
                else
                {
                    if (GameOverStatus == GameOverStatus.Won)
                    {
                        strategicMap.GameResult = StrategicMapGameResult.Succeeded;
                        campaign = GetEngine().Campaign;
                        campaign?.FinishScenario();
                    }
                }
            }

            if (GameOverStatus == GameOverStatus.Lost)
            {
                using (BeginUpdate())
                {
                    MagicControl.RemoveEnchantments();
                    PlayerStructureList structures = Structures;
                    for (int i = structures.Count - 1; i >= 0; i--)
                    {
                        Structures.GetStructure(i).SetPlayer(PlayerId.Independent);
                    }

                    ArmyCollection armies = Armies;
                    for (int i = armies.Count - 1; i >= 0; i--)
                    {
                        Armies.GetArmy(i).SetPlayer(PlayerId.Independent);
                    }

                    MagicControl.SetMana(0);
                    Gems = 0;
                }
                GetEngine().StrategicMap.Players.Update();
            }

            GameOverEventLog eventLog = RefCountedInitialization.Run(
                () => new GameOverEventLog(null, holder: CreationHolder()),
                initialize: built =>
                {
                    built.Player = PlayerIndex;
                    if (status == GameOverStatus.Lost)
                    {
                        string raceNamesPlural = AbilityRules.TranslateResourceString(GetEngine(), S: GameTables.RaceNamesPluralTexts[PlayerRace]);
                        string name = GetName();
                        string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_gameOverDefeatMessageFormat), arguments: [GetEngine().StrategicMap.Day.ToString(CultureInfo.InvariantCulture), raceNamesPlural, name]);
                        built.Message.Text = format;
                    }
                    else
                    {
                        string raceNamesPluralText = AbilityRules.TranslateResourceString(GetEngine(), S: GameTables.RaceNamesPluralTexts[PlayerRace]);
                        string name = GetName();
                        string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_gameOverVictoryMessageFormat), arguments: [GetEngine().StrategicMap.Day.ToString(CultureInfo.InvariantCulture), raceNamesPluralText, name]);
                        built.Message.Text = format;
                    }
                });
            RefCountedInitialization.HandOffAndRelease(eventLog, handOff: () => GetEngine().StrategicMap.ExecuteGameOverEvent(eventLog));
            if (GameOverStatus == GameOverStatus.Lost)
            {
                GetEngine().StrategicMap.GlobalMagicControl.RemovePlayerEnchantments(PlayerIndex);
            }
        }
    }

    // Player.PAS:484
    public bool Surrender()
    {
        if (!GetBusy() && GameOverStatus == GameOverStatus.None)
        {
            // The initialize step below sets it.
            TokenControl tokenEventControl = null!;
            GameOverTokenEvent tokenEvent = RefCountedInitialization.Run(
                () => new GameOverTokenEvent(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.Player = PlayerIndex;
                    built.GameOverStatus = GameOverStatus.Lost;
                    tokenEventControl = GetEngine().StrategicMap.TokenManager.GetTokenControl(PlayerIndex);
                });
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () => tokenEventControl.AddEvent(tokenEvent));
            return true;
        }
        else
        {
            return false;
        }
    }

    // Player.PAS:499
    public bool Win()
    {
        if (!GetBusy() && GameOverStatus == GameOverStatus.None)
        {
            // The initialize step below sets it.
            TokenControl tokenEventControl = null!;
            GameOverTokenEvent tokenEvent = RefCountedInitialization.Run(
                () => new GameOverTokenEvent(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.Player = PlayerIndex;
                    built.GameOverStatus = GameOverStatus.Won;
                    tokenEventControl = GetEngine().StrategicMap.TokenManager.GetTokenControl(PlayerIndex);
                });
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () => tokenEventControl.AddEvent(tokenEvent));
            return true;
        }
        else
        {
            return false;
        }
    }

    // Player.PAS:515
    public bool Validate(DelphiStringCollection errors)
    {
        bool result;
        if (PlayerIdExtensions.ToOriginal(PlayerIndex) > 0)
        {
            result = true;
            string message;
            string leaderName;
            // ValidateLeader gives every player of the edited map a leader.
            if (Leader!.SphereCount != GetEngine().StrategicMap.SphereCount)
            {
                string raceNames = AbilityRules.TranslateResourceString(GetEngine(), S: GameTables.RaceNames[PlayerRace]);
                leaderName = AbilityRules.Format(s_leaderFormat, arguments: [raceNames]);
                message = $"{leaderName}: {AbilityRules.TranslateResourceString(GetEngine(), S: s_notAllSpheresAssignedText)}";
                _ = errors.Add(message);
                result = false;
            }

            if (Leader.Owner is null)
            {
                string raceNamesText = AbilityRules.TranslateResourceString(GetEngine(), S: GameTables.RaceNames[PlayerRace]);
                leaderName = AbilityRules.Format(s_leaderFormat, arguments: [raceNamesText]);
                message = $"{leaderName}: {AbilityRules.TranslateResourceString(GetEngine(), S: s_notPlacedOnMapText)}";
                _ = errors.Add(message);
                result = false;
            }

            if (Leader.GetSkillPoints() != 0)
            {
                string translatedText = AbilityRules.TranslateResourceString(GetEngine(), S: GameTables.RaceNames[PlayerRace]);
                leaderName = AbilityRules.Format(s_leaderFormat, arguments: [translatedText]);
                message = $"{leaderName}: {AbilityRules.TranslateResourceString(GetEngine(), S: s_notAllSkillPointsAssignedText)}";
                _ = errors.Add(message);
                // The original reports this error and still accepts the map (deviations.md section 105).
                if (!GateSwitches.EmulateOriginalBugs)
                {
                    result = false;
                }
            }
        }
        else
        {
            // { Original reports unassigned skill points without failing validation. }
            return true;
        }

        return result;
    }

    // Player.PAS:547
    public void LockBusy() => _busyCount += 1;

    // Player.PAS:552
    public void UnlockBusy()
    {
        Assert(_busyCount != 0, message: "Invalid busy counter usage", file: "Player.PAS", line: 554);
        _busyCount -= 1;
    }

    // Player.PAS:558
    public void LogbookChangedEvent(object? sender)
    {
        if (_updateCount == 0)
        {
            LogbookChanged?.Invoke(this, e: EventArgs.Empty);
        }
    }

    // Player.PAS:563
    public HeldLock BeginUpdate()
    {
        _updateCount += 1;
        Structures.BeginUpdate().KeepRaised();
        _armies.BeginUpdate().KeepRaised();
        MagicControl.BeginUpdate().KeepRaised();
        return new HeldLock("player update", release: EndUpdate);
    }

    // Player.PAS:571. Each count goes back, even when the reaction to an earlier one throws.
    public void EndUpdate()
    {
        _updateCount -= 1;
        TeardownSequence release = new();
        if (_updateCount == 0)
        {
            release.Step("gems changed", step: () => GemsChanged?.Invoke(this, e: EventArgs.Empty));
            release.Step("upkeep changed", step: () => UpkeepChanged?.Invoke(this, e: EventArgs.Empty));
            release.Step("update income", step: UpdateIncome);
            release.Step("logbook changed", step: () => LogbookChanged?.Invoke(this, e: EventArgs.Empty));
        }

        release.Step("structures", step: Structures.EndUpdate);
        release.Step("armies", step: _armies.EndUpdate);
        release.Step("magic control", step: MagicControl.EndUpdate);
        release.Finish();
    }

    // Player.PAS:586
    public void ArmiesChanged(object? sender, EventArgs e)
    {
        if (Armies.Count == 0)
        {
            GetEngine().StrategicMap.GameOver(PlayerIndex, status: GameOverStatus.Lost);
        }
    }

    // Player.PAS:591
    public void SetGems(int gems)
    {
        Gems = gems;
        if (_updateCount == 0)
        {
            GemsChanged?.Invoke(this, e: EventArgs.Empty);
        }

        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.VictoryCondition == StrategicMapVictoryCondition.AccumulateGold && strategicMap.VictoryGold <= Gems)
        {
            strategicMap.GameOver(PlayerIndex, status: GameOverStatus.Won);
        }
    }

    // Player.PAS:600
    public void UpdateIncome()
    {
        Income = BaseIncome;
        for (int i = _incomeSources.Count - 1; i >= 0; i--)
        {
            int income = _incomeSources[i].Income();
            Income += income;
        }

        if (PlayerType == PlayerType.Cpu2)
        {
            Income = Round((double)Income * 1);
        }
        else
        {
            if (PlayerType == PlayerType.Cpu3)
            {
                Income = Round((double)Income * 2);
            }
            else
            {
                if (PlayerType == PlayerType.Cpu4)
                {
                    Income = Round(Income * 2.5) + 50;
                }
                else
                {
                    if (PlayerType == PlayerType.Cpu5)
                    {
                        Income = Round(Income * 3) + 100;
                    }
                }
            }
        }

        if (_updateCount == 0)
        {
            IncomeChanged?.Invoke(this, e: EventArgs.Empty);
        }
    }

    // A load recomputes crop income during activation. Continuous play still holds the
    // merchandise bonus after the city has left trade or an idle action. NewTurn credits
    // gold from Income, so port mode refreshes each crop structure and then the sum.
    // PlayerControl calls this only while the emulation switch is off.
    internal void RefreshCropIncome()
    {
        int previousIncome = Income;
        if (HeadlessHooks.LoadProbe is { } incomeStartProbe)
        {
            incomeStartProbe($"income-refresh begin seat={PlayerIdExtensions.ToOriginal(PlayerIndex)} type={PlayerType}");
        }

        for (int i = Structures.Count - 1; i >= 0; i--)
        {
            if (Structures[i] is PlayerCropStructure crop)
            {
                HeadlessHooks.LoadProbe?.Invoke($"crop-update start seat={PlayerIdExtensions.ToOriginal(PlayerIndex)} location={crop.HexX},{crop.HexY},{crop.HexLevel} kind={crop.GetType().Name}");
                crop.UpdateIncome();
            }
        }

        HeadlessHooks.LoadProbe?.Invoke($"income-sum start seat={PlayerIdExtensions.ToOriginal(PlayerIndex)}");
        UpdateIncome();
        if (HeadlessHooks.LoadProbe is { } incomeProbe)
        {
            incomeProbe($"income-refresh day={GetEngine().StrategicMap.Day} seat={PlayerIdExtensions.ToOriginal(PlayerIndex)} type={PlayerType} before={previousIncome} after={Income}");
        }
    }

    // Player.PAS:614
    public void RegisterIncomeSource(IncomeSource source)
    {
        if (_incomeSources.IndexOfChild(source) == -1)
        {
            _ = _incomeSources.AddChild(source);
            if (_updateCount == 0)
            {
                UpdateIncome();
            }
        }
    }

    // Player.PAS:623
    public void UnregisterIncomeSource(IncomeSource source)
    {
        if (_incomeSources.DropChild(source) != -1 && _updateCount == 0)
        {
            UpdateIncome();
        }
    }

    // Player.PAS:629
    public int GetUpkeep() => ArmyUpkeep + _magicUpkeep;

    // Player.PAS:634
    public void SetArmyUpkeep(int armyUpkeep)
    {
        ArmyUpkeep = armyUpkeep;
        if (_updateCount == 0)
        {
            UpkeepChanged?.Invoke(this, e: EventArgs.Empty);
        }
    }

    // Player.PAS:640
    public void SetMagicUpkeep(int magicUpkeep)
    {
        _magicUpkeep = magicUpkeep;
        if (_updateCount == 0)
        {
            UpkeepChanged?.Invoke(this, e: EventArgs.Empty);
        }
    }

    // Player.PAS:646
    public string GetName()
    {
        string result;
        if (PlayerIndex != PlayerId.Independent)
        {
            if (Leader is not null)
            {
                result = Leader.HeroName;
                if (!IsEmpty(Leader.GetNickname()))
                {
                    string nickname = Leader.GetNickname();
                    result = $"{result} {nickname}";
                }
            }
            else
            {
                result = Name;
            }

            if (IsEmpty(result))
            {
                return $"{AbilityRules.TranslateResourceString(GetEngine(), S: s_playerText)} {PlayerIndex.ToOriginal().ToString(CultureInfo.InvariantCulture)}";
            }
        }
        else
        {
            return AbilityRules.TranslateResourceString(GetEngine(), S: GameText.IndependentsText);
        }

        return result;
    }

    // Player.PAS:663
    public string GetNameWithRace()
    {
        if (PlayerIndex != PlayerId.Independent)
        {
            string name = GetName();
            string raceNamesPlural = AbilityRules.TranslateResourceString(GetEngine(), S: GameTables.RaceNamesPluralTexts[PlayerRace]);
            return AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_playerNameWithRaceFormat), arguments: [name, raceNamesPlural]);
        }
        else
        {
            return GetName();
        }
    }

    // Player.PAS:671
    public void SetName(string name)
    {
        if (PlayerIndex != PlayerId.Independent)
        {
            if (Leader is not null)
            {
                Leader.HeroName = name;
                Leader.SetNickname("");
            }
            else
            {
                Name = name;
            }
        }
    }

    // Player.PAS:682
    public LibraryImage? GetFace() => Leader?.GetFace();

    // Player.PAS:688
    public int HeroCountMax
    {
        get
        {
            int count = Statistics.TurnInfo.Count;
            int strength = Statistics.TurnInfo.GetTurnInfo(count - 1).ArmyStrength;
            int result = strength < 10
                ? 1
                : strength < 40 ? 2 : strength < 80 ? 3 : strength < 120 ? 4 : strength < 200 ? 5 : ((strength - 200) / 100) + 5;

            int maximum = GetEngine().StrategicMap.HeroCountMax;
            return maximum < result ? maximum : result;
        }
    }

    // Player.PAS:703
    public int GetIdealHeroJoinDay()
    {
        int result = _lastHeroJoinDay;
        StrategicMap strategicMap = GetEngine().StrategicMap;
        int average = strategicMap.Players.GetAverageHeroCount();
        int maximum = strategicMap.Players.GetMaxHeroCount();
        if (maximum > average && Heroes.Count == maximum)
        {
            result += 15;
        }
        else
        {
            if (average <= Heroes.Count && Heroes.Count != 0 && strategicMap.Day > 15)
            {
                result += 10;
            }
            else
            {
                result += 5;
            }
        }

        return result;
    }

    // Player.PAS:717
    public int GetIdealHeroEmergeDay()
    {
        int result = GetIdealHeroJoinDay();
        StrategicMap strategicMap = GetEngine().StrategicMap;
        int average = strategicMap.Players.GetAverageHeroCount();
        int maximum = strategicMap.Players.GetMaxHeroCount();
        if (maximum > average && Heroes.Count == maximum)
        {
            result += 15;
        }
        else
        {
            if (average < Heroes.Count && Heroes.Count != 0 && strategicMap.Day > 10)
            {
                result += 10;
            }
            else
            {
                result += 5;
            }
        }

        int earliest = _lastHeroEmergeDay + 5;
        return earliest > result ? earliest : result;
    }

    // Player.PAS:733
    public void ResetBaseHeroJoinDay() => _lastHeroJoinDay = GetEngine().StrategicMap.Day;

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    private readonly record struct EmergingHero(Hero Hero, int Weight)
    {
        public bool Equals(EmergingHero other)
            => throw new NotSupportedException("EmergingHero does not support value equality or identity hashing (issue 417).");

        public override int GetHashCode()
            => throw new NotSupportedException("EmergingHero does not support identity hashing on the game thread (issue 417).");
    }

    // Player.PAS:738
    public void MakeHeroEmerge(HeroEmergeMode mode)
    {
        List<EmergingHero> heroes = [];
        int index;
        Hero hero;
        if (mode == HeroEmergeMode.Normal)
        {
            index = GetEngine().StrategicMap.HeroControl.GetCount() - 1;
            for (; index >= 0; index -= 1)
            {
                hero = GetEngine().StrategicMap.HeroControl[index];
                if (!hero.HeroStatus.Contains(HeroStatuses.Died) && PlayerIdExtensions.ToOriginal(hero.Player) <= 0 && hero.Owner is null && hero.CanJoin(PlayerIndex))
                {
                    int chance = GetHeroJoinChance(hero.GetLevel());
                    if (chance > 0 && hero.JoinAmount(PlayerIndex) < Gems)
                    {
                        heroes.Add(new EmergingHero(hero, Weight: chance * chance));
                    }
                }
            }
        }
        else
        {
            if (mode == HeroEmergeMode.FirstHero)
            {
                index = GetEngine().StrategicMap.HeroControl.GetCount() - 1;
                for (; index >= 0; index -= 1)
                {
                    StrategicMap strategicMap = GetEngine().StrategicMap;
                    hero = strategicMap.HeroControl[index];
                    if (!hero.HeroStatus.Contains(HeroStatuses.Died) && PlayerIdExtensions.ToOriginal(hero.Player) <= 0 && hero.Owner is null && hero.GetAbilityEnabled(AbilityId.SpellCasting) && hero.GetLevel() >= 2 && hero.GetLevel() <= 3)
                    {
                        Status playerRelation = strategicMap.Races.GetRace(hero.Race).GetPlayerRelation(PlayerIndex);
                        if (playerRelation is Session.Status.Polite or Session.Status.Friendly && hero.JoinAmount(PlayerIndex) < Gems)
                        {
                            int level = hero.GetLevel();
                            heroes.Add(new EmergingHero(hero, Weight: ((level - 2) * 1_000) + 1));
                        }
                    }
                }
            }
        }

        if (heroes.Count != 0)
        {
            MapCoordinateList locations = [];
            index = Structures.Count - 1;
            Structure? structure;
            for (; index >= 0; index -= 1)
            {
                structure = Structures.GetStructure(index);
                if (structure.EngineClass.ClassId == City.ClassId)
                {
                    _ = locations.AddMapCoordinate(mapLevel: structure.HexLevel, y: structure.HexY, x: structure.HexX);
                }
            }

            if (locations.Count != 0)
            {
                StrategicMap engineStrategicMap = GetEngine().StrategicMap;
                _lastHeroEmergeDay = engineStrategicMap.Day;
                RandSeed = engineStrategicMap.Random(1_048_575);
                index = heroes.PickWeightedIndex(weight: emergingHero => emergingHero.Weight, bonus: 0);
                EmergingHero emergingHero = heroes[index];
                hero = emergingHero.Hero;
                index = GetEngine().StrategicMap.Random(locations.Count);
                EmergingHeroId = hero.UnitId;
                hero.UpdateSettings();
                MapCoordinate location = locations[index];
                MapCoordinate locationForY = locations[index];
                _ = hero.Place(locations[index].X, locationForY.Y, L: location.MapLevel, player: PlayerId.Independent, mode: UnitPlaceModes.ScanArea | UnitPlaceModes.CreateNewArmy);
                if (HeadlessHooks.HeroEmerged is { } heroEmerged)
                {
                    try
                    {
                        heroEmerged(PlayerIndex, heroUnitId: hero.UnitId, hexX: location.X, hexY: location.Y, hexLevel: location.MapLevel);
                    }
                    catch (Exception error)
                    {
                        HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
                    }
                }
                MapCoordinate structureLocationForLevel = locations[index];
                MapCoordinate structureLocationForY = locations[index];
                MapCoordinate structureLocationForX = locations[index];
                structure = GetEngine().StrategicMap.MapContainer.GetField(structureLocationForX.X, structureLocationForY.Y, structureLocationForLevel.MapLevel).FindNoneTransparentHexSprite<Structure>();
                HeroEmergeEventLog log = RefCountedInitialization.Run(
                    () => new HeroEmergeEventLog(null, holder: CreationHolder()),
                    initialize: built =>
                    {
                        built.Setup(hero, player: PlayerIndex, mode: HeroEmergeEventLog.HeroJoinMode.Emerged);
                        built.LocationName = structure is not null
                        ? structure.GetName()
                        : AbilityRules.TranslateResourceString(GetEngine(), S: GameTables.UnknownText);
                    });
                RefCountedInitialization.HandOffAndRelease(log, handOff: () =>
                {
                    EventLogbook.AddEvent(log);
                    StrategicMap getPlayersStrategicMap = GetEngine().StrategicMap;
                    if (PlayerIndex == getPlayersStrategicMap.SeatedPlayer && getPlayersStrategicMap.Players.GetPlayers(PlayerIndex).PlayerType == PlayerType.Human)
                    {
                        _ = log.Execute(false, trigger: ExecuteTrigger.Event, done: null);
                    }
                });
            }

            locations.Dispose();
        }
    }

    // Player.PAS:812
    public void UpdateHeroJoin()
    {
        for (int i = Heroes.Count - 1; i >= 0; i--)
        {
            if (Heroes.GetHero(i).GetLevel() > _highestHeroLevel)
            {
                _highestHeroLevel = Heroes.GetHero(i).GetLevel();
            }
        }

        StrategicMap strategicMap = GetEngine().StrategicMap;
        BaseHeroJoinLevel = strategicMap.Players.GetAverageHeroLevel();
        if (BaseHeroJoinLevel == 0)
        {
            BaseHeroJoinLevel = strategicMap.HeroControl.GetMinFreeHeroLevel();
        }

        if (_highestHeroLevel != 0)
        {
            BaseHeroJoinLevel = (BaseHeroJoinLevel + _highestHeroLevel + 1) / 2;
        }

        if (Heroes.Count == HeroCountMax)
        {
            ResetBaseHeroJoinDay();
        }

        EmergingHeroId = 0;
        int days = GetIdealHeroEmergeDay() - strategicMap.Day;
        // The first hero is for a player who has no hero beside the leader. A campaign keeps the leader in
        // the list. Another game has removed the detached leader (deviations.md sections 101 and 170).
        bool hasNoCompanion = GateSwitches.EmulateOriginalBugs ? Heroes.Count == 1 : Heroes.All(hero => hero == Leader);
        if (strategicMap.Day == 1 && hasNoCompanion && !strategicMap.FixedLeaders)
        {
            MakeHeroEmerge(HeroEmergeMode.FirstHero);
            return;
        }

        if (days <= 0)
        {
            if (GetEngine().StrategicMap.Random(4) == 1)
            {
                MakeHeroEmerge(HeroEmergeMode.Normal);
            }
        }
    }

    // Player.PAS:836
    public int GetHeroJoinChance(int level)
    {
        int maximum = GetHeroJoinLevelMax();
        int result;
        if (level <= maximum)
        {
            result = Round((double)((double)(maximum + 2) / (level + 2)) * 20);
            if (result > 40)
            {
                return 40;
            }
        }
        else
        {
            return 0;
        }

        return result;
    }

    // Player.PAS:849
    public int GetHeroJoinLevelMax()
    {
        int result = BaseHeroJoinLevel;
        int idealHeroJoinDay = GetIdealHeroJoinDay();
        int days = GetEngine().StrategicMap.Day - idealHeroJoinDay;
        if (days > 0)
        {
            result += days / 5;
        }

        if (days < 0)
        {
            result += Round((double)((result * days) + 2.5) / 5);
            if (result < 0)
            {
                result = 0;
            }
        }

        return result < 3 && !GetEngine().StrategicMap.FixedLeaders && GetEngine().StrategicMap.Day == 1 ? 3 : result;
    }

    // Player.PAS:865
    public void ValidateLeader()
    {
        if (FindEngine()?.StrategicMapOrNull is not null && PlayerIndex != PlayerId.Independent)
        {
            HeroType heroType = HeroType.HeroLeader;
            int resourceIndex;
            if (Leader is not null && Leader.HeroType != heroType)
            {
                string name = Leader.HeroName;
                int faceIndex = Leader.FaceIndex;
                Leader.Deactivate();
                resourceIndex = GetEngine().GamePack.HeroResources.Find(PlayerRace, heroType);
                Leader.SetHeroResourceIndex(resourceIndex);
                Leader.HeroName = name;
                Leader.SetFaceIndex(faceIndex);
                Leader.Activate();
            }
            else
            {
                if (Leader is null)
                {
                    resourceIndex = GetEngine().GamePack.HeroResources.Find(PlayerRace, heroType);
                    if (resourceIndex != -1)
                    {
                        Leader = new Leader(null) { Holder = CreationHolder() };
                        Leader.SetHeroResourceIndex(resourceIndex);
                        Leader.Player = PlayerIndex;
                        Leader.Activate();
                    }
                }
                else
                {
                    if (Leader is not null && !GetEngine().StrategicMap.FixedLeaders && GetEngine().StrategicMap.GameType != GameType.Campaign && !GetEngine().StrategicMap.Status.Contains(HexSpriteMapStatuses.Editting))
                    {
                        Leader.Owner = null;
                    }
                }
            }
        }
    }

    // Player.PAS:902
    public void SetLeader(Leader? leader) => Leader = leader;

    // Player.PAS:907
    public void SetRace(int raceIndex) => PlayerRace = (sbyte)raceIndex;

    // Player.PAS:912
    public void SetEndTurn(bool hasEndedTurn)
    {
        if (hasEndedTurn != SingleProcessCycle)
        {
            SingleProcessCycle = hasEndedTurn;
            GetEngine().StrategicMap.TriggerEndTurnEvent(PlayerIndex);
        }
    }

    // Player.PAS:921
    public void UpdateLogbook()
    {
        while (true)
        {
            bool isExpired = EventLogbook.GetCount() != 0;
            if (isExpired)
            {
                EventLog oldestLog = EventLogbook[0];
                isExpired = GetEngine().StrategicMap.Day - oldestLog.Day >= 3;
            }

            if (!isExpired)
            {
                break;
            }

            EventLog expiredLog = EventLogbook[0];
            EventLogbook.RemoveEvent(expiredLog);
        }
    }

    // Player.PAS:928
    public void UpdateTurnInfo()
    {
        TurnInfoItem info = new(Statistics.TurnInfo);
        if (GameOverStatus != GameOverStatus.Lost)
        {
            info.Gold = Gems;
            info.Mana = MagicControl.Mana;
            info.Structures = Structures.Count;
            info.Heroes = Heroes.Count.TruncateToByte();
            for (int i = 0, last = Armies.Count - 1; i <= last; i++)
            {
                Army army = Armies.GetArmy(i);
                for (int j = army.Units.Count - 1; j >= 0; j--)
                {
                    Troop? troop = army.Units.GetUnit(j);
                    if (info.ArmyStrength < 1_073_741_823)
                    {
                        int strengthMax = troop.GetStrengthMax(AbilityRules.AllDamageTypes & ~DamageTypes.Wall);
                        info.ArmyStrength += strengthMax;
                    }
                }
            }
        }
    }

    // Player.PAS:955
    public void UpdateAlliedPlayersSeen()
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        for (int playerNumber = 1, last = strategicMap.Players.Count - 1; playerNumber <= last; playerNumber++)
        {
            if (playerNumber != PlayerIdExtensions.ToOriginal(PlayerIndex))
            {
                if (strategicMap.Players.GetDiplomaticRelation(PlayerIndex, otherPlayer: PlayerId.FromOriginal((sbyte)playerNumber)) == DiplomaticRelation.Alliance)
                {
                    PlayerSeen(PlayerId.FromOriginal((sbyte)playerNumber));
                }
            }
        }
    }

    // Player.PAS:965
    public void SetupAIValidAttackPlayers()
    {
        for (int playerNumber = 1, last = GetEngine().StrategicMap.Players.Count - 1; playerNumber <= last; playerNumber++)
        {
            if (playerNumber != PlayerIdExtensions.ToOriginal(PlayerIndex))
            {
                DiplomaticRelation diplomaticRelation = DiplomaticRelations.GetDiplomaticRelation(PlayerId.FromOriginal((sbyte)playerNumber));
                AIValidAttackPlayers[playerNumber] = diplomaticRelation == DiplomaticRelation.War;
            }
        }
    }

    // Player.PAS:1108
    // No player (index -1) passes the count test and reads the stored default. An index past the end returns -1, as this method did.
    public int GetFirstDaySeen(PlayerId? player) => player != PlayerIndex ? PlayerIdExtensions.ToOriginal(player) < FirstDaySeen.Count ? FirstDaySeen.ItemOrDefault(PlayerIdExtensions.ToOriginal(player), defaultValue: FirstDaySeenDefault) : -1 : 0;

    // Player.PAS:1116
    // The none player (index -1) passes the count test and reads the stored default. An index past the end returns -1, as this method did.
    public int GetLastDaySeen(PlayerId player) => player != PlayerIndex ? player.Value < _lastDaySeen.Count ? _lastDaySeen.ItemOrDefault(player.Value, defaultValue: LastDaySeenDefault) : -1 : GetEngine().StrategicMap.Day;

    // Player.PAS:1124
    public void PlayerSeen(PlayerId? player)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        // No player (index -1) reads the stored default, and the write then throws, as TIntegerList.Put does.
        if (PlayerIdExtensions.ToOriginal(player) >= _lastDaySeen.Count || _lastDaySeen.ItemOrDefault(PlayerIdExtensions.ToOriginal(player), defaultValue: LastDaySeenDefault) != strategicMap.Day)
        {
            // A player seen for the first time grows the list, and the gap takes the stored default.
            _lastDaySeen.SetGrowing(PlayerIdExtensions.ToOriginal(player), value: strategicMap.Day, fill: LastDaySeenDefault);
            if (GetFirstDaySeen(player) == -1)
            {
                FirstDaySeen.SetGrowing(PlayerIdExtensions.ToOriginal(player), value: strategicMap.Day, fill: FirstDaySeenDefault);
            }
        }
    }

    // Player.PAS:1134
    public void GetLeaderLocation(out int x, out int y, out int L)
    {
        if (Leader?.UnitHolder is { } holder)
        {
            MapCoordinate location = holder.GetLocation();
            x = location.X;
            y = location.Y;
            L = location.MapLevel;
        }
        else
        {
            x = -1;
            y = -1;
            L = -1;
        }
    }

    // Player.PAS:1146
    public bool GetLocal()
    {
        PlayerCommunicationControl? control = GetEngine().StrategicMap.PlayerCommunicator.PlayerCommunicationControlOrNull;
        if (control is not null)
        {
            PlayerCommunicationSettings settings = control.GetPlayers(PlayerIdExtensions.ToOriginal(PlayerIndex));
            return settings.ConnectionMode is ConnectionMode.Local or ConnectionMode.Global;
        }
        else
        {
            return true;
        }
    }

    // Player.PAS:1159
    public void RegisterVictoryLocation(PlayerStructure structure) => _victoryLocations.AddChild(structure);

    // Player.PAS:1164
    public void UnregisterVictoryLocation(PlayerStructure structure) => _victoryLocations.RemoveChild(structure);

    // Player.PAS:1169
    public void CheckCaptureLocations()
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.VictoryCondition == StrategicMapVictoryCondition.CaptureLocations)
        {
            if (CaptureLocationsLeft() == 0)
            {
                strategicMap.GameOver(PlayerIndex, status: GameOverStatus.Won);
            }
        }
    }

    // Player.PAS:1175
    public int CaptureLocationsLeft() => _victoryLocations.Count(structure =>
        structure.Player != PlayerIndex
        && !(PlayerIdExtensions.ToOriginal(structure.Player) > 0
            && GetEngine().StrategicMap.Players.GetDiplomaticRelation(structure.Player, otherPlayer: PlayerIndex) == DiplomaticRelation.Alliance
            && GetEngine().StrategicMap.AlliedVictory));

    // Player.PAS:1188
    public DiplomaticAction? CreateDiplomaticAction(DiplomaticProposal proposal, PlayerId? target, PlayerId? other)
    {
        DiplomaticAction result;
        if (GetEngine().StrategicMap.Players.GetPlayers(target).Status == PlayerStatus.Playing)
        {
            result = RefCountedInitialization.Run(
                () => new DiplomaticAction(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.Source = PlayerIndex;
                    built.Target = PlayerId.FromOriginal((sbyte)PlayerIdExtensions.ToOriginal(target));
                    built.OtherPlayer = PlayerId.FromOriginal((sbyte)PlayerIdExtensions.ToOriginal(other));
                    built.Proposal = proposal;
                    built.RetrieveDefaultMessage(PlayerIndex, target: PlayerIdExtensions.ToOriginal(target), other, reaction: DiplomaticActionReaction.None);
                });
        }
        else
        {
            return null;
        }

        return result;
    }

    // Player.PAS:1203
    public bool DiplomaticActionAlreadySend(int kind, PlayerId? target, PlayerId? other)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        EventLogbook logbook = strategicMap.Players.GetPlayers(target).EventLogbook;
        bool result = false;
        int index = logbook.GetCount();
        while (!result && index != 0)
        {
            index -= 1;
            if (logbook[index].Day == strategicMap.Day)
            {
                if (logbook[index] is DiplomaticActionEventLog diplomatic)
                {
                    DiplomaticAction action = diplomatic.Action;
                    result = action.Proposal.ToFields().Kind == kind && action.Source == PlayerIndex && action.Target == target && (other is null || action.OtherPlayer == other);
                }
            }
        }

        return result;
    }

    // Player.PAS:1226
    public int ListDiplomaticActions(PlayerId? player, DiplomaticActionList actions)
    {
        int count;
        if (player != PlayerIndex && GetFirstDaySeen(player) != -1)
        {
            count = actions.Count;
            StrategicMap strategicMap = GetEngine().StrategicMap;
            DiplomaticRelation relation = strategicMap.Players.GetDiplomaticRelation(player, otherPlayer: PlayerIndex);
            DiplomaticAction? action;
            if (PlayerType == PlayerType.Human && strategicMap.Players.GetPlayers(player).PlayerType == PlayerType.Human)
            {
                action = CreateDiplomaticAction(new SendMessage(), target: player, other: null);
                if (action is not null)
                {
                    RefCountedInitialization.HandOffAndRelease(action, handOff: () => _ = actions.AddChild(action));
                }
            }

            if (relation is DiplomaticRelation.War or DiplomaticRelation.Unknown && !DiplomaticActionAlreadySend(OfferPeace.Kind, target: player, other: null))
            {
                action = CreateDiplomaticAction(new OfferPeace(), target: player, other: null);
                if (action is not null)
                {
                    RefCountedInitialization.HandOffAndRelease(action, handOff: () => _ = actions.AddChild(action));
                }
            }

            if (relation is not DiplomaticRelation.War and not DiplomaticRelation.Alliance)
            {
                action = CreateDiplomaticAction(new DeclareWar(), target: player, other: null);
                if (action is not null)
                {
                    RefCountedInitialization.HandOffAndRelease(action, handOff: () => _ = actions.AddChild(action));
                }
            }

            if (relation == DiplomaticRelation.Peace && !DiplomaticActionAlreadySend(ProposeAlliance.Kind, target: player, other: null))
            {
                action = CreateDiplomaticAction(new ProposeAlliance(), target: player, other: null);
                if (action is not null)
                {
                    RefCountedInitialization.HandOffAndRelease(action, handOff: () => _ = actions.AddChild(action));
                }
            }

            if (relation is DiplomaticRelation.Peace or DiplomaticRelation.Unknown && !DiplomaticActionAlreadySend(ThreatenToAttack.Kind, target: player, other: null))
            {
                action = CreateDiplomaticAction(new ThreatenToAttack(), target: player, other: null);
                if (action is not null)
                {
                    RefCountedInitialization.HandOffAndRelease(action, handOff: () => _ = actions.AddChild(action));
                }
            }

            action = CreateDiplomaticAction(new MakeTribute(), target: player, other: null);
            if (action is not null)
            {
                RefCountedInitialization.HandOffAndRelease(action, handOff: () => _ = actions.AddChild(action));
            }

            if (relation == DiplomaticRelation.Alliance)
            {
                action = CreateDiplomaticAction(new BreakAlliance(), target: player, other: null);
                if (action is not null)
                {
                    RefCountedInitialization.HandOffAndRelease(action, handOff: () => _ = actions.AddChild(action));
                }
            }

            for (int otherPlayerNumber = 1, last = GetEngine().StrategicMap.Players.Count - 1; otherPlayerNumber <= last; otherPlayerNumber++)
            {
                if (otherPlayerNumber != PlayerIdExtensions.ToOriginal(player) && otherPlayerNumber != PlayerIdExtensions.ToOriginal(PlayerIndex) && GetEngine().StrategicMap.Players.GetPlayers(otherPlayerNumber).Status == PlayerStatus.Playing)
                {
                    bool canSuggestWar = !DiplomaticActionAlreadySend(SuggestWarDeclaration.Kind, target: player, other: PlayerId.FromOriginal(otherPlayerNumber.TruncateToSByte())) && GetEngine().StrategicMap.Players.GetPlayers(PlayerIndex).GetFirstDaySeen(PlayerId.FromOriginal((sbyte)otherPlayerNumber)) != -1 && GetEngine().StrategicMap.Players.GetPlayers(player).GetFirstDaySeen(PlayerId.FromOriginal((sbyte)otherPlayerNumber)) != -1;
                    if (canSuggestWar)
                    {
                        DiplomaticRelation diplomaticRelation = GetEngine().StrategicMap.Players.GetDiplomaticRelation(player, otherPlayer: PlayerId.FromOriginal((sbyte)otherPlayerNumber));
                        canSuggestWar = diplomaticRelation is DiplomaticRelation.Peace or DiplomaticRelation.Unknown;
                    }

                    if (canSuggestWar)
                    {
                        action = CreateDiplomaticAction(new SuggestWarDeclaration(), target: player, other: PlayerId.FromOriginal(otherPlayerNumber.TruncateToSByte()));
                        if (action is not null)
                        {
                            RefCountedInitialization.HandOffAndRelease(action, handOff: () => _ = actions.AddChild(action));
                        }
                    }
                }
            }

            for (int otherPlayerNumber = 1, last = GetEngine().StrategicMap.Players.Count - 1; otherPlayerNumber <= last; otherPlayerNumber++)
            {
                if (otherPlayerNumber != PlayerIdExtensions.ToOriginal(player) && otherPlayerNumber != PlayerIdExtensions.ToOriginal(PlayerIndex) && GetEngine().StrategicMap.Players.GetPlayers(otherPlayerNumber).Status == PlayerStatus.Playing)
                {
                    if (!DiplomaticActionAlreadySend(SuggestAllianceBreak.Kind, target: player, other: PlayerId.FromOriginal(otherPlayerNumber.TruncateToSByte())) && GetEngine().StrategicMap.Players.GetPlayers(PlayerIndex).GetFirstDaySeen(PlayerId.FromOriginal((sbyte)otherPlayerNumber)) != -1 && GetEngine().StrategicMap.Players.GetPlayers(player).GetFirstDaySeen(PlayerId.FromOriginal((sbyte)otherPlayerNumber)) != -1 && GetEngine().StrategicMap.Players.GetDiplomaticRelation(player, otherPlayer: PlayerId.FromOriginal((sbyte)otherPlayerNumber)) == DiplomaticRelation.Alliance)
                    {
                        action = CreateDiplomaticAction(new SuggestAllianceBreak(), target: player, other: PlayerId.FromOriginal(otherPlayerNumber.TruncateToSByte()));
                        if (action is not null)
                        {
                            RefCountedInitialization.HandOffAndRelease(action, handOff: () => _ = actions.AddChild(action));
                        }
                    }
                }
            }

            if (PlayerRace == 5 && HeroEmerging && PlayerType == PlayerType.Human && GetEngine().StrategicMap.Players.GetPlayers(player).PlayerType == PlayerType.Human)
            {
                for (int otherPlayerNumber = 1, last = GetEngine().StrategicMap.Players.Count - 1; otherPlayerNumber <= last; otherPlayerNumber++)
                {
                    if (otherPlayerNumber != PlayerIdExtensions.ToOriginal(player) && otherPlayerNumber != PlayerIdExtensions.ToOriginal(PlayerIndex) && GetEngine().StrategicMap.Players.GetPlayers(otherPlayerNumber).Status == PlayerStatus.Playing && GetEngine().StrategicMap.Players.GetPlayers(otherPlayerNumber).PlayerType == PlayerType.Human)
                    {
                        StrategicMap engineStrategicMap = GetEngine().StrategicMap;
                        if (engineStrategicMap.Players.GetPlayers(PlayerIndex).GetFirstDaySeen(PlayerId.FromOriginal((sbyte)otherPlayerNumber)) != -1 && engineStrategicMap.Players.GetPlayers(player).GetFirstDaySeen(PlayerId.FromOriginal((sbyte)otherPlayerNumber)) != -1 && engineStrategicMap.Players.GetPlayers(otherPlayerNumber).GetFirstDaySeen(player) != -1)
                        {
                            action = CreateDiplomaticAction(new ImpersonatedMessage(), target: player, other: PlayerId.FromOriginal(otherPlayerNumber.TruncateToSByte()));
                            if (action is not null)
                            {
                                RefCountedInitialization.HandOffAndRelease(action, handOff: () => _ = actions.AddChild(action));
                            }
                        }
                    }
                }
            }

            count = actions.Count - count;
        }
        else
        {
            count = 0;
        }

        return count;
    }

    // Player.PAS:1348
    // A driven human keeps its type. While the host drives that seat, this check reads the CPU
    // attack table, the same read a CPU seat makes. A negative index hits the table default.
    public bool ValidAttackRelation(PlayerId? player, int independentRelation)
    {
        Assert(PlayerIndex != PlayerId.Independent, message: "", file: "Player.PAS", line: 1390);
        if (PlayerType is (>= PlayerType.Cpu1 and <= PlayerType.Cpu3) or PlayerType.Cpu4 or PlayerType.Cpu5 || UsesCpuAttackTable())
        {
            return AIValidAttackPlayers[PlayerIdExtensions.ToOriginal(player)];
        }
        else
        {
            DiplomaticRelation diplomaticRelation = AbilityRules.DiplomaticRelation(PlayerIndex, independentRelation: 0, otherPlayer: player, otherIndependentRelation: independentRelation, engine: GetEngine()!);
            return diplomaticRelation is DiplomaticRelation.War or DiplomaticRelation.Unknown;
        }
    }

    private bool UsesCpuAttackTable() => PlayerType == PlayerType.Human && HeadlessHooks.DriveHumanSeats;

    // Player.PAS:1398
    public bool ChangePlayerSettings(string settings, string error)
    {
        if (!GetBusy())
        {
            // The initialize step below sets it.
            TokenControl tokenControl = null!;
            ChangePlayerSettingsTokenEvent tokenEvent = RefCountedInitialization.Run(
                () => new ChangePlayerSettingsTokenEvent(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.Player = PlayerIndex;
                    built.Settings = settings;
                    tokenControl = GetEngine().StrategicMap.TokenManager.GetTokenControl(PlayerIndex);
                });
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () => tokenControl.AddEvent(tokenEvent));
            return true;
        }
        else
        {
            return false;
        }
    }

    private static readonly string s_playerText = "Player";
    private static readonly string s_playerNameWithRaceFormat = "%0:s of the %1:s";
    private static readonly string s_gameOverDefeatMessageFormat = "On day %0:s, the empire of the %1:s, led by %2:s was defeated.";
    private static readonly string s_gameOverVictoryMessageFormat = "On day %0:s, the empire of the %1:s, led by %2:s was victorious.";
    private static readonly string s_leaderFormat = "%s leader";
    private static readonly string s_notAllSpheresAssignedText = "not all spheres assigned";
    private static readonly string s_notPlacedOnMapText = "not placed on map";
    private static readonly string s_notAllSkillPointsAssignedText = "not all skill points assigned";

    public enum HeroEmergeMode : byte
    {
        Normal = 0, FirstHero = 1
    }
}

public enum PlayerBehavior : byte
{
    Normal = 0, Aggressor = 1, Defender = 2, Expander = 3, Scorcher = 4, Random = 5
}

public enum PlayerStatus : byte
{
    Idle = 0, Playing = 1, Terminated = 2
}
