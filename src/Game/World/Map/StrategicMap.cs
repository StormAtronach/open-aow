// Translated from AoWE.pas.
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Formats.Tree;
using Aow.Game.AI;
using Aow.Game.AI.Groups;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Events;
using Aow.Game.Host;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.Units;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiAssert;
using static Aow.Rtl.DelphiPaths;
using static Aow.Rtl.DelphiRandom;
using static Aow.Rtl.DelphiRounding;
using static Aow.Rtl.DelphiTextCompare;

namespace Aow.Game.World.Map;

// map name, heroes, game mode, stream mode, fixed leaders, allied victory, day limit, turn
// order, day/turn events, event-log locks, diplomacy events, initial seed, random seed, debug
// save, communicator, token log Text, logging enabled
public sealed partial class StrategicMap : GameMap, IPlayerListObserver
{

    public new const int ClassId = 131_089;

    public SelectedArmy SelectedArmy { get; }
    public bool IgnoreStreamErrors { get; private set; }
    public TargetSelectionControl TargetSelection { get; }

    public string MapName { get; set; } = "";

    private string _author = "";

    public int SphereCount { get; private set; }

    public DelphiStringList Description { get; }
    // The controls that the constructor creates and Dispose clears. A reader that runs during the
    // construction or the disposal of the map asks the OrNull form.
    [AllowNull]
    public ItemControl ItemControl { get => field!; private set; }
    public ItemControl? ItemControlOrNull => ItemControl;
    [AllowNull]
    public HeroControl HeroControl { get => field!; set; }
    public HeroControl? HeroControlOrNull => HeroControl;
    [AllowNull]
    public UnitControl UnitControl { get => field!; set; }
    public UnitControl? UnitControlOrNull => UnitControl;
    [AllowNull]
    public StructureControl StructureControl { get => field!; private set; }
    public StructureControl? StructureControlOrNull => StructureControl;

    private StrategicMapIndependentAIMode _independentAIMode;
    private readonly DelphiStringList _objectives;

    public int HeroCountMax { get; private set; }

    public StartupSongList StartupSongs { get; }
    public SongList GameSongs { get; }

    public StrategicMapGameStatus GameStatus { get; private set; }
    public StrategicMapGameResult GameResult { get; set; }
    public GameType GameType { get; private set; }

    public CombatMap? CombatMap { get; set; }
    public Battle? Combat { get; private set; }
    public TutorialControl TutorialControl { get; }
    public AIExecutor AIExecutor { get; internal set; }
    public AIPlayerActionManager AIPlayerActionManager { get; }
    // As ItemControl.
    [AllowNull]
    public AIGroupManager AIGroupManager { get => field!; private set; }
    public AIGroupManager? AIGroupManagerOrNull => AIGroupManager;
    public HexSpriteMapKeyboard Keyboard { get; }

    public bool UnlimitedMoves { get; set; }

    public bool RequestCombatType { get; set; }

    public PlayerConnectionType ConnectionType { get; set; }

    public TextControl TextControl { get; }
    public PlayerCollection Players { get; internal set; }
    public RaceList Races { get; internal set; }

    public bool FixedLeaders { get; set; }
    public bool LeadersFixed { get; set; }
    public bool StartingGame { get; set; }
    public bool AlliedVictory { get; set; }
    public int VictoryMode { get; set; }
    public StrategicMapVictoryCondition VictoryCondition { get; private set; }
    public int VictoryMana { get; private set; }
    public int VictoryGold { get; private set; }
    public int DayLimit { get; set; }
    public int TurnTime { get; set; }

    private int _turnTimeElapsed;
    private int _turnTimeBeep;
    private int _turnTimerStart;

    public StrategicMapTurnOrderMode TurnOrderMode { get; private set; }

    public List<byte> TurnOrder { get; }

    /// <summary>
    /// The stored default of <see cref="TurnOrder"/>, 0 from the constructor. A read past the end
    /// of the turn order returns it.
    /// </summary>
    public byte TurnOrderDefault { get; private set; }

    public int Day { get; set; }

    private string _sessionName = "";

    public event EventHandler<LeaderEventArgs>? LeaderChanged;

    internal void OnLeaderChanged(Leader leader)
    {
        EventHandler<LeaderEventArgs>? handlers = LeaderChanged;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(LeaderChanged));
        handlers?.Invoke(this, e: new LeaderEventArgs(leader));
    }

    public bool ShowIndependentMoves { get; set; }
    public MoveControl MoveControl { get; }
    // As ItemControl.
    [AllowNull]
    public GlobalMagicControl GlobalMagicControl { get => field!; set; }
    public GlobalMagicControl? GlobalMagicControlOrNull => GlobalMagicControl;
    public MapCampaignSettings CampaignSettings { get; }
    public PlayerId? EditorPlayer { get; } = PlayerId.Independent;

    public bool ShowAllPlayers { get; private set; }

    private int _relationsChangedLockCount;

    public event EventHandler? PlayerChanged;

    public event EventHandler<PlayerControlEventArgs>? DayStarted;

    internal void OnDayStarted(PlayerControl playerControl)
    {
        EventHandler<PlayerControlEventArgs>? handlers = DayStarted;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(DayStarted));
        handlers?.Invoke(this, e: new PlayerControlEventArgs(playerControl));
    }

    public event EventHandler<PlayerIndexEventArgs>? TurnStarted;

    internal void OnTurnStarted(sbyte value)
    {
        EventHandler<PlayerIndexEventArgs>? handlers = TurnStarted;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(TurnStarted));
        handlers?.Invoke(this, e: new PlayerIndexEventArgs(value));
    }

    public event EventHandler<PlayerIndexEventArgs>? TurnEnded;

    public event EventHandler? CurrentPlayerChanged;

    public event EventHandler? SeatedPlayerChanged;

    public event EventHandler<BattleEventArgs>? CombatTriggered;

    public event EventHandler<PlayerIndexEventArgs>? PlayerTerminated;

    public event EventHandler? GameEnded;

    [SuppressMessage("Style", "IDE0052:Remove unread private members", Justification = "Public event GameTerminated keeps this backing field until the port raises it.")]
    private EventHandler? _gameTerminated;

    public event EventHandler? GameTerminated { add => _gameTerminated += value; remove => _gameTerminated -= value; }

    public bool ExitPending { get; private set; }

    public event EventHandler? ExitingGame;

    private int _gameOverLockCount;
    private readonly EventLogList _executeEventLogBuffer;

    public event EventHandler<ExecuteEventLogEventArgs>? ExecutingEventLog;

    private readonly ExecuteEventLogCallbackList _executeEventLogCallBacks;

    public int AILockCount { get; private set; }

    private int _executeEventLogDelay;

    public event EventHandler<AbilityActivationEventArgs>? AbilityActivated;

    internal void OnAbilityActivated(AbilityActivation abilityActivation)
    {
        EventHandler<AbilityActivationEventArgs>? handlers = AbilityActivated;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(AbilityActivated));
        handlers?.Invoke(this, e: new AbilityActivationEventArgs(abilityActivation));
    }

    public event EventHandler<DiplomaticRelationsEventArgs>? DiplomaticRelationsChanged;

    internal void OnDiplomaticRelationsChanged(EngineObject engineObject)
    {
        EventHandler<DiplomaticRelationsEventArgs>? handlers = DiplomaticRelationsChanged;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(DiplomaticRelationsChanged));
        handlers?.Invoke(this, e: new DiplomaticRelationsEventArgs(engineObject));
    }

    public event EventHandler? VisibilityUpdated;

    public List<WorldEffectHexSprite> Effects { get; }

    private int _updateVisibilityLockCount;
    private bool _visibilityChanged;
    private int _armyUpdateCount;
    private int _structureUpdateCount;
    private int _unitUpdateCount;

    // Issue 326 keeps the ordered store: TargetSelectionControl.UnitChanged deactivates the target
    // selection when its source dies, and MapControl's relay refreshes the unit window before it.
    private readonly EventStore<TroopEventArgs> _unitChangedEventsStore;

    public event EventHandler<TroopEventArgs> UnitChanged
    {
        add => _unitChangedEventsStore.Add(value);
        remove => _unitChangedEventsStore.Remove(value);
    }

    public event EventHandler<ArmyEventArgs>? ArmyChanged;

    public event EventHandler<StructureEventArgs>? StructureChanged;

    public event EventHandler<TroopEventArgs>? UnitDestroyed;

    public event EventHandler<ArmyEventArgs>? ArmyDestroyed;

    public event EventHandler<StructureEventArgs>? StructureDestroyed;

    [SuppressMessage("Style", "IDE0052:Remove unread private members", Justification = "Public event TokenControlActivated keeps this backing field until the port raises it.")]
    private EventHandler? _tokenControlActivated;

    public event EventHandler? TokenControlActivated { add => _tokenControlActivated += value; remove => _tokenControlActivated -= value; }

    public event EventHandler? CombatMapCreated;

    internal void OnCombatMapCreated() => CombatMapCreated?.Invoke(this, e: EventArgs.Empty);

    public event EventHandler? CombatMapDestroyed;

    internal void OnCombatMapDestroyed() => CombatMapDestroyed?.Invoke(this, e: EventArgs.Empty);

    public int InitialRandomSeed { get; set; }
    public int DefendersSeed { get; set; }

    private int _synchronizeCount;

    public bool DebugSave { get; private set; }

    public PlayMode PlayMode { get; private set; }

    // As ItemControl.
    [AllowNull]
    public TokenManager TokenManager { get => field!; set; }
    public TokenManager? TokenManagerOrNull => TokenManager;
    public PlayerCommunicator PlayerCommunicator { get; }
    // SetupPlayerControl makes it when a game starts or continues. A reader that runs before that asks
    // PlayerControlOrNull.
    [AllowNull]
    public PlayerControl PlayerControl { get => field!; private set; }
    public PlayerControl? PlayerControlOrNull => PlayerControl;
    public bool ShowUnitShadows { get; }
    public bool TokenEventLogging { get; private set; }

    // AoWHSMap.PAS:1336. The engine owns the map before its constructor ends. A map whose constructor threw is
    // disposed half built with the engine, so the null tests below are live.
    public override void Dispose()
    {
        _isClosing = true;
        // Every step runs, so a battle that fails to end leaves no players, controls or sounds of this map
        // behind (deviations.md section 274).
        using HeldLock mapChangedLock = LockMapChangedEvent();
        TeardownSequence teardown = new();
        teardown.Step("token event logging", step: StopTokenEventLogging);
        SetViewLevelHandler(null);
        SetCenterViewHandler(null);
        ReleaseImageLibraries(ref teardown);
        teardown.Step("move control", step: () => MoveControl?.Dispose());
        DisposeEffects(ref teardown);
        teardown.Step("tutorial control", step: () => TutorialControl?.Dispose());
        teardown.Step("players update", step: () => Players.BeginUpdate().KeepRaised());
        ArmyChanged = null;
        StructureChanged = null;
        _unitChangedEventsStore.Clear();
        SeatedPlayerChanged = null;
        CurrentPlayerChanged = null;
        TurnStarted = null;
        DayStarted = null;
        LeaderChanged = null;
        Description.Clear();
        _objectives.Clear();
        TurnOrder.Clear();
        StructureDestroyed = null;
        UnitDestroyed = null;
        CombatMapCreated = null;
        CombatMapDestroyed = null;
        VisibilityUpdated = null;
        DiplomaticRelationsChanged = null;
        AbilityActivated = null;
        _tokenControlActivated = null;
        PlayerChanged = null;
        ExitingGame = null;
        teardown.Step("mouse", step: () => Mouse.Moved -= MouseMoved);
        teardown.Step("battle", step: () =>
        {
            if (Combat is not null)
            {
                DestroyCombat();
            }
        });
        teardown.Step("combat map", step: () => CombatMap?.Dispose());
        CombatMap = null;

        teardown.Step("map", step: base.Dispose);
        teardown.Step("items", step: () => ItemControl.Deactivate());
        teardown.Step("global magic control", step: () => GlobalMagicControlOrNull?.Dispose());
        GlobalMagicControl = null;
        teardown.Step("player communicator", step: () => PlayerCommunicator?.Dispose());
        teardown.Step("token manager", step: () => TokenManagerOrNull?.Dispose());
        TokenManager = null;
        teardown.Step("campaign settings", step: () => CampaignSettings?.Dispose());
        teardown.Step("computer players", step: () => AIExecutor?.Dispose());
        teardown.Step("selected army", step: () => SelectedArmy?.Dispose());
        SeatedPlayerChanged = null;
        teardown.Step("event log buffer", step: () => _executeEventLogBuffer?.Dispose());
        TurnStarted = null;
        TurnEnded = null;
        CurrentPlayerChanged = null;
        DayStarted = null;
        ArmyChanged = null;
        StructureChanged = null;
        _unitChangedEventsStore.Clear();
        ArmyDestroyed = null;
        StructureDestroyed = null;
        UnitDestroyed = null;
        LeaderChanged = null;
        teardown.Step("player control", step: () => PlayerControlOrNull?.Dispose());
        teardown.Step("text control", step: () => TextControl?.Dispose());
        CombatTriggered = null;
        PlayerChanged = null;
        ExecutingEventLog = null;
        AbilityActivated = null;
        teardown.Step("game songs", step: () => GameSongs?.Dispose());
        teardown.Step("startup songs", step: () => StartupSongs?.Dispose());
        ExitingGame = null;
        teardown.Step("item control", step: () => ItemControlOrNull?.Dispose());
        ItemControl = null;
        teardown.Step("hero control", step: () => HeroControlOrNull?.Dispose());
        HeroControl = null;
        teardown.Step("unit control", step: () => UnitControlOrNull?.Dispose());
        UnitControl = null;
        teardown.Step("structure control", step: () => StructureControlOrNull?.Dispose());
        StructureControl = null;
        teardown.Step("computer player groups", step: () => AIGroupManagerOrNull?.Dispose());
        AIGroupManager = null;
        teardown.Step("computer player actions", step: () => AIPlayerActionManager?.Dispose());
        teardown.Step("players", step: () => Players?.Dispose());
        teardown.Step("races", step: () => Races?.Dispose());
        PlayerTerminated = null;
        GameEnded = null;
        _gameTerminated = null;
        teardown.Step("target selection", step: () => TargetSelection?.Dispose());
        CombatMapCreated = null;
        CombatMapDestroyed = null;
        DiplomaticRelationsChanged = null;
        teardown.Step("keyboard", step: () => Keyboard?.Dispose());
        VisibilityUpdated = null;
        _tokenControlActivated = null;
        teardown.Finish();
    }

    // The libraries go back to the pack of this map's engine (issue 335, second-engine
    // ownership). An engine with no pack has none to release.
    // The pack outlives the map, so each reference goes back in a step of its own.
    private void ReleaseImageLibraries(ref TeardownSequence teardown)
    {
        ImageLibraryManager? imageLibraryManager = FindEngine()?.GamePackOrNull?.ImageLibraryManagerOrNull;
        foreach (string fileName in (ReadOnlySpan<string>)["GENERAL.ILB", "CURSORS.ILB", "COMBAT.ILB"])
        {
            teardown.Step(fileName, step: () => imageLibraryManager?.ReleaseImageLibrary(ImageLibraryManagerCategories.Disk, fileName: fileName));
        }
    }

    private void DisposeEffects(ref TeardownSequence teardown)
    {
        for (int i = Effects.Count - 1; i >= 0; i--)
        {
            WorldEffectHexSprite effect = Effects[i];
            teardown.Step("world effect on the map", step: () => _ = DynamicFixedVisibleHexSprite.RemoveChild(effect));
            teardown.Step("world effect in view", step: () => _ = DynamicVisibleHexSprite.RemoveChild(effect));
            teardown.Step("world effect", step: effect.Dispose);
        }

        Effects?.Clear();
    }

    // AoWHSMap.PAS:2160. A load shows its progress to the load's handler where the original calls
    // Stream.ShowProgress. The editor's error handler of a load is the one its caller passes to the
    // tree load (persistence-tree.md 7). A preview leaves the hero control and the startup songs
    // unread, and a network map leaves the game songs unread, so a load skips those members as the
    // original does.
    public override void PersistFields(IPersister persister)
    {
        if (persister.Loading)
        {
            persister.ShowProgress(sender: this, message: AbilityRules.TranslateResourceString(GetEngine(), S: s_oneMomentPleaseText), percent: 0);
            // The hex sprite set is read below, before the defenders-seed resync. A load starts the
            // picture seed here so that read does not follow an earlier picture in this process.
            PresentationRandom.Restart();
        }

        bool translating = persister.Translating();
        if (!persister.Loading && !translating)
        {
            ResetModified();
        }

        IgnoreStreamErrors = false;
        if (translating && Status.Contains(HexSpriteMapStatuses.Editting))
        {
            // The original sets the editor's handler on every stream it runs on. A tree load takes the
            // handler its caller passes, and the translate stream still takes it here.
            persister.SetTranslateErrorHandler(handler: OnStreamError);
        }

        ConnectionType = persister.Enum("ConnectionType", value: ConnectionType);
        int x;
        int y;
        int level;
        if (ConnectionType == PlayerConnectionType.Network)
        {
            (x, y, level) = (ViewPixelX, ViewPixelY, ViewMapLevel);
            (ViewPixelX, ViewPixelY, ViewMapLevel) = (0, 0, 0);
        }
        else
        {
            (x, y, level) = (0, 0, 0);
        }

        base.PersistFields(persister);
        if (ConnectionType == PlayerConnectionType.Network)
        {
            (ViewPixelX, ViewPixelY, ViewMapLevel) = (x, y, level);
        }

        _author = persister.String("Author", value: _author);
        persister.Lines(name: "Description", lines: Description);
        persister.Lines(name: "Objectives", lines: _objectives);
        _independentAIMode = persister.Enum("IndependentAIMode", value: _independentAIMode);
        CurrentPlayer = persister.OptionalPlayer(name: "CurrentPlayer", value: CurrentPlayer, width: IdWidth.UnsignedByte, fallback: 0);
        TurnOrderMode = persister.Enum("TurnOrderMode", value: TurnOrderMode);
        TurnOrderDefault = persister.ByteList(name: "TurnOrder", list: TurnOrder, defaultValue: TurnOrderDefault);
        Day = persister.Int32("Day", value: Day);
        _sessionName = persister.String("SessionName", value: _sessionName);
        persister.Object("Players", objectValue: Players);
        persister.Object("Races", objectValue: Races);
        ExplorationEnabled = persister.Boolean("ExplorationEnabled", value: ExplorationEnabled);
        if (!persister.Preview)
        {
            persister.Object("HeroControl", objectValue: HeroControl);
        }
        else
        {
            persister.Skip("HeroControl");
        }

        MapName = persister.String("MapName", value: MapName);
        FogEnabled = persister.Boolean("FogEnabled", value: FogEnabled);
        HeroCountMax = persister.UnsignedByte(name: "HeroCountMax", value: HeroCountMax);
        DefendersSeed = persister.Int32("DefendersSeed", value: DefendersSeed);
        // The original leaves the songs out under text only, which the translate stream's mode holds.
        if (!persister.Preview && !translating)
        {
            persister.Object("StartupSongs", objectValue: StartupSongs);
        }
        else
        {
            persister.Skip("StartupSongs");
        }

        persister.Object("ItemControl", objectValue: ItemControl);
        GameStatus = persister.Enum("GameStatus", value: GameStatus);
        GameResult = persister.Enum("GameResult", value: GameResult);
        InitialRandomSeed = persister.Int32("InitialRandomSeed", value: InitialRandomSeed);
        GameType = persister.Enum("GameType", value: GameType);
        persister.Object("UnitControl", objectValue: UnitControl);
        PlayMode = persister.Enum("PlayMode", value: PlayMode);
        persister.Object("GlobalMagicControl", objectValue: GlobalMagicControl);
        SphereCount = persister.Int32("SphereCount", value: SphereCount, fallback: 5);
        persister.Object("TextControl", objectValue: TextControl);
        persister.Object("CampaignSettings", objectValue: CampaignSettings);
        // The original stores the hero control twice.
        persister.Object("HeroControlCopy", objectValue: HeroControl);
        VictoryCondition = persister.Enum("VictoryCondition", value: VictoryCondition);
        VictoryMana = persister.Int32("VictoryMana", value: VictoryMana);
        VictoryGold = persister.Int32("VictoryGold", value: VictoryGold);
        FixedLeaders = persister.Boolean("FixedLeaders", value: FixedLeaders);
        AlliedVictory = persister.Boolean("AlliedVictory", value: AlliedVictory);
        persister.Object("AIGroupManager", objectValue: AIGroupManager);
        DayLimit = persister.Int32("DayLimit", value: DayLimit);
        TurnTime = persister.Int32("TurnTime", value: TurnTime);
        UnlimitedMoves = persister.Boolean("UnlimitedMoves", value: UnlimitedMoves);
        persister.Object("StructureControl", objectValue: StructureControl);
        if (persister.Loading || ConnectionType != PlayerConnectionType.Network)
        {
            _turnTimeElapsed = persister.Int32("TurnTimeElapsed", value: _turnTimeElapsed);
        }

        persister.Object("TutorialControl", objectValue: TutorialControl);
        if (persister.Loading || ConnectionType != PlayerConnectionType.Network)
        {
            _turnTimeBeep = persister.Int32("TurnTimeBeep", value: _turnTimeBeep);
        }

        LeadersFixed = persister.Boolean("LeadersFixed", value: LeadersFixed);
        if (!persister.Preview && !translating && ConnectionType != PlayerConnectionType.Network)
        {
            persister.Object("GameSongs", objectValue: GameSongs);
        }
        else
        {
            persister.Skip("GameSongs");
        }

        StartingGame = persister.Boolean("StartingGame", value: StartingGame);
        ShowAllPlayers = persister.Boolean("ShowAllPlayers", value: ShowAllPlayers);
        VictoryMode = persister.RawByte("VictoryMode", value: VictoryMode.TruncateToByte());
        // A load starts the picture seed again beside the game-seed resync, so two loads of one
        // save in one process build the same pictures. Emulation draws from RandSeed and ignores it.
        if (persister.Loading)
        {
            PresentationRandom.Restart();
        }

        RandSeed = DefendersSeed;
    }

    // AoWHSMap.PAS:2241
    public override void MainPersist(IPersister persister)
    {
        base.MainPersist(persister);
        if (persister.Loading && !persister.Preview && Day == 0)
        {
            string fileName = GameType == GameType.Campaign
                ? $"{GetEngine().StartupDirectory}Dict\\CampMaps.mld"
                : $"{GetEngine().StartupDirectory}Dict\\CustMaps.mld";

            if (RtlHost.Files.FileExists(fileName))
            {
                GetEngine().TranslateEngineObjectFromFile(this, fileName);
            }
        }
    }

    // AoWHSMap.PAS:1238
    public StrategicMap(CustomNode? owner, EngineObject holder) : base(owner)
    {
        Holder = holder;
        ItemControl = new ItemControl(null) { Holder = CreationHolder() };
        TokenManager = new TokenManager(GetEngine(), message: OnTokenManagerMessage);
        TokenManager.TokenExecutor.TokenControlActivating += TokenControlActivatedEvent;
        TokenManager.TokenExecutor.SetExecuteTokenEventHandler(OnExecuteTokenEvent);
        PlayerCommunicator = new PlayerCommunicator(null)
        {
            Holder = CreationHolder(),
            Engine = GetEngine()
        };
        ConnectionType = PlayerConnectionType.Local;
        AIExecutor = new AIExecutor(null) { Holder = CreationHolder() };
        AIGroupManager = new AIGroupManager(null) { Holder = CreationHolder() };
        AIPlayerActionManager = new AIPlayerActionManager(null) { Holder = CreationHolder() };
        AIPlayerActionManager.RegisterClasses([AIPlayerActionClass.Of<EndTurnAIPlayerAction>(), AIPlayerActionClass.Of<GroupControlAIPlayerAction>(), AIPlayerActionClass.Of<GroupControlLoopAIPlayerAction>(), AIPlayerActionClass.Of<InitializeAIPlayerAction>(), AIPlayerActionClass.Of<BudgetManagerAIPlayerAction>(), AIPlayerActionClass.Of<AutoProduceAIPlayerAction>(), AIPlayerActionClass.Of<DiplomacyAIPlayerAction>(), AIPlayerActionClass.Of<ProcessEventLogAIPlayerAction>(), AIPlayerActionClass.Of<ResearchSpellAIPlayerAction>(), AIPlayerActionClass.Of<CastSpellAIPlayerAction>(), AIPlayerActionClass.Of<StructurePhase1AIPlayerAction>(), AIPlayerActionClass.Of<StructurePhase2AIPlayerAction>()]);
        TokenManager.TokenExecutor.EventsExecuted += AIExecutor.TokenControlDoneEvent;
        AIGroupManager.RegisterAIGroupClasses([AIGroupClass.Of<HuntAIGroup>()]);
        PlayMode = PlayMode.None;
        Keyboard = new HexSpriteMapKeyboard(null) { Holder = CreationHolder() };
        TargetSelection = new TargetSelectionControl(this);
        Effects = [];
        DefendersSeed = 0;
        HeroCountMax = 5;
        SelectedArmy = new SelectedArmy(this);
        Mouse.RectangleSelected += SelectedArmy.RectangleSelectEvent;
        MoveControl = new MoveControl(this);
        GlobalMagicControl = new GlobalMagicControl(null) { Holder = CreationHolder() };
        MapName = "noname";
        _author = "";
        _turnTimerStart = -1;
        SphereCount = 5;
        VictoryGold = 5_000;
        VictoryMana = 5_000;
        Description = [];
        _objectives = [];
        _independentAIMode = StrategicMapIndependentAIMode.Normal;
        Players = new PlayerCollection(null) { Holder = CreationHolder() };
        Races = new RaceList(null) { Holder = CreationHolder() };
        FixedLeaders = true;
        AlliedVictory = false;
        CurrentPlayer = PlayerId.Independent;
        _executeEventLogBuffer = new EventLogList(null) { Holder = CreationHolder() };
        DebugSave = false;
        TutorialControl = new TutorialControl(null) { Holder = CreationHolder() };
        TurnOrderMode = StrategicMapTurnOrderMode.Fixed;
        TurnOrder = [];
        Day = 0;
        GameStatus = StrategicMapGameStatus.Idle;
        GameResult = StrategicMapGameResult.None;
        _sessionName = "";
        DetailLevel detailLevel = GetEngine().Registry.GetDetailLevel();
        ShowUnitShadows = detailLevel is DetailLevel.Normal or DetailLevel.High;
        HeroControl = new HeroControl(null) { Holder = CreationHolder() };
        UnitControl = new UnitControl(null) { Holder = CreationHolder() };
        StructureControl = new StructureControl(null) { Holder = CreationHolder() };
        TextControl = new TextControl(null) { Holder = CreationHolder() };
        _unitChangedEventsStore = new();
        UnitChanged += TargetSelection.UnitChanged;
        ArmyDestroyed += SelectedArmy.OnDestroyArmy;
        _executeEventLogCallBacks = new ExecuteEventLogCallbackList();
        StartupSongs = new StartupSongList(null) { Holder = CreationHolder() };
        GameSongs = new SongList(null) { Holder = CreationHolder() };
        CampaignSettings = new MapCampaignSettings(null) { Holder = CreationHolder() };
        Mouse.Moved += MouseMoved;
    }

    // AoWHSMap.PAS:2826. The map opens its update brackets before the nodes below it and closes
    // them after.
    public override NodeWalk AttachToEngineBeforeChildren(GameEngine engine)
    {
        // AttachToEngineAfterChildren gives the five counts back. A walk that fails between the two ends the
        // load, and the map is discarded with its counts.
        SynchronizeBegin();
        GlobalMagicControl.BeginUpdate().KeepRaised();
        Players.BeginUpdate().KeepRaised();
        BeginUnitUpdate().KeepRaised();
        LockUpdateVisibility().KeepRaised();
        ItemControl.Activate();
        StructureControl.Activate();
        if (Day == 0)
        {
            ResetMapLevels();
        }

        return base.AttachToEngineBeforeChildren(engine);
    }

    // AoWHSMap.PAS:2826
    public override void AttachToEngineAfterChildren(GameEngine engine)
    {
        base.AttachToEngineAfterChildren(engine);
        ActivateMessage();
        EndUnitUpdate();
        Players.EndUpdate();
        GlobalMagicControl.EndUpdate();
        UnlockUpdateVisibility();
        SynchronizeEnd();
    }

    // AoWHSMap.PAS:2849
    public void PlayersChangedAfterChildren()
    {
        EventHandler? handlers = VisibilityUpdated;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(VisibilityUpdated));
        handlers?.Invoke(this, e: EventArgs.Empty);
    }

    // AoWHSMap.PAS:2853. Below the map come its children, then the global magic, the players, the
    // races, the items, the heroes and the AI groups, which are not its children.
    protected internal override void ForEachBelow(EngineNotice notice, Action<EngineObject> visit)
    {
        base.ForEachBelow(notice, visit: visit);
        if (GlobalMagicControlOrNull is not null)
        {
            visit(GlobalMagicControl);
        }

        visit(Players);
        visit(Races);
        visit(ItemControl);
        visit(HeroControl);
        visit(AIGroupManager);
    }

    // AoWHSMap.PAS:2860. After a turn start has walked the map, the seated player's selected army
    // updates.
    public void UpdateSelectedArmyAfterTurnStart(PlayerId? player)
    {
        if (PlayerIdExtensions.ToOriginal(player) == PlayerIdExtensions.ToOriginal(GetEngine().StrategicMap.SeatedPlayer))
        {
            if (SelectedArmy.ArmyHexSprite is not null)
            {
                SelectedArmy.Update();
            }
        }
    }

    // AoWHSMap.PAS:1549
    public override GameMapMouse CreateMouse() => new AowHexSpriteMapMouse();

    // AoWHSMap.PAS:2116
    public override void NotifyProgress(in MapProgress progress)
    {
        if (HasProgressHandlers)
        {
            string defaultText = AbilityRules.TranslateResourceString(GetEngine(), S: s_oneMomentPleaseText);
            string text;
            int percent;
            int total;
            switch (progress.ProgressType)
            {
                case MapProgressType.Loading:
                    total = progress.Percent + (progress.Level * 100);
                    percent = Round((double)((double)total / 3) / MapContainer.LevelCount);
                    text = GetEngine().Debug
                        ? AbilityRules.TranslateResourceString(GetEngine(), S: s_loadingLevelText) + progress.Level.ToString(CultureInfo.InvariantCulture)
                        : defaultText;

                    RaiseProgress(this, message: text, progression: percent);
                    break;
                case MapProgressType.Initializing:
                    total = progress.Percent + (progress.Level * 100);
                    percent = Round((double)((double)(total / 4.5) / MapContainer.LevelCount) + ((double)100 / 3));
                    text = GetEngine().Debug
                        ? AbilityRules.TranslateResourceString(GetEngine(), S: s_initializingLevelText) + progress.Level.ToString(CultureInfo.InvariantCulture)
                        : defaultText;

                    RaiseProgress(this, message: text, progression: percent);
                    break;
                case MapProgressType.UpdatingTerrain:
                    total = progress.Percent + (progress.Level * 100);
                    percent = Round((double)((double)(total / 4.5) / MapContainer.LevelCount) + ((double)500 / 9));
                    text = GetEngine().Debug
                        ? AbilityRules.TranslateResourceString(GetEngine(), S: s_updatingTerrainLevelText) + progress.Level.ToString(CultureInfo.InvariantCulture)
                        : defaultText;

                    RaiseProgress(this, message: text, progression: percent);
                    break;
                case MapProgressType.Activating:
                    total = progress.Percent + (progress.Level * 100);
                    percent = Round((double)((double)(total / 4.5) / MapContainer.LevelCount) + ((double)700 / 9));
                    text = GetEngine().Debug
                        ? AbilityRules.TranslateResourceString(GetEngine(), S: s_activatingLevelText) + progress.Level.ToString(CultureInfo.InvariantCulture)
                        : defaultText;

                    RaiseProgress(this, message: text, progression: percent);
                    break;
                case MapProgressType.Saving:
                    string savingLevel = AbilityRules.TranslateResourceString(GetEngine(), S: s_savingLevelText);
                    RaiseProgress(this, message: savingLevel + progress.Level.ToString(CultureInfo.InvariantCulture), progression: progress.Percent);
                    break;
                case MapProgressType.Destroying:
                    string translatedText = AbilityRules.TranslateResourceString(GetEngine(), S: s_destroyingLevelText);
                    RaiseProgress(this, message: translatedText + progress.Level.ToString(CultureInfo.InvariantCulture), progression: progress.Percent);
                    break;
                default:
                    break;
            }
        }
    }

    // AoWHSMap.PAS:2290
    public override void InitializeNewMap()
    {
        Races.Update();
        Players.SetNumberOfPlayers(2);
        Players.ValidateRaces(Races);
        for (int l = 0, last = MapContainer.LevelCount - 1; l <= last; l++)
        {
            InitializeMapLevel(l.TruncateToSByte());
        }

        for (int i = 0, last = GetEngine().GamePack.ItemLibraries.SystemLibrary.Items.Count - 1; i <= last; i++)
        {
            // The loop stays inside the library, and its list has no empty slots.
            Item copiedItem = GetEngine().GamePack.ItemLibraries.SystemLibrary.Items.GetItem(i)!.Copy<Item>(GetEngine());
            ItemControl.RegisterItem(copiedItem);
            copiedItem.DisposeIfUnheld();
        }

        for (int i = 0, last = GetEngine().GamePack.HeroLibraries.SystemLibrary.Heroes.Count - 1; i <= last; i++)
        {
            Hero heroValue = GetEngine().GamePack.HeroLibraries.SystemLibrary.Heroes.GetHero(i).Copy<Hero>(GetEngine());
            _ = HeroControl.RegisterHero(heroValue);
            heroValue.EndCreationHold();
        }
    }

    // AoWHSMap.PAS:2315
    public override bool AddMapLevel()
    {
        if (MapContainer.LevelCount < 3 && MapContainer.AddLevel(MapLevel.ClassId))
        {
            InitializeMapLevel((MapContainer.LevelCount - 1).TruncateToSByte());
            return true;
        }
        else
        {
            return false;
        }
    }

    // AoWHSMap.PAS:2654
    public override void Activate()
    {
        using HeldLock synchronized = Synchronize();
        if (Day == 0 || GameSongs.Songs.Count == 0)
        {
            GameSongs.Songs.Clear();
            for (int i = 0, last = GetEngine().StrategicMap.StartupSongs.Songs.Count - 1; i <= last; i++)
            {
                if (CompareText(b: AbilityRules.TranslateResourceString(GetEngine(), S: GameText.FileNotFoundText), a: GetEngine().StrategicMap.StartupSongs.SongNames[i]) != 0)
                {
                    string item = GetEngine().StrategicMap.StartupSongs.Songs[i];
                    _ = GameSongs.Songs.Add(item);
                }
            }
        }

        GameStatus = StrategicMapGameStatus.Playing;
        DebugSave = GetEngine().Registry.GetAutoDebugSave();
        GlobalMagicControl.Update();
        Players.BeginUpdate().Dispose();
        for (int i = 0, last = Players.Count - 1; i <= last; i++)
        {
            if (Players.GetPlayers(i).Behavior == PlayerBehavior.Random)
            {
                int random = GetEngine().StrategicMap.Random(5);
                Players.GetPlayers(i).Behavior = (PlayerBehavior)random;
            }
        }

        if (PlayerControlOrNull is null)
        {
            if (PlayMode == PlayMode.None)
            {
                PlayMode = PlayMode.Turn;
            }

            if (Players.LocalHumanPlayers.Count > 1)
            {
                PlayMode = PlayMode.Turn;
            }

            SetupPlayerControl(PlayMode, connection: ConnectionType);
        }

        TokenManager.Initialize(PlayerCommunicator);
        base.Activate();
        if (!Status.Contains(HexSpriteMapStatuses.Editting))
        {
            if (Day == 0)
            {
                StartNewMap();
                // Day 1 rebuilds abilities after Army.Activate has already called Update.
                // A later node in that walk can rebuild again after an earlier army updated.
                // One pass here runs the whole TArmy.Update (deviations.md section 85).
                if (!GateSwitches.EmulateOriginalBugs)
                {
                    UpdateArmiesAfterNewMap();
                }
            }
            else
            {
                if (!GateSwitches.EmulateOriginalBugs)
                {
                    ApplyStoredMembers();
                    SeparateArmies();
                }

                StartLoadedMap();
            }

            ShowMessage("");
        }

        if (GetEngine().Registry.GetLogTokenEvents())
        {
            StartTokenEventLogging();
        }
    }

    // Day 0 has already run TArmy.Update from TArmy.Activate, and day 1 then rebuilds abilities.
    // This pass is the whole TArmy.Update again (deviations.md section 85). TArmy.Activate adds
    // an army to a player army list only when the army has a player, so an army with no player
    // is not in this walk.
    internal void UpdateArmiesAfterNewMap()
    {
        for (int playerIndex = 0; playerIndex < Players.Count; playerIndex++)
        {
            ArmyCollection armies = Players.GetPlayers(playerIndex).Armies;
            for (int armyIndex = armies.Count - 1; armyIndex >= 0; armyIndex--)
            {
                armies[armyIndex].Update();
            }
        }
    }

    // A save of an older version can hold two armies on a hex. The army that the map shows stays, and
    // each other one goes to the nearest free hex (deviations.md section 220).
    private void SeparateArmies()
    {
        for (int playerIndex = 0; playerIndex < Players.Count; playerIndex++)
        {
            ArmyCollection armies = Players.GetPlayers(playerIndex).Armies;
            for (int armyIndex = armies.Count - 1; armyIndex >= 0; armyIndex--)
            {
                Army army = armies[armyIndex];
                if (army.GetArmyHexSprite() is { Owner: { } field } shown && shown.Army != army)
                {
                    ArmyHexSprite? sprite = field.HexSpriteList.OfType<ArmyHexSprite>().FirstOrDefault(child => child.Owner == field && child.Army == army);
                    _ = sprite?.Place(field.HexX, field.HexY, field.HexLevel, mode: ArmyPlaceModes.ScanArea | ArmyPlaceModes.EnableOwnPlayerLocation);
                }
            }
        }
    }

    // A loaded map applies the stored group status and the stored orders after activation and
    // before the loaded-map start. Day 0 builds the order itself. The emulation switch leaves
    // the activation order in place.
    private void ApplyStoredMembers()
    {
        if (AIGroupManagerOrNull is not null)
        {
            AIGroupCollection groups = AIGroupManager.Groups;
            for (int index = 0; index < groups.Count; index++)
            {
                groups[index].ApplyStoredLoad();
            }
        }

        HeroControlOrNull?.ApplyStoredLoad();
        UnitControlOrNull?.ApplyStoredLoad();
        for (int index = 0; index < Players.Count; index++)
        {
            Player player = Players.GetPlayers(index);
            player.ApplyStoredLoad();
            for (int armyIndex = player.Armies.Count - 1; armyIndex >= 0; armyIndex--)
            {
                player.Armies[armyIndex].ApplyStoredLoad();
            }
        }

        for (int index = 0; index < StructureControl.GetCount(); index++)
        {
            (StructureControl[index] as Dungeon)?.ReleaseItemsOfExploredDungeon();
        }
    }

    // AoWHSMap.PAS:2326
    public override bool CreateNewMap(NewHexSpriteMapSettings settings) => base.CreateNewMap(settings);

    // AoWHSMap.PAS:3130
    public override int ChangeTerrain(EngineObject? mapObject, int X, int Y, int L, int radius, int terrainType)
    {
        RandSeed = GetEngine().StrategicMap.Random(16777215);
        return base.ChangeTerrain(mapObject, X, Y, L, radius, terrainType);
    }

    // AoWHSMap.PAS:3137
    public override int ChangeTerrain(EngineObject? mapObject, int X, int Y, int L, int radius, ChangeTerrainProc changeTerrainProc, TerrainChangedProc? terrainChangedProc)
    {
        RandSeed = GetEngine().StrategicMap.Random(16777215);
        return base.ChangeTerrain(mapObject, X, Y, L, radius, changeTerrainProc, terrainChangedProc);
    }

    // AoWHSMap.PAS:2983
    public override void DrawDynamicScene(ref LockedSurface lockedSurface)
    {
        base.DrawDynamicScene(ref lockedSurface);
        DrawFog(lockedSurface);
        if (ShowGrid)
        {
            DrawGrid(lockedSurface);
        }

        SelectedArmy.ShowMovePaths(lockedSurface);
        TargetSelection.ShowSelection(ViewPixelX, ViewPixelY, lockedSurface);
        if (Mouse.SelectionRectangle.Left != -1)
        {
            DrawSelectionRectangle(ViewPixelX, ViewPixelY, R: Mouse.SelectionRectangle, lockedSurface);
        }
    }

    // AoWHSMap.PAS:2568
    public override void NewFrame()
    {
        base.NewFrame();
        if (Status.Contains(HexSpriteMapStatuses.Activated))
        {
            PlayerControl.NewFrame();
            PlayerCommunicator.Process();
            if (!HeadlessHooks.SuppressAI && CombatMap is null && GameStatus != StrategicMapGameStatus.Terminated)
            {
                AIExecutor.Process();
            }

            TokenManager.Process();
            UpdateCursor();
            UpdateExecuteEventLogDelay();
            UpdateTurnTimeBeep();
            UpdateEffects();
            CombatMap? combatMap = CombatMap;
            combatMap?.NewFrame();
        }
    }

    // AoWHSMap.PAS:1554
    public override void SetSeatedPlayer(PlayerId? player) => PlayerControl.SetSeatedPlayer(player);

    // AoWHSMap.PAS:1887
    public void TriggerCombatEvent(Battle combat)
    {
        EventHandler<BattleEventArgs>? handlers = CombatTriggered;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(CombatTriggered));
        handlers?.Invoke(this, e: new BattleEventArgs(combat));
    }

    // AoWHSMap.PAS:1892
    public void TriggerGameTerminatedEvent()
    {
        GameStatus = StrategicMapGameStatus.Terminated;
        GameEnded?.Invoke(this, e: EventArgs.Empty);
    }

    // AoWHSMap.PAS:2012
    public void TriggerPlayerTerminatedEvent(PlayerId? player)
    {
        EventHandler<PlayerIndexEventArgs>? handlers = PlayerTerminated;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(PlayerTerminated));
        handlers?.Invoke(this, e: new PlayerIndexEventArgs((sbyte)PlayerIdExtensions.ToOriginal(player)));
    }

    // AoWHSMap.PAS:2586
    public void StartNewMap()
    {
        TurnOrder.Clear();
        if (TurnOrderMode == StrategicMapTurnOrderMode.Fixed)
        {
            for (int i = 0, last = Players.Count - 1; i <= last; i++)
            {
                TurnOrder.Add(i.TruncateToByte());
            }
        }

        if (TurnOrderMode == StrategicMapTurnOrderMode.Random)
        {
            GenerateNewTurnOrder();
        }

        for (int i = 0, last = Players.Count - 1; i <= last; i++)
        {
            Player? players = Players.GetPlayers(i);
            Players.GetPlayers(i).SetGems(players.InitialGold);
            Player? fPlayersPlayers = Players.GetPlayers(i);
            Players.GetPlayers(i).MagicControl.SetMana(fPlayersPlayers.MagicControl.ExternalMana);
            switch (Players.GetPlayers(i).PlayerType)
            {
                case PlayerType.Cpu4:
                    Player? players2 = Players.GetPlayers(i);
                    Players.GetPlayers(i).SetGems(players2.Gems + 250);
                    Player? players3 = Players.GetPlayers(i);
                    Players.GetPlayers(i).MagicControl.SetMana(players3.MagicControl.Mana + 250);
                    break;
                case PlayerType.Cpu5:
                    Player? players4 = Players.GetPlayers(i);
                    Players.GetPlayers(i).SetGems(players4.Gems + 500);
                    Player? players5 = Players.GetPlayers(i);
                    Players.GetPlayers(i).MagicControl.SetMana(players5.MagicControl.Mana + 500);
                    break;
                case PlayerType.Human:
                case PlayerType.Cpu1:
                case PlayerType.Cpu2:
                case PlayerType.Cpu3:
                case PlayerType.Independent:
                case PlayerType.Free:
                default:
                    break;
            }
        }

        PlayerControl.StartNewMap();
    }

    /// <summary>
    /// Rebuilds fog for the player who is seated. A load attaches under the constructor seat,
    /// so the plane holds that seat's sight. With the emulation switch off, this forgets every
    /// remembered radius, clears each level and runs the visibility walk for the current seat.
    /// The switch keeps the constructor-seat plane.
    /// </summary>
    internal bool PreserveExploredDuringFogRebuild { get; private set; }

    public void RebuildSeatedFog()
    {
        if (GateSwitches.EmulateOriginalBugs || MapContainerOrNull is null)
        {
            return;
        }

        PreserveExploredDuringFogRebuild = true;
        try
        {
            ISeatedPlayerView.WalkForgetRememberedUnfogBelow(this);
            for (int level = 0, last = MapContainer.LevelCount - 1; level <= last; level++)
            {
                MapContainer.GetMapLevel(level).ResetFog();
            }

            if (!Status.Contains(HexSpriteMapStatuses.Destroying))
            {
                using HeldLock mapChangedLock = LockMapChangedEventUntilRedraw();
                ISeatedPlayerView.WalkUpdateVisibilityBelow(this);
            }

            ISeatedPlayerView.WalkUpdateForSeatedPlayerBelow(MapContainer);
            ISeatedPlayerView.WalkUpdateVisibleForSeatedPlayerBelow(MapContainer);
        }
        finally
        {
            PreserveExploredDuringFogRebuild = false;
        }
    }

    // AoWHSMap.PAS:2615
    public void StartLoadedMap()
    {
        HeadlessHooks.BeforeStartLoadedMap?.Invoke(this);
        if (!GateSwitches.EmulateOriginalBugs)
        {
            UnitControlOrNull?.RefreshStrengthCaches();
            for (int index = Players.Count - 1; index >= 0; index--)
            {
                Players.GetPlayers(index).RefreshCropIncome();
            }
        }

        if (HeadlessHooks.TryResumeLoadedMap?.Invoke(this) != true)
        {
            PlayerControl.StartLoadedMap();
        }
    }

    // AoWHSMap.PAS:1996
    public void TriggerExecuteEventLog(EventLog log, bool immediate, ExecuteDoneEvent? done)
    {
        ExecuteEventLogInfo info = default;
        info.Log = log;
        info.Done = done;
        info.Immediate = immediate;
        if (!immediate)
        {
            info.Seat = SeatedPlayer;
            info.WasSeatPlaying = IsPlaying(SeatedPlayer);
            _ = log.AddRef();
            _executeEventLogCallBacks.Add(info);
            if (AILockCount == 0)
            {
                ExecuteNextEventLog();
            }
        }
        else
        {
            ShowImmediateEventLog(info);
        }
    }

    // TriggerExecuteEventLog for a done callback that takes the log's own class. The compiler infers TLog
    // from the log, so the callback and the log it is registered for have the same class.
    public void TriggerTypedExecuteEventLog<TLog>(TLog log, bool immediate, Action<TLog> done) where TLog : EventLog
    {
        ExecuteDoneEvent? callback = null;
        if (done is not null)
        {
            // Issue 520 (docs/specs/deviations.md section 24): ClearExecuteEventLogBuffer passes this log
            // to its own callback, so the cast holds.
            callback = stored => done((TLog)stored);
        }

        TriggerExecuteEventLog(log, immediate: immediate, done: callback);
    }

    // AoWHSMap.PAS:1476
    public void SynchronizeBegin() => _synchronizeCount += 1;

    // AoWHSMap.PAS:1481
    public void SynchronizeEnd() => _synchronizeCount -= 1;

    /// <summary>Synchronizes the map until the holder is disposed.</summary>
    public HeldLock Synchronize()
    {
        SynchronizeBegin();
        return new HeldLock("synchronized section", release: SynchronizeEnd);
    }

    // AoWHSMap.PAS:1486
    public bool Synchronized => _synchronizeCount != 0 || TokenManager.TokenExecutor.Executing || Status.Contains(HexSpriteMapStatuses.Editting);

    // A combat replay keeps RandSeed and DefendersSeed on one private stream. Other synchronized
    // draws restart from DefendersSeed before each call.
    internal bool ReplaySeedContinuation { get; set; }

    // AoWHSMap.PAS:1509
    public void PlayerDisconnected(PlayerId? player) => PlayerControl.PlayerDisconnected(player);

    // AoWHSMap.PAS:1514
    public void PlayerConnectionLost() => PlayerControl.ConnectionLost();

    // AoWHSMap.PAS:1525
    public StrategicMapIndependentAIMode IndependentAIMode
    {
        get
        {
            StrategicMapIndependentAIMode result = _independentAIMode;
            StrategicMap strategicMap = GetEngine().StrategicMap;
            return !strategicMap.Status.Contains(HexSpriteMapStatuses.Editting) && strategicMap.GlobalMagicControl.ActiveEnchantments.Contains(GlobalEnchantmentTypes.FireMastery)
                ? result == StrategicMapIndependentAIMode.Off ? StrategicMapIndependentAIMode.Normal : StrategicMapIndependentAIMode.Aggressive
                : result;
        }
    }

    // AoWHSMap.PAS:1534
    public bool SaveGame(string fileName)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.SeatedPlayer is null)
        {
            return false;
        }

        string expanded;
        try
        {
            expanded = ExpandFileName(fileName);
        }
        catch (Exception error) when (error is ArgumentException or UnauthorizedAccessException or NotSupportedException or PathTooLongException)
        {
            FileBoundary.RecordRefusedWrite(fileName, profile: GameProfile.WorldMap, error: error);
            throw new GameFileErrorException(FileBoundary.LastFailure!);
        }

        // The initialize step below sets it.
        TokenControl eventValueControl = null!;
        SaveGameTokenEvent eventValue = RefCountedInitialization.Run(
            () => new SaveGameTokenEvent(null),
            initialize: built =>
            {
                built.Holder = CreationHolder();
                built.FileName = expanded;
                eventValueControl = strategicMap.TokenManager.GetTokenControl(strategicMap.SeatedPlayer);
            });
        RefCountedInitialization.HandOffAndRelease(eventValue, handOff: () => eventValueControl.AddEvent(eventValue));
        return true;
    }

    // AoWHSMap.PAS:1559
    public bool TerrainVisible(int X, int Y, int L, int radius)
    {
        // The original has the test the wrong way round: with exploration on, every hex counts as seen
        // (deviations.md section 147). Visible and its siblings test it as the port does.
        StrategicMap strategicMap = GetEngine().StrategicMap;
        bool result = GateSwitches.EmulateOriginalBugs ? strategicMap.ExplorationEnabled : !strategicMap.ExplorationEnabled;
        MapLevel mapLevel = MapContainer.GetMapLevel(L);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, X, Y, radius: 0);
        while (walk.Radius <= radius && !result)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                MapField field = mapLevel.GetField(walk.X, walk.Y);
                result = field.GetExplored(strategicMap.SeatedPlayer);
            }

            if (!result)
            {
                HexNumberWalkData.WalkToNextHexNumber(ref walk);
            }
        }

        return result;
    }

    // AoWHSMap.PAS:1580
    public bool Visible(int X, int Y, int L, int radius)
    {
        bool result = false;
        MapLevel mapLevel = MapContainer.GetMapLevel(L);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, X, Y, radius: 0);
        while (walk.Radius <= radius && !result)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                MapField field = mapLevel.GetField(walk.X, walk.Y);
                result = (field.FogCount != 0 || !GetEngine().StrategicMap.FogEnabled) && (field.GetExplored(GetEngine().StrategicMap.SeatedPlayer) || !GetEngine().StrategicMap.ExplorationEnabled);
            }

            if (!result)
            {
                HexNumberWalkData.WalkToNextHexNumber(ref walk);
            }
        }

        return result;
    }

    // AoWHSMap.PAS:1602
    public bool WatchingTerrain(int X, int Y, int L, int radius)
    {
        bool result = false;
        MapLevel mapLevel = MapContainer.GetMapLevel(L);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, X, Y, radius: 0);
        while (walk.Radius <= radius && !result)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                MapField field = mapLevel.GetField(walk.X, walk.Y);
                StrategicMap strategicMap = GetEngine().StrategicMap;
                result = (field.GetExplored(strategicMap.SeatedPlayer) || !strategicMap.ExplorationEnabled) && Viewing(walk.X, walk.Y, L);
            }

            if (!result)
            {
                HexNumberWalkData.WalkToNextHexNumber(ref walk);
            }
        }

        return result;
    }

    // AoWHSMap.PAS:1624
    public bool Watching(int X, int Y, int L, int radius)
    {
        bool result = false;
        MapLevel mapLevel = MapContainer.GetMapLevel(L);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, X, Y, radius: 0);
        while (walk.Radius <= radius && !result)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                MapField field = mapLevel.GetField(walk.X, walk.Y);
                result = (field.FogCount != 0 || !GetEngine().StrategicMap.FogEnabled) && (field.GetExplored(GetEngine().StrategicMap.SeatedPlayer) || !GetEngine().StrategicMap.ExplorationEnabled) && Viewing(walk.X, walk.Y, L);
            }

            if (!result)
            {
                HexNumberWalkData.WalkToNextHexNumber(ref walk);
            }
        }

        return result;
    }

    // AoWHSMap.PAS:1647
    public bool ValidateTerrainObservation(PlayerId? player, int X, int Y, int L, int radius)
    {
        bool result;
        if (ShowIndependentMoves && player != GetEngine().StrategicMap.SeatedPlayer)
        {
            result = false;
            MapLevel mapLevel = MapContainer.GetMapLevel(L);
            HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, X, Y, radius: 0);
            while (walk.Radius <= radius && !result)
            {
                int wx = walk.X;
                if (wx >= 0 && walk.Y >= 0 && wx < mapLevel.Width && walk.Y < mapLevel.Height)
                {
                    MapField field = mapLevel.GetField(wx, walk.Y);
                    StrategicMap strategicMap = GetEngine().StrategicMap;
                    result = field.GetExplored(strategicMap.SeatedPlayer) || !strategicMap.ExplorationEnabled;
                }

                if (!result)
                {
                    HexNumberWalkData.WalkToNextHexNumber(ref walk);
                }
            }

            if (result)
            {
                MakeVisible(walk.X, walk.Y, L, radius: 3);
            }
        }
        else
        {
            return false;
        }

        return result;
    }

    // AoWHSMap.PAS:1704. Nothing in the port calls this. A lock ends by disposing its holder.
    public void UnlockGameOverEventCallback()
        => throw new InvalidOperationException("A game over lock ends by disposing its holder.");

    // AoWHSMap.PAS:1709
    public bool SelectNextHero()
    {
        Player? player = Players.GetPlayers(SeatedPlayer);
        if (player.Armies.Count != 0)
        {
            int left = player.Armies.Count;
            int i = player.HeroJoinDay;
            if (i < 0 || i >= player.Armies.Count)
            {
                i = 0;
            }

            while (true)
            {
                i += 1;
                left -= 1;
                if (i == player.Armies.Count)
                {
                    i = 0;
                }

                if (left == 0 || player.Armies.GetArmy(i).Hero(255, types: HeroTypes.Hero | HeroTypes.Leader | HeroTypes.HeroLeader | HeroTypes.Merchant) is not null)
                {
                    break;
                }
            }

            if (player.Armies.GetArmy(i).Hero(255, types: HeroTypes.Hero | HeroTypes.Leader | HeroTypes.HeroLeader | HeroTypes.Merchant) is not null)
            {
                Army army = Players.GetPlayers(SeatedPlayer).Armies.GetArmy(i);
                CenterViewTo(army.Location.X, army.Location.Y, army.Location.MapLevel);
                Selection.UnselectLocation();
                HexGeometry.HexToPixel(army.Location.X, army.Location.Y, out int pixelX, out int pixelY);
                Selection.SelectLocation(pixelX, pixelY, mapLevel: army.Location.MapLevel);
                player.HeroJoinDay = i;
            }
            else
            {
                Selection.UnselectLocation();
            }
        }

        return true;
    }

    // AoWHSMap.PAS:1741
    public bool SelectNextArmy()
    {
        Player? player = Players.GetPlayers(SeatedPlayer);
        if (player.Armies.Count != 0)
        {
            int left = player.Armies.Count;
            int i = player.BaseHeroJoinDay;
            if (i < 0 || i >= player.Armies.Count)
            {
                i = 0;
            }

            while (true)
            {
                i += 1;
                left -= 1;
                if (i == player.Armies.Count)
                {
                    i = 0;
                }

                if (left == 0 || (player.Armies.GetArmy(i).MovePoints(255) > 1 && (player.Armies.GetArmy(i).UserMode & (ArmyUserModes.Guard | ArmyUserModes.TurnDone)) == ArmyUserModes.None))
                {
                    break;
                }
            }

            if (player.Armies.GetArmy(i).MovePoints(255) > 1 && (player.Armies.GetArmy(i).UserMode & (ArmyUserModes.Guard | ArmyUserModes.TurnDone)) == ArmyUserModes.None)
            {
                Army army = Players.GetPlayers(SeatedPlayer).Armies.GetArmy(i);
                CenterViewTo(army.Location.X, army.Location.Y, army.Location.MapLevel);
                Selection.UnselectLocation();
                HexGeometry.HexToPixel(army.Location.X, army.Location.Y, out int pixelX, out int pixelY);
                Selection.SelectLocation(pixelX, pixelY, mapLevel: army.Location.MapLevel);
                player.BaseHeroJoinDay = i;
            }
            else
            {
                Selection.UnselectLocation();
            }
        }

        return true;
    }

    // AoWHSMap.PAS:1775
    public bool SelectPreviousArmy()
    {
        Player? player = Players.GetPlayers(SeatedPlayer);
        if (player.Armies.Count != 0)
        {
            int i = player.BaseHeroJoinDay;
            if (i < 0 || i >= player.Armies.Count)
            {
                i = 0;
            }

            int left = player.Armies.Count;
            while (true)
            {
                i -= 1;
                left -= 1;
                if (i < 0)
                {
                    i = player.Armies.Count - 1;
                }

                if (left == 0 || (player.Armies.GetArmy(i).MovePoints(255) > 1 && (player.Armies.GetArmy(i).UserMode & (ArmyUserModes.Guard | ArmyUserModes.TurnDone)) == ArmyUserModes.None))
                {
                    break;
                }
            }

            if (player.Armies.GetArmy(i).MovePoints(255) > 1 && (player.Armies.GetArmy(i).UserMode & (ArmyUserModes.Guard | ArmyUserModes.TurnDone)) == ArmyUserModes.None)
            {
                Army army = Players.GetPlayers(SeatedPlayer).Armies.GetArmy(i);
                CenterViewTo(army.Location.X, army.Location.Y, army.Location.MapLevel);
                Selection.UnselectLocation();
                HexGeometry.HexToPixel(army.Location.X, army.Location.Y, out int pixelX, out int pixelY);
                Selection.SelectLocation(pixelX, pixelY, mapLevel: army.Location.MapLevel);
                player.BaseHeroJoinDay = i;
            }
            else
            {
                Selection.UnselectLocation();
            }
        }

        return true;
    }

    // AoWHSMap.PAS:1809
    public void NotifySeatedPlayerChanged()
    {
        Selection.UnselectAll();
        ISeatedPlayerView.WalkUpdateForSeatedPlayerBelow(MapContainer);
        ISeatedPlayerView.WalkUpdateVisibleForSeatedPlayerBelow(MapContainer);
        EventHandler? handlers = SeatedPlayerChanged;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(SeatedPlayerChanged));
        handlers?.Invoke(this, e: EventArgs.Empty);
        ShowMessage("");
    }

    // AoWHSMap.PAS:1822
    public HeldLock BeginUnitUpdate()
    {
        _unitUpdateCount += 1;
        return new HeldLock("unit update", release: EndUnitUpdate);
    }

    // AoWHSMap.PAS:1827
    public void EndUnitUpdate()
    {
        _unitUpdateCount -= 1;
        if (_unitUpdateCount == 0)
        {
            NotifyUnitChanged(null);
        }
    }

    // AoWHSMap.PAS:1833
    public void NotifyUnitChanged(Troop? troop)
    {
        if (_unitUpdateCount == 0)
        {
            _unitChangedEventsStore.Raise(this, e: new TroopEventArgs(troop));
        }
    }

    // AoWHSMap.PAS:1838
    public void NotifyUnitDestroyed(Troop troop)
    {
        if (!GetEngine().StrategicMap.Status.Contains(HexSpriteMapStatuses.Destroying))
        {
            EventHandler<TroopEventArgs>? handlers = UnitDestroyed;
            EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(UnitDestroyed));
            handlers?.Invoke(this, e: new TroopEventArgs(troop));
        }
    }

    // AoWHSMap.PAS:1844
    public void BeginArmyUpdate() => _armyUpdateCount += 1;

    // AoWHSMap.PAS:1849
    public void EndArmyUpdate()
    {
        _armyUpdateCount -= 1;
        if (_armyUpdateCount == 0)
        {
            NotifyArmyChanged(null);
        }
    }

    // AoWHSMap.PAS:1855
    public void NotifyArmyChanged(Army? army)
    {
        if (_armyUpdateCount == 0)
        {
            EventHandler<ArmyEventArgs>? handlers = ArmyChanged;
            EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(ArmyChanged));
            handlers?.Invoke(this, e: new ArmyEventArgs(army));
        }
    }

    // AoWHSMap.PAS:1860
    public void NotifyArmyDestroyed(Army army)
        // TArmy.Destroy passes its Self pointer
        => ArmyDestroyed?.Invoke(this, e: new ArmyEventArgs(army));

    // AoWHSMap.PAS:1866
    public void BeginStructureUpdate() => _structureUpdateCount += 1;

    // AoWHSMap.PAS:1871
    public void EndStructureUpdate()
    {
        _structureUpdateCount -= 1;
        if (_structureUpdateCount == 0)
        {
            NotifyStructureChanged(null);
        }
    }

    // AoWHSMap.PAS:1877
    public void NotifyStructureChanged(Structure? structure)
    {
        if (_structureUpdateCount == 0)
        {
            EventHandler<StructureEventArgs>? handlers = StructureChanged;
            EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(StructureChanged));
            handlers?.Invoke(this, e: new StructureEventArgs(structure));
        }
    }

    // AoWHSMap.PAS:1882
    public void NotifyStructureDestroyed(Structure structure)
    {
        EventHandler<StructureEventArgs>? handlers = StructureDestroyed;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(StructureDestroyed));
        handlers?.Invoke(this, e: new StructureEventArgs(structure));
    }

    // AoWHSMap.PAS:1898
    public void ExecuteExitGame()
    {
        ExitPending = true;
        EventHandler? handlers = ExitingGame;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(ExitingGame));
        handlers?.Invoke(this, e: EventArgs.Empty);
    }

    // The unmodified game sets ExitPending before a load. A failed load leaves that game, so the
    // next frame stays there and the player can read the error.
    internal void RecallExit() => ExitPending = false;

    // AoWHSMap.PAS:1904
    public void ExitGame(ExitGameMode mode, ExitGameCallBack? done)
    {
        if (!ExitPending)
        {
            PlayerControl playerControl = PlayerControl;
            if (playerControl is not null)
            {
                playerControl.ExitGame(mode, done);
            }
            else
            {
                ExecuteExitGame();
                done?.Invoke(mode, Exited: true);
            }
        }
        else
        {
            done?.Invoke(mode, Exited: true);
        }
    }

    // AoWHSMap.PAS:1921
    public void TriggerEndTurnEvent(PlayerId? player)
    {
        EventHandler<PlayerIndexEventArgs>? handlers = TurnEnded;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(TurnEnded));
        handlers?.Invoke(this, e: new PlayerIndexEventArgs((sbyte)PlayerIdExtensions.ToOriginal(player)));
    }

    // AoWHSMap.PAS:1926
    // Issue 520 (docs/specs/deviations.md section 24): each callback receives its own log. The original
    // passed the next record's log, and a one-item queue read the slot past Count.
    // Each callback runs and each log is released. The caller ends a turn, so a failure goes to the log file and
    // the turn ends. The original stops at the first callback and keeps every log (docs/specs/deviations.md section 240).
    public void ClearExecuteEventLogBuffer()
    {
        if (GateSwitches.EmulateOriginalBugs)
        {
            while (_executeEventLogCallBacks.GetCount() > 0)
            {
                ExecuteEventLogInfo info = _executeEventLogCallBacks.GetItem(0);
                if (info.Done is not null)
                {
                    info.Done(info.Log);
                }

                _executeEventLogCallBacks.Delete(0);
            }

            return;
        }

        while (_executeEventLogCallBacks.GetCount() > 0)
        {
            ExecuteEventLogInfo info = _executeEventLogCallBacks.GetItem(0);
            _executeEventLogCallBacks.Delete(0);
            RunLogged("event log callback", action: () => info.Done?.Invoke(info.Log));
            RunLogged("event log release", action: () => _ = info.Log.Release());
        }

        static void RunLogged(string name, Action action)
        {
            try
            {
                action();
            }
            catch (Exception error)
            {
                HostLog.Fallback(RtlHost.Logger, error: error, location: $"ClearExecuteEventLogBuffer, {name}");
            }
        }
    }

    // AoWHSMap.PAS:1937
    [SuppressMessage("Reliability", "AOW0006:A raised count is given back in a finally block or by a holder", Justification = "The lock stays until the window that ShowEventLog opens is done, and ShowEventLog gives it back when the window fails.")]
    public void ExecuteNextEventLog()
    {
        // The lock covers the completed entries too, so an entry that their callbacks add only joins the queue.
        AILockCount += 1;
        int index;
        try
        {
            index = SkipPassedEventLogs();
        }
        catch
        {
            // A callback failed. The queue goes on when the delay ends.
            SetExecuteEventLogDelay(2);
            AILockCount -= 1;
            throw;
        }

        if (index == -1)
        {
            AILockCount -= 1;
            return;
        }

        ShowEventLog(index);
    }

    // AoWHSMap.PAS:1950
    public void SetExecuteEventLogDelay(int value)
    {
        if (_executeEventLogDelay == 0)
        {
            _executeEventLogDelay = value;
            LockExecuteEventLog();
        }
        else
        {
            if (value > _executeEventLogDelay)
            {
                _executeEventLogDelay = value;
            }
        }
    }

    // AoWHSMap.PAS:1960
    public void UpdateExecuteEventLogDelay()
    {
        if (_executeEventLogDelay != 0)
        {
            _executeEventLogDelay -= 1;
            if (_executeEventLogDelay == 0)
            {
                UnlockExecuteEventLog();
            }
        }
    }

    // AoWHSMap.PAS:1969
    private void ExecuteEventLogDone(EventLogShowing showing)
    {
        try
        {
            int index = _executeEventLogCallBacks.FindShowing(showing);
            if (index != -1)
            {
                ref ExecuteEventLogInfo info = ref _executeEventLogCallBacks.GetItem(index);
                if (_isBattleHidingWindows && info.Log.ReopensAfterBattle)
                {
                    info.Showing = null;
                }
                else
                {
                    CompleteEventLog(index);
                }
            }
        }
        finally
        {
            SetExecuteEventLogDelay(2);
            UnlockExecuteEventLog();
        }
    }

    // AoWHSMap.PAS:1985
    public void LockExecuteEventLog() => AILockCount += 1;

    // AoWHSMap.PAS:1990
    public void UnlockExecuteEventLog()
    {
        AILockCount -= 1;
        if (AILockCount == 0)
        {
            ExecuteNextEventLog();
        }
    }

    // AoWHSMap.PAS:2018
    public void GameOverEventHandled(PlayerId? player) => PlayerControl.GameOverEventHandled(player);

    // AoWHSMap.PAS:2024
    public void ExecuteGameOverEvent(GameOverEventLog eventValue)
    {
        for (int i = 1, last = GetEngine().StrategicMap.Players.Count - 1; i <= last; i++)
        {
            Player? player = GetEngine().StrategicMap.Players.GetPlayers(i);
            if (i == PlayerIdExtensions.ToOriginal(eventValue.Player) || player.GameOverStatus == GameOverStatus.None)
            {
                GameOverEventLog log = eventValue.Copy<GameOverEventLog>(GetEngine());
                RefCountedInitialization.HandOffAndRelease(log, handOff: () =>
                {
                    if (_gameOverLockCount == 0)
                    {
                        player.EventLogbook.AddEvent(log);
                        if (i == PlayerIdExtensions.ToOriginal(GetEngine().StrategicMap.SeatedPlayer))
                        {
                            _ = log.Execute(false, trigger: ExecuteTrigger.Event, done: null);
                        }
                    }
                    else
                    {
                        log.TargetPlayer = PlayerId.FromOriginal((sbyte)i);
                        _executeEventLogBuffer.AddEvent(log);
                    }
                });
            }
        }
    }

    // AoWHSMap.PAS:2052. Dispose of the holder calls this. The flush runs at zero.
    // A flush that throws while another exception is in flight is logged, and that
    // exception continues. A flush that throws on its own leaves.
    internal void ReleaseGameOverEventLock()
    {
        _gameOverLockCount -= 1;
        if (_gameOverLockCount != 0)
        {
            return;
        }

        TeardownSequence.RunRelease(name: "game over lock", release: FlushStoredGameOverEvents);
    }

    private void FlushStoredGameOverEvents()
    {
        while (_executeEventLogBuffer.Count != 0)
        {
            // ExecuteGameOverEvent stores only game over logs in this buffer.
            GameOverEventLog stored = _executeEventLogBuffer.GetChild<GameOverEventLog>(0);
            sbyte player = (sbyte)PlayerIdExtensions.ToOriginal(stored.TargetPlayer);
            EventLog log = stored.Copy<EventLog>(GetEngine());
            RefCountedInitialization.HandOffAndRelease(log, handOff: () =>
            {
                GetEngine().StrategicMap.Players.GetPlayers(player).EventLogbook.AddEvent(log);
                if (player == PlayerIdExtensions.ToOriginal(GetEngine().StrategicMap.SeatedPlayer))
                {
                    _ = log.Execute(false, trigger: ExecuteTrigger.Event, done: null);
                }
            });
            EventLog events = _executeEventLogBuffer.GetEvents(0);
            _executeEventLogBuffer.RemoveEvent(events);
        }
    }

    // AoWHSMap.PAS:2071
    public GameOverEventLock LockGameOverEvent()
    {
        _gameOverLockCount += 1;
        return new GameOverEventLock(this);
    }

    // AoWHSMap.PAS:2077
    public void GameOver(PlayerId? player, GameOverStatus status)
    {
        if (PlayerIdExtensions.ToOriginal(player) > 0 && Status.Contains(HexSpriteMapStatuses.Activated) && !Status.Contains(HexSpriteMapStatuses.Editting) && !Status.Contains(HexSpriteMapStatuses.Destroying))
        {
            PlayerControl.GameOver(player, status);
        }
    }

    // AoWHSMap.PAS:2085
    public void VerifyAddOnPacks()
    {
    }

    // AoWHSMap.PAS:2088
    public bool ValidateMap(DelphiStringCollection messages)
    {
        MapValidationReport report = new(messages);
        IMapValidation.WalkValidateMapBelow(GetEngine().StrategicMap, report: report);
        bool result = !report.HasFailed;
        _ = messages.Add(result ? AbilityRules.TranslateResourceString(GetEngine(), S: s_mapSuccessfullyValidatedText) : AbilityRules.TranslateResourceString(GetEngine(), S: s_mapValidationFailedText));

        return result;
    }

    // AoWHSMap.PAS:2261
    public void InitializeMapLevel(int level)
    {
        // The engine activates a map before it gets its levels.
        HexControl control = Engine!.GamePack.HexControl;
        if (level == 0)
        {
            for (int x = 6, last = MapContainer.Width - 7; x <= last; x++)
            {
                for (int y = 6, lastY = MapContainer.Height - 7; y <= lastY; y++)
                {
                    _ = control.Place(MapContainer, x.TruncateToSByte(), y.TruncateToSByte(), L: 0, terrainType: 0);
                }
            }
        }
        else
        {
            for (int x = 1, last = MapContainer.Width - 7; x <= last; x++)
            {
                for (int y = 1, lastY = MapContainer.Height - 7; y <= lastY; y++)
                {
                    _ = control.Place(MapContainer, x.TruncateToSByte(), y.TruncateToSByte(), L: level.TruncateToSByte(), terrainType: 7);
                }
            }
        }

        for (int x = 0, last = MapContainer.Width - 1; x <= last; x++)
        {
            for (int y = 0; y <= 5; y++)
            {
                _ = control.Place(MapContainer, x.TruncateToSByte(), y.TruncateToSByte(), L: level.TruncateToSByte(), terrainType: 15);
            }

            for (int y = MapContainer.Height - 6, lastY = MapContainer.Height - 1; y <= lastY; y++)
            {
                _ = control.Place(MapContainer, x.TruncateToSByte(), y.TruncateToSByte(), L: level.TruncateToSByte(), terrainType: 15);
            }
        }

        for (int y = 6, lastY = MapContainer.Height - 7; y <= lastY; y++)
        {
            for (int x = 0; x <= 5; x++)
            {
                _ = control.Place(MapContainer, x.TruncateToSByte(), y.TruncateToSByte(), L: level.TruncateToSByte(), terrainType: 15);
            }

            for (int x = MapContainer.Width - 6, last = MapContainer.Width - 1; x <= last; x++)
            {
                _ = control.Place(MapContainer, x.TruncateToSByte(), y.TruncateToSByte(), L: level.TruncateToSByte(), terrainType: 15);
            }
        }
    }

    // AoWHSMap.PAS:2332
    public void NotifyPlayerChanged(int X, int Y, int L, int radius)
    {
        MapLevel mapLevel = MapContainer.GetMapLevel(L);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, X, Y, radius: 0);
        while (walk.Radius <= radius)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                mapLevel.GetField(walk.X, walk.Y).NotifyPlayerChanged(walk.Radius);
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }
    }

    // AoWHSMap.PAS:2359
    public void UpdatePlayerSeen(PlayerId? player, int X, int Y, int L, int sightRadius, int radius)
    {
        bool seenAlways = false;
        MapLevel mapLevel = MapContainer.GetMapLevel(L);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, X, Y, radius: 0);
        while (walk.Radius <= sightRadius || walk.Radius <= radius)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                MapField field = mapLevel.GetField(walk.X, walk.Y);
                if (field.HasOwner)
                {
                    // The original sets the flag inside the radius and never clears it (deviations.md section 126).
                    seenAlways = walk.Radius <= radius || (seenAlways && GateSwitches.EmulateOriginalBugs);

                    PlayerId? seenPlayer = field.Ask<IFieldOwner, PlayerId>((owner, visit) => owner.GetPlayerSeen(visit, seenAlways: seenAlways));
                    if (seenPlayer is { } otherPlayer && otherPlayer != player)
                    {
                        StrategicMap strategicMap = GetEngine().StrategicMap;
                        strategicMap.Players.GetPlayers(player).PlayerSeen(otherPlayer);
                        for (int i = 0, last = Players.Count - 1; i <= last; i++)
                        {
                            if (i != PlayerIdExtensions.ToOriginal(player) && Players.GetDiplomaticRelation(player, otherPlayer: PlayerId.FromOriginal((sbyte)i)) == DiplomaticRelation.Alliance)
                            {
                                strategicMap.Players.GetPlayers(i).PlayerSeen(otherPlayer);
                            }
                        }
                    }
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }
    }

    // AoWHSMap.PAS:2395
    public void NotifyPlayerChanged(int X, int Y, int L) => NotifyPlayerChanged(X, Y, L, radius: 12);

    // AoWHSMap.PAS:2401
    public bool VisibleForPlayer(int X, int Y, int level, PlayerId? player)
    {
        MapLevel mapLevel = MapContainer.GetMapLevel(level);
        PlayerId? normalizedPlayer = player.NormalizeOptional();
        if (PlayerIdExtensions.ToOriginal(normalizedPlayer) >= 0)
        {
            HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, X, Y, radius: 0);
            while (walk.Radius <= 12)
            {
                if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
                {
                    if (mapLevel.GetField(walk.X, walk.Y).SeesFor(normalizedPlayer, radius: walk.Radius))
                    {
                        return true;
                    }
                }

                HexNumberWalkData.WalkToNextHexNumber(ref walk);
            }

            return false;
        }
        else
        {
            return false;
        }
    }

    // AoWHSMap.PAS:2434
    public bool FoggedForPlayer(int X, int Y, int L, PlayerId? player)
    {
        MapLevel mapLevel = MapContainer.GetMapLevel(L);
        if (!ExplorationEnabled || mapLevel.GetField(X, Y).GetExplored(player))
        {
            if (FogEnabled)
            {
                if (player != GetEngine().StrategicMap.SeatedPlayer)
                {
                    PlayerId? normalizedPlayer = player.NormalizeOptional();
                    HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, X, Y, radius: 0);
                    while (walk.Radius <= 12)
                    {
                        if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
                        {
                            if (mapLevel.GetField(walk.X, walk.Y).SeesFor(normalizedPlayer, radius: walk.Radius))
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
                    MapField fieldValue = GetEngine().StrategicMap.MapContainer.GetField(X, Y, L);
                    return fieldValue.FogCount == 0;
                }
            }
            else
            {
                return false;
            }
        }
        else
        {
            return true;
        }
    }

    // AoWHSMap.PAS:2474
    public void MouseMoved(object? sender, EventArgs e)
    {
        // The original tests Xhx only and with Yhx -1 read memory before the field block. The
        // port treats that point as off the map (docs/specs/deviations.md section 80).
        if (Mouse.Capture is null && Mouse.HexX != -1 && Mouse.HexY != -1)
        {
            int hexY = Mouse.HexY;
            int hexX = Mouse.HexX;
            MapField field = MapContainer.GetField(hexX, hexY, ViewMapLevel);
            StrategicMap strategicMap = GetEngine().StrategicMap;
            if (strategicMap.ExplorationEnabled && !field.GetExplored(strategicMap.SeatedPlayer))
            {
                return;
            }

            if (!strategicMap.FogEnabled || field.FogCount != 0)
            {
                int pixelY = Mouse.PixelY;
                int pixelX = Mouse.PixelX;
                Mouse.CursorMode = Selection.CanSelectLocation(pixelX, pixelY, mapLevel: ViewMapLevel) && !Mouse.SelectingRectangle
                    ? 257
                    : 0;
            }
        }
    }

    // AoWHSMap.PAS:2490
    public void UpdateCursor()
    {
        switch (Mouse.CursorMode)
        {
            case 0:
                Mouse.Cursor = 0;
                break;
            case 257:
                Mouse.Cursor = ((Frame >>> 2) % 4) + 52;
                break;
            case 258:
                Mouse.Cursor = ((Frame >>> 2) & 1) + 49;
                break;
            case 259:
                Mouse.Cursor = ((Frame >>> 2) % 3) + 58;
                break;
            default:
                break;
        }

        Mouse.CursorVisible = Mouse.Cursor != 0;
    }

    // AoWHSMap.PAS:2502
    public void ResetSeatedPlayerView()
    {
        if (SeatedPlayer is not null)
        {
            Player? player = Players.GetPlayers(SeatedPlayer);
            MapCoordinate location;
            if (player.View.X > 0)
            {
                location = new MapCoordinate(player.View.X, player.View.Y, player.View.MapLevel);
            }
            else
            {
                player.GetLeaderLocation(out int locationX, out int locationY, L: out int locationMapLevel);
                location = new MapCoordinate((sbyte)locationX, (sbyte)locationY, (sbyte)locationMapLevel);
                if (location.X == -1)
                {
                    if (player.Armies.Count == 0)
                    {
                        location = new MapCoordinate(0, 0, 0);
                    }
                    else
                    {
                        Army army = player.Armies.GetArmy(0);
                        location = new MapCoordinate(army.Location.X, army.Location.Y, army.Location.MapLevel);
                    }
                }
            }

            CenterViewTo(location.X, location.Y, location.MapLevel);
        }
    }

    // AoWHSMap.PAS:2538
    public void Select(HexSprite sprite, bool center)
    {
        // { This eliminated copy preserves the original saved registers. }
        Selection.UnselectLocation();
        Selection.SelectLocationHexSprite(sprite);
        if (center)
        {
            int hexLevel = sprite.HexLevel;
            int hexY = sprite.HexY;
            CenterViewTo(sprite.HexX, hexY, hexLevel);
        }
    }

    // AoWHSMap.PAS:2546
    public void NotifyPlayerChanged()
    {
        EventHandler? handlers = CurrentPlayerChanged;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(CurrentPlayerChanged));
        handlers?.Invoke(this, e: EventArgs.Empty);
    }

    // AoWHSMap.PAS:2552
    public void TokenControlActivatedEvent(object? sender, EventArgs e)
    {
        if (CombatMap is null)
        {
            int player = TokenManager.TokenExecutor.ActiveTokenControlIndex;
            if (player != PlayerIdExtensions.ToOriginal(CurrentPlayer))
            {
                CurrentPlayer = PlayerId.FromOriginal((sbyte)player);
                NotifyPlayerChanged();
            }
        }
    }

    // AoWHSMap.PAS:2621
    public void SetupPlayerControl(PlayMode mode, PlayerConnectionType connection)
    {
        switch (mode)
        {
            case PlayMode.Turn:
                if (ConnectionType == PlayerConnectionType.Email)
                {
                    if (PlayerControl is not PbemPlayerControl)
                    {
                        PlayerControlOrNull?.Dispose();
                        PlayerControl = new PbemPlayerControl(null) { Holder = CreationHolder() };
                    }
                }
                else
                {
                    // { Original tests TPBEMPlayerControl even in the non-email branch. }
                    if (PlayerControl is not PbemPlayerControl)
                    {
                        PlayerControlOrNull?.Dispose();
                        PlayerControl = new TurnPlayerControl(null) { Holder = CreationHolder() };
                    }
                }

                break;
            case PlayMode.Simultaneous:
                if (PlayerControl is not SimultaneousPlayerControl)
                {
                    PlayerControlOrNull?.Dispose();
                }

                // { Original replaces an existing control without freeing it. }
                PlayerControl = new SimultaneousPlayerControl(null) { Holder = CreationHolder() };
                break;
            case PlayMode.None:
            default:
                break;
        }

        ConnectionType = connection;
        PlayMode = mode;
        PlayerControlOrNull?.Setup();
    }

    // AoWHSMap.PAS:2692
    public void ActivateMessage()
    {
        if (Day == 0)
        {
            Races.ResetDefaultRelations();
        }

        if (!Status.Contains(HexSpriteMapStatuses.Editting) && Day == 0)
        {
            ExplorationEnabled = true;
            FogEnabled = true;
        }
    }

    // AoWHSMap.PAS:2703
    public int Random(int range)
    {
        int result;
        if (!GetEngine().StrategicMap.Status.Contains(HexSpriteMapStatuses.Destroying))
        {
            if (Synchronized)
            {
                if (!ReplaySeedContinuation)
                {
                    RandSeed = DefendersSeed;
                }

                result = DelphiRandom.Random(range);
                DefendersSeed = RandSeed;
            }
            else
            {
                LegacyApplication.ShowMessage("Invalid AoWHSMap.Random use");
                return 0;
            }
        }
        else
        {
            return DelphiRandom.Random(range);
        }

        if (HeadlessHooks.LoadProbe is { } randomProbe)
        {
            System.Reflection.MethodBase? caller = new System.Diagnostics.StackFrame(1).GetMethod();
            randomProbe($"random day={Day} range={range} result={result} seed={DefendersSeed} caller={caller?.DeclaringType?.FullName}.{caller?.Name}");
        }

        return result;
    }

    /// <summary>
    /// A stored pick. Port mode draws through <see cref="Random"/> so the value follows
    /// <see cref="DefendersSeed"/>. The emulation switch keeps the direct game-seed draw.
    /// </summary>
    public int PortRandom(int range)
        => GateSwitches.EmulateOriginalBugs ? DelphiRandom.Random(range) : Random(range);

    // AoWHSMap.PAS:2723
    public void GenerateNewTurnOrder()
    {
        List<byte> list = [];
        for (int i = 1, last = Players.Count - 1; i <= last; i++)
        {
            list.Add(i.TruncateToByte());
        }

        TurnOrder.Clear();
        TurnOrder.Add(0);
        while (list.Count != 0)
        {
            // The draw is below the count, so the read stays inside the scratch list.
            int index = Random(list.Count);
            int item = list[index];
            TurnOrder.Add(item.TruncateToByte());
            list.RemoveAt(index);
        }
    }

    // AoWHSMap.PAS:2749
    public bool EndTurn() => SeatedPlayer is not null && (!RequestCombatType || _executeEventLogCallBacks.GetCount() == 0) && TryEndPlayerTurn(SeatedPlayer);

    /// <summary>True while queued event-log dialogs still wait for the player to close them.</summary>
    internal bool HasPendingEventLogs => _executeEventLogCallBacks.GetCount() != 0;

    // AoWHSMap.PAS:2777
    public bool CancelEndTurn() => SeatedPlayer is not null && CancelPlayerTurn(SeatedPlayer);

    // AoWHSMap.PAS:2784
    public HeldLock LockUpdateVisibility()
    {
        _updateVisibilityLockCount += 1;
        return new HeldLock("visibility update", release: UnlockUpdateVisibility);
    }

    // AoWHSMap.PAS:2790
    private void UnlockUpdateVisibility()
    {
        _updateVisibilityLockCount -= 1;
        if (_updateVisibilityLockCount == 0 && _visibilityChanged)
        {
            UpdateVisibility();
        }
    }

    // AoWHSMap.PAS:2797
    public void UpdateVisibility()
    {
        if (_updateVisibilityLockCount == 0)
        {
            if (!Status.Contains(HexSpriteMapStatuses.Destroying))
            {
                using (LockMapChangedEvent())
                {
                    ISeatedPlayerView.WalkUpdateVisibilityBelow(GetEngine().StrategicMap);
                }

                GetEngine().StrategicMap.InvalidateMap();
            }

            _visibilityChanged = false;
        }
        else
        {
            _visibilityChanged = true;
        }
    }

    // AoWHSMap.PAS:2817
    public void ResetMapLevels()
    {
        if (MapContainerOrNull is not null)
        {
            for (int i = 0, last = MapContainer.LevelCount - 1; i <= last; i++)
            {
                MapContainer.GetMapLevel(i).Reset();
            }
        }
    }

    // AoWHSMap.PAS:2867
    public void ExecuteNegotiateMove(int armyId, int X, int Y, int L, int movePoints)
    {
    }

    // AoWHSMap.PAS:2870
    // A refused tactical file leaves this map in place. The combat map stays null and the created
    // event does not run. The recorded file is shown.
    public bool InitializeCombatMap(Battle combat, string fileName)
    {
        if (CombatMap is not null)
        {
            return true;
        }

        FileLogRecord? previousFailure = FileBoundary.LastFailure;
        string fullName = FileBoundary.ReadName(GetEngine().StartupDirectory + fileName);
        CombatMap? loaded = GetEngine().LoadHsmMap<CombatMap>(fullName, edit: false, progress: null, profile: GameProfile.TacticalMap);
        if (loaded is null)
        {
            FileDialogWindow.PresentRecordedFailure(fullName, previousFailure: previousFailure);
            return false;
        }

        if (SeatedPlayer is not null)
        {
            Player? player = Players.GetPlayers(SeatedPlayer);
            GetViewCenter(out int x, out int y, out int l);
            player.View = new MapCoordinate(unchecked((sbyte)(byte)x), unchecked((sbyte)(byte)y), unchecked((sbyte)(byte)l));
        }

        CombatMap = loaded;
        HoldEventLogsForBattle();
        CombatMapCreated?.Invoke(this, e: EventArgs.Empty);
        return true;
    }

    // AoWHSMap.PAS:2891
    // Every step runs. The field is cleared when it still holds this map. The first exception
    // reaches the caller.
    public void ReleaseCombatMap()
    {
        CombatMap? map = CombatMap;
        if (map is null)
        {
            return;
        }

        TeardownSequence teardown = new();
        teardown.Step("destroyed event", step: () => CombatMapDestroyed?.Invoke(this, e: EventArgs.Empty));
        teardown.Step("dispose combat map", step: map.Dispose);
        teardown.Step("clear combat map", step: () =>
        {
            if (CombatMap == map)
            {
                CombatMap = null;
            }
        });
        teardown.Step("reset seated view", step: ResetSeatedPlayerView);
        teardown.Finish();
    }

    // AoWHSMap.PAS:2903
    public Battle CreateCombat(int classId)
    {
        Battle result;
        if (Combat is null)
        {
            // The class id selects a battle class, and the factory returns the engine object it creates.
            result = GetEngine().CreateEngineObject<Battle>(classId, owner: null);
            Combat = result;
            if (GameType == GameType.Tutorial && classId == 2_228_496)
            {
                TutorialControl.ShowMessage(53, immediate: false, onceOnly: true, showsDuringBattle: true);
            }

            if (classId == 2_228_496)
            {
                StrategicMap strategicMap = GetEngine().StrategicMap;
                strategicMap.Mouse.ResetRectangleSelection();
                strategicMap.Selection.UnselectLocation();
                TargetSelection.Deactivate();
                DisableTurnTimer();
            }
        }
        else
        {
            throw new InvalidOperationException("Combat already created");
        }

        return result;
    }

    // AoWHSMap.PAS:2922
    public void ShowSeatedPlayerCallback(EventLog log)
    {
        SetSeatedPlayer(GetEngine().StrategicMap.CurrentPlayer);
        EnableTurnTimer();
    }

    // AoWHSMap.PAS:2929
    // Every step runs, including dispose after a throw from Deactivate or Finalize. The field is
    // cleared when it still holds this battle. The first exception reaches the caller.
    public void DestroyCombat()
    {
        Battle? battle = Combat;
        if (battle is null)
        {
            return;
        }

        bool executing = false;
        bool turnContinues = false;
        GameOverEventLock? gameOverLock = null;
        TeardownSequence teardown = new();
        teardown.Step("lock game over", step: () => gameOverLock = GetEngine().StrategicMap.LockGameOverEvent());
        teardown.Step("deactivate", step: () =>
        {
            if (battle.Status.Contains(CombatStatuses.Activated))
            {
                battle.Deactivate();
            }
        });
        teardown.Step("read executing", step: () => executing = battle.Status.Contains(CombatStatuses.Executing));
        teardown.Step("finalize", step: () =>
        {
            if (executing)
            {
                battle.Finalize();
            }
        });
        teardown.Step("token block", step: () =>
        {
            if (!executing)
            {
                return;
            }

            sbyte player = battle.CombatData.Players.GetPlayers(battle.CombatData.AttackerPlayer).Player;
            StrategicMap strategicMap = GetEngine().StrategicMap;
            if (strategicMap.ConnectionType == PlayerConnectionType.Network && PlayMode == PlayMode.Simultaneous)
            {
                int count = strategicMap.Players.Count;
                player = battle.CombatData.Players.GetPlayers(battle.CombatData.AttackerPlayer).Player;
                while (count != 0 && strategicMap.Players.GetPlayers(player).Status != PlayerStatus.Playing)
                {
                    player = (sbyte)(player + 1);
                    if (player == strategicMap.Players.Count)
                    {
                        player = 0;
                    }

                    count -= 1;
                }
            }

            strategicMap.TokenManager.TokenExecutor.ActivateTokenControl(player);
            if (PlayMode == PlayMode.Simultaneous)
            {
                GetEngine().StrategicMap.TokenManager.TokenExecutor.HoldTokenControl = false;
            }
        });
        teardown.Step("turn log", step: () =>
        {
            if (RequestCombatType && battle.EngineClass.ClassId != FastBattle.ClassId && battle.CombatData.Round != 0 && battle.ExplorationSite != 1 && Players.GetPlayers(CurrentPlayer).PlayerType == PlayerType.Human)
            {
                turnContinues = true;
                LockExecuteEventLog();
                NewTurnEventLog log = RefCountedInitialization.Run(
                    () => new NewTurnEventLog(null, holder: CreationHolder()),
                    initialize: built =>
                    {
                        built.TurnPlayer = CurrentPlayer;
                        built.Mode = NewTurnEventLogMode.Dialog;
                        built.DialogStyle = NewTurnEventLogDialogStyles.Closeable;
                        built.Text = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.YourTurnContinuesText);
                    });
                RefCountedInitialization.HandOffAndRelease(log, handOff: () => QueueTurnContinues(log));
            }
            else if (battle.EngineClass.ClassId == TacticalBattle.ClassId)
            {
                EnableTurnTimer();
            }
        });
        teardown.Step("release game over", step: () => gameOverLock?.Dispose());
        teardown.Step("clear seat", step: () =>
        {
            if (turnContinues)
            {
                SetSeatedPlayer(null);
            }
        });
        teardown.Step("unlock execute event", step: () =>
        {
            if (turnContinues)
            {
                UnlockExecuteEventLog();
            }
        });
        teardown.Step("dispose battle", step: battle.Dispose);
        teardown.Step("clear combat", step: () =>
        {
            if (Combat == battle)
            {
                Combat = null;
            }
        });
        teardown.Step("release waiting events", step: ReleaseEventLogsAfterBattle);
        teardown.Finish();
    }

    // AoWHSMap.PAS:3026
    public void TriggerRelationsChanged()
    {
        if (Status.Contains(HexSpriteMapStatuses.Activated) && _relationsChangedLockCount == 0)
        {
            using HeldLock unitUpdate = BeginUnitUpdate();
            UnitControl.TriggerUnitsChanged();
            EventHandler? handlers = PlayerChanged;
            EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(PlayerChanged));
            handlers?.Invoke(this, e: EventArgs.Empty);
        }
    }

    // AoWHSMap.PAS:3038
    /// <summary>
    /// The holder gives the count back. The caller reports the relations as changed at a later step. A failure skips
    /// that step, so the holder reports them then (docs/specs/deviations.md section 271).
    /// </summary>
    public HeldLock LockRelationsChanged()
    {
        _relationsChangedLockCount += 1;
        nint outerException = TeardownSequence.CurrentException();
        return new HeldLock("relations changed event", release: () =>
        {
            UnlockRelationsChanged();
            if (TeardownSequence.ExceptionInFlight(outerException))
            {
                TriggerRelationsChanged();
            }
        });
    }

    /// <summary>The holder gives the count back and reports the relations as changed, after a failure too.</summary>
    public HeldLock LockRelationsChangedUntilRefresh()
    {
        _relationsChangedLockCount += 1;
        return new HeldLock("relations changed event", release: () =>
        {
            UnlockRelationsChanged();
            TriggerRelationsChanged();
        });
    }

    // AoWHSMap.PAS:3044
    private void UnlockRelationsChanged()
    {
        Assert(_relationsChangedLockCount != 0, message: "Invalid MapChanged Lock usage", file: "AoWHSMap.PAS", line: 3056);
        _relationsChangedLockCount -= 1;
    }

    // AoWHSMap.PAS:3061
    public void UpdateTurnTimeBeep()
    {
        if (TurnTimerEnabled)
        {
            int seconds = TurnTimeLeft / 1_000;
            if (_turnTimeBeep != 0 && seconds < _turnTimeBeep && CombatMap is null)
            {
                _turnTimeBeep = seconds;
                _ = AudioPlayback.PlaySample("SFX\\EVENTS\\CLOCK.WAV");
            }
        }
    }

    // AoWHSMap.PAS:3078
    public void ResetTurnTimer()
    {
        _turnTimeElapsed = TurnTime * 1_000 * 60;
        _turnTimeBeep = 11;
        _turnTimerStart = -1;
    }

    // AoWHSMap.PAS:3086
    public int TurnTimeLeft
    {
        get
        {
            int left = _turnTimeElapsed;
            if (_turnTimerStart != -1)
            {
                int time = PixelFormats.ElapsedMilliseconds;
                left = time >= _turnTimerStart ? left - (time - _turnTimerStart) : 0;
            }

            if (left < 0)
            {
                left = 0;
            }

            return left;
        }
    }

    // AoWHSMap.PAS:3102
    public bool TurnTimerEnabled => TurnTime > 0 && _turnTimerStart != -1;

    // AoWHSMap.PAS:3108
    public void EnableTurnTimer()
    {
        // The timer stands still while a combat request is open (docs/specs/deviations.md section 210).
        if (_turnTimerStart == -1 && TurnTime > 0 && _combatRequest is null)
        {
            _turnTimerStart = PixelFormats.ElapsedMilliseconds;
        }
    }

    // AoWHSMap.PAS:3114
    public void DisableTurnTimer()
    {
        // The original counts the time since the start of the PC when the timer stands still already
        // (docs/specs/deviations.md section 212).
        if (_turnTimerStart == -1 && !GateSwitches.EmulateOriginalBugs)
        {
            return;
        }

        int time = PixelFormats.ElapsedMilliseconds - _turnTimerStart;
        if (time > 0)
        {
            _turnTimeElapsed -= time;
        }

        _turnTimerStart = -1;
    }

    // AoWHSMap.PAS:3124
    public void ZeroTurnTimer() => _turnTimeElapsed = 0;

    // AoWHSMap.PAS:3144
    public void CenterOnLeader(PlayerId? player, bool select, bool animate)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.Players.GetPlayers(player).Leader is not null)
        {
            // The test above found the leader.
            MapCoordinate coordinate32 = strategicMap.Players.GetPlayers(player).Leader!.GetLocation();
            int x = coordinate32.X;
            int y = coordinate32.Y;
            int l = coordinate32.MapLevel;
            // The original asks for X above 0, so a leader in column 0 leaves the view where it is
            // (deviations.md section 40).
            if (GateSwitches.EmulateOriginalBugs ? x > 0 : x >= 0)
            {
                strategicMap.CenterViewTo(x, y, l);
                if (animate)
                {
                    GetEngine().StrategicMap.PlayCenterAnimation(x, y, l);
                }

                ArmyHexSprite? army = GetEngine().StrategicMap.MapContainer.GetField(x, y, l).GetArmyHexSprite();
                if (army is not null)
                {
                    Selection.UnselectLocation();
                    Selection.SelectLocationHexSprite(army);
                }
            }
        }
    }

    // AoWHSMap.PAS:3167
    public void PlaceTerrain(int X, int Y, int L, int terrainType, int overlayType)
    {
        RandSeed = GetEngine().StrategicMap.Random(16777215);
        MapObjectResourceList resources = GetEngine().GamePack.MapObjectResourceList;
        if ((byte)overlayType is not (4 or 5))
        {
            DelphiList<MapObjectResource> candidates = [];
            candidates.Clear();
            foreach (CatalogSlot<MapObjectResource> resourceRow in CatalogSequence.Forward<MapObjectResource>(resources))
            {
                MapObjectResource resource = resourceRow.Entry;
                if (resource.EngineClass.ClassId == Hexes.TerrainMapObjectResource.ClassId && resource.TerrainList.UsedTerrain() == 1 && resource.TerrainList.Terrain[0].ToOriginal() == terrainType && resource.TerrainList.Overlay[0].ToOriginal() == overlayType)
                {
                    _ = candidates.Add(resource);
                }
            }

            if (candidates.Count != 0)
            {
                // The loop above adds no empty entry.
                _ = candidates[Random(candidates.Count)]!.PlaceResourceUser(GetEngine().StrategicMap, X, Y, L);
            }
        }
        else
        {
            _ = GetEngine().GamePack.RoadControl.Place(GetEngine().StrategicMap.MapContainer, X, Y, L, terrainType);
        }
    }

    // AoWHSMap.PAS:3195
    public void UpdateEffects()
    {
        if (!Status.Contains(HexSpriteMapStatuses.Editting))
        {
            int i = 0;
            while (i < Effects.Count)
            {
                WorldEffectHexSprite effect = Effects[i];
                if (effect.Done)
                {
                    _ = DynamicFixedVisibleHexSprite.RemoveChild(effect);
                    _ = DynamicVisibleHexSprite.RemoveChild(effect);
                    effect.Dispose();
                    Effects.RemoveAt(i);
                }
                else
                {
                    i += 1;
                }
            }
        }
    }

    // AoWHSMap.PAS:3219
    public WorldEffectHexSprite AddEffect(WorldEffectType effectType)
    {
        WorldEffectHexSprite effect = new(null) { Holder = CreationHolder() };
        Effects.Add(effect);
        effect.Activate();
        effect.EffectType = effectType;
        _ = DynamicFixedVisibleHexSprite.AddChild(effect);
        return effect;
    }

    public bool ValidateObservation(PlayerId? player, int x, int y, int level, int radius)
    {
        if (!ShowIndependentMoves || player == GetEngine().StrategicMap.SeatedPlayer)
        {
            return false;
        }

        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, x, y, radius: 0);
        MapLevel? mapLevel = null;
        bool result = false;
        while (walk.Radius <= radius && !result)
        {
            // The original rejects negative coordinates before dereferencing its level pointer.
            // A caster without a map location supplies (-1, -1, -1) with radius zero.
            if (walk.X >= 0 && walk.Y >= 0)
            {
                mapLevel ??= MapContainer.GetMapLevel(level);
                if (walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
                {
                    MapField field = mapLevel.GetField(walk.X, walk.Y);
                    result = (field.FogCount != 0 || !GetEngine().StrategicMap.FogEnabled) &&
                        (field.GetExplored(GetEngine().StrategicMap.SeatedPlayer) || !GetEngine().StrategicMap.ExplorationEnabled);
                }
            }
            if (!result)
            {
                HexNumberWalkData.WalkToNextHexNumber(ref walk);
            }
        }
        if (result)
        {
            MakeVisible(walk.X, walk.Y, level, radius: 3);
        }

        return result;
    }

    private static readonly string s_mapSuccessfullyValidatedText = "Map validated successfully";

    private static readonly string s_mapValidationFailedText = "Map validation failed!";

    private static readonly string s_loadingLevelText = "Loading Level ";

    private static readonly string s_initializingLevelText = "Initializing Level ";

    private static readonly string s_updatingTerrainLevelText = "Updating Terrain Level ";

    private static readonly string s_activatingLevelText = "Activating Level ";

    private static readonly string s_savingLevelText = "Saving Level ";

    private static readonly string s_destroyingLevelText = "Destroying Level ";

    private bool TryEndPlayerTurn(PlayerId? player) => player is not null && !GetEngine().StrategicMap.Players.GetPlayers(player).GetBusy() && !GetEngine().StrategicMap.Players.GetPlayers(player).SingleProcessCycle && AbilityRules.EndPlayerTurn(player, engine: GetEngine());

    private bool CancelPlayerTurn(PlayerId? player)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (!strategicMap.Players.GetPlayers(player).GetBusy() && strategicMap.Players.GetPlayers(player).SingleProcessCycle)
        {
            // The initialize step below sets it.
            TokenControl eventValueControl = null!;
            EndTurnTokenEvent eventValue = RefCountedInitialization.Run(
                () => new EndTurnTokenEvent(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.Player = player;
                    built.Day = strategicMap.Day;
                    built.Mode = EndTurnTokenEventMode.CancelEndTurn;
                    eventValueControl = strategicMap.TokenManager.GetTokenControl(player);
                });
            RefCountedInitialization.HandOffAndRelease(eventValue, handOff: () => eventValueControl.AddEvent(eventValue));
            return true;
        }
        else
        {
            return false;
        }
    }

    private static readonly string s_oneMomentPleaseText = "One moment please...";

    public static StrategicMap? Current { get; set; }

    // { Interface declaration run owned by P5. }
    // allied victory. . points. gold. mana. next scenario
    public sealed class MapCampaignSettings(CustomNode? owner) : EngineObject(owner)
    {

        public bool AlliedVictory { get; private set; }
        public int TransferPointsMax { get; private set; } = 1_000;
        public int TransferGoldMax { get; private set; } = 100;
        public int TransferManaMax { get; private set; } = 100;
        public int HeroLevelMax { get; private set; } = -1;

        // Diplomacy.pas:1726
        public override void PersistFields(IPersister persister)
        {
            base.PersistFields(persister);
            TransferPointsMax = persister.Int32("TransferPointsMax", value: TransferPointsMax);
            TransferGoldMax = persister.Int32("TransferGoldMax", value: TransferGoldMax);
            TransferManaMax = persister.Int32("TransferManaMax", value: TransferManaMax);
            HeroLevelMax = persister.Int32("HeroLevelMax", value: HeroLevelMax);
            AlliedVictory = persister.Boolean("AlliedVictory", value: AlliedVictory);
        }
    }
}

public enum StrategicMapTurnOrderMode : byte
{
    Fixed = 0, Random = 1, Changing = 2
}

public enum StrategicMapVictoryCondition : byte
{
    None = 0, CaptureLocations = 1, AccumulateGold = 2, AccumulateMana = 3
}

public enum StrategicMapGameResult : byte
{
    None = 0, Failed = 1, Succeeded = 2
}

public enum StrategicMapGameStatus : byte
{
    Idle = 0, Playing = 1, Terminated = 2
}

public enum StrategicMapIndependentAIMode : byte
{
    Off = 0, Passive = 1, Normal = 2, Aggressive = 3
}
