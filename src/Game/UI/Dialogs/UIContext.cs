using System.Runtime.InteropServices;
using Aow.Game.Layout;
using Aow.Rtl;

namespace Aow.Game.UI.Dialogs;

// The game's interface: the interface graphics, the fonts and the dialog modules of the screens,
// one instance of each module type, in place of the Delphi form globals. The UI host creates the
// context after the game root is known, GameLayouts loads the modules into it in the startup
// order, and the host disposes it on shutdown. A module reads the others through the context it
// was created with (UIModule.UI).
//
// The context fills while the modules load: a module is published before its layout runs, as
// Application.CreateForm published the global, so the layout of a later module reads the earlier
// ones through the context. A context that loaded only some modules, as a test builds one, reads
// null for a module it does not hold. The module properties read as non-null, because the game
// loads every module before a window opens, and code that tests for a module asks Find.
//
// The context carries the game engine the host owns, so the modules reach it as UI.Engine.
public sealed class UIContext(GameEngine engine) : IDisposable
{
    // One slot per module type, at the type's immutable ModuleSlot index. A Type key takes no
    // identity hash, which game code keeps out (issue 417).
    private readonly List<DataModule?> _modules = [];
    private bool _disposed;

    public GameEngine Engine { get; } = engine;

    public UIGraphics Graphics => Module<UIGraphics>();
    public UIFonts Fonts => Module<UIFonts>();
    public General General => Module<General>();
    public TargetSelectionDialog TargetSelectionDialog => Module<TargetSelectionDialog>();
    public SetupEvents SetupEvents => Module<SetupEvents>();
    public MapEvents MapEvents => Module<MapEvents>();
    public CombatMapEvents CombatMapEvents => Module<CombatMapEvents>();
    public TitleWindow TitleWindow => Module<TitleWindow>();
    public PopupWindows PopupWindows => Module<PopupWindows>();
    public TaskBar TaskBar => Module<TaskBar>();
    public ScannerWindow ScannerWindow => Module<ScannerWindow>();
    public MapWindow MapWindow => Module<MapWindow>();
    public InfoWindow InfoWindow => Module<InfoWindow>();
    public ConfirmationDialog ConfirmationDialog => Module<ConfirmationDialog>();
    public ControlWindow ControlWindow => Module<ControlWindow>();
    public UnitBanner UnitBanner => Module<UnitBanner>();
    public UnitWindow UnitWindow => Module<UnitWindow>();
    public ChatWindow ChatWindow => Module<ChatWindow>();
    public MultiWindow MultiWindow => Module<MultiWindow>();
    public FileDialogWindow FileDialogWindow => Module<FileDialogWindow>();
    public PlayerInfoWindow PlayerInfoWindow => Module<PlayerInfoWindow>();
    public ProgressDialog ProgressDialog => Module<ProgressDialog>();
    public SoundDialog SoundDialog => Module<SoundDialog>();
    public VideoDialog VideoDialog => Module<VideoDialog>();
    public FastBattleWindow FastBattleWindow => Module<FastBattleWindow>();
    public PyreScreen PyreScreen => Module<PyreScreen>();
    public NewTurnDialog NewTurnDialog => Module<NewTurnDialog>();
    public ArmyEventDialog ArmyEventDialog => Module<ArmyEventDialog>();
    public CityJoinDialog CityJoinDialog => Module<CityJoinDialog>();
    public ItemBanner ItemBanner => Module<ItemBanner>();
    public CityRebelDialog CityRebelDialog => Module<CityRebelDialog>();
    public FactionSelectionWindow FactionSelectionWindow => Module<FactionSelectionWindow>();
    public MessageReceiveDialog MessageReceiveDialog => Module<MessageReceiveDialog>();
    public HeroInfoDialog HeroInfoDialog => Module<HeroInfoDialog>();
    public PartyJoinDialog PartyJoinDialog => Module<PartyJoinDialog>();
    public ArmyInfoDialog ArmyInfoDialog => Module<ArmyInfoDialog>();
    public WorldMap WorldMap => Module<WorldMap>();
    public CombatUnitInfo CombatUnitInfo => Module<CombatUnitInfo>();
    public CombatScanner CombatScanner => Module<CombatScanner>();
    public ScenarioSetup ScenarioSetup => Module<ScenarioSetup>();
    public CombatChoice CombatChoice => Module<CombatChoice>();
    public RelationWindow RelationWindow => Module<RelationWindow>();
    public UnitSelectionDialog UnitSelectionDialog => Module<UnitSelectionDialog>();
    public ArenaDialog ArenaDialog => Module<ArenaDialog>();
    public ConstructDialog ConstructDialog => Module<ConstructDialog>();
    public MagicWindow MagicWindow => Module<MagicWindow>();
    public WizardsTowerDialog WizardsTowerDialog => Module<WizardsTowerDialog>();
    public PowerDialog PowerDialog => Module<PowerDialog>();
    public SpellBook SpellBook => Module<SpellBook>();
    public LeaderSetupWindow LeaderSetupWindow => Module<LeaderSetupWindow>();
    public CosmagicSurgeryDialog CosmagicSurgeryDialog => Module<CosmagicSurgeryDialog>();
    public HeroUpgradeDialog HeroUpgradeDialog => Module<HeroUpgradeDialog>();
    public EmailGameSettingsDialog EmailGameSettingsDialog => Module<EmailGameSettingsDialog>();
    public CastUnitSpellDialog CastUnitSpellDialog => Module<CastUnitSpellDialog>();
    public DisjunctionDialog DisjunctionDialog => Module<DisjunctionDialog>();
    public HeroJoinDialog HeroJoinDialog => Module<HeroJoinDialog>();
    public ResultsWindow ResultsWindow => Module<ResultsWindow>();
    public SynchronizeDialog SynchronizeDialog => Module<SynchronizeDialog>();
    public CityScreen CityScreen => Module<CityScreen>();
    public ProductionScreen ProductionScreen => Module<ProductionScreen>();
    public RealmWindow RealmWindow => Module<RealmWindow>();
    public CampaignTransferDialog CampaignTransferDialog => Module<CampaignTransferDialog>();
    public TitleScene TitleScene => Module<TitleScene>();
    public IntroScene IntroScene => Module<IntroScene>();
    public SendEmailGameDialog SendEmailGameDialog => Module<SendEmailGameDialog>();
    public EmailSettingsDialog EmailSettingsDialog => Module<EmailSettingsDialog>();
    public Pop3Dialog Pop3Dialog => Module<Pop3Dialog>();
    public SmtpDialog SmtpDialog => Module<SmtpDialog>();
    public HelpWindow HelpWindow => Module<HelpWindow>();
    public CampaignJoinDialog CampaignJoinDialog => Module<CampaignJoinDialog>();
    public ItemsFoundDialog ItemsFoundDialog => Module<ItemsFoundDialog>();
    public GamePlayDialog GamePlayDialog => Module<GamePlayDialog>();
    public PasswordDialog PasswordDialog => Module<PasswordDialog>();
    public InfoBanner InfoBanner => Module<InfoBanner>();
    public MessageDialog MessageDialog => Module<MessageDialog>();
    public TutorialWindow TutorialWindow => Module<TutorialWindow>();
    public CampaignSettingsDialog CampaignSettingsDialog => Module<CampaignSettingsDialog>();

    // The debug message window lives in the confirmation dialog's form.
    public DebugWindow DebugWindow => ConfirmationDialog.Debug;

    // Loads a module through the session: the module is published, its layout runs, and a layout
    // that raises removes the module again and destroys it (LayoutSession.Load).
    public T Load<T>(LayoutSession session, T module) where T : DataModule, ILayoutModule
    {
        session.Load(module, publish: published =>
        {
            Slot<T>() = published;
        });
        return module;
    }

    // Publishes a module that is already built, such as a module the startup publishes only after
    // its layout ran, or a test module without a layout.
    public T Add<T>(T module) where T : DataModule
    {
        Slot<T>() = module;
        return module;
    }

    // The interface graphics and the fonts own the image libraries and are disposed here, the
    // fonts first, in the reverse order of loading. The dialog modules are not disposed: their
    // destroy handlers have never run at shutdown in the port, and running them is a change of its own.
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            Find<UIFonts>()?.Dispose();
        }
        finally
        {
            Find<UIGraphics>()?.Dispose();
        }
    }

    // The module, or null when this context has not loaded it.
    public T? Find<T>() where T : DataModule => Module<T>();

    private T Module<T>() where T : DataModule
        => ModuleSlot<T>.Index >= 0 && ModuleSlot<T>.Index < _modules.Count ? (T)_modules[ModuleSlot<T>.Index]! : null!;

    private ref DataModule? Slot<T>() where T : DataModule
    {
        int index = ModuleSlot<T>.Index;
        if (index < 0)
        {
            throw new InvalidOperationException($"Unknown UI module type {typeof(T).FullName}.");
        }

        while (_modules.Count <= index)
        {
            _modules.Add(null);
        }

        return ref CollectionsMarshal.AsSpan(_modules)[index];
    }

    // The slot index is fixed for each module type. It has no process counter and hashes nothing.
    private static class ModuleSlot<T> where T : DataModule
    {
        public static int Index { get; } = typeof(T) == typeof(UIGraphics) ? 0
            : typeof(T) == typeof(UIFonts) ? 1
            : typeof(T) == typeof(General) ? 2
            : typeof(T) == typeof(TargetSelectionDialog) ? 3
            : typeof(T) == typeof(SetupEvents) ? 4
            : typeof(T) == typeof(MapEvents) ? 5
            : typeof(T) == typeof(CombatMapEvents) ? 6
            : typeof(T) == typeof(TitleWindow) ? 7
            : typeof(T) == typeof(PopupWindows) ? 8
            : typeof(T) == typeof(TaskBar) ? 9
            : typeof(T) == typeof(ScannerWindow) ? 10
            : typeof(T) == typeof(MapWindow) ? 11
            : typeof(T) == typeof(InfoWindow) ? 12
            : typeof(T) == typeof(ConfirmationDialog) ? 13
            : typeof(T) == typeof(ControlWindow) ? 14
            : typeof(T) == typeof(UnitBanner) ? 15
            : typeof(T) == typeof(UnitWindow) ? 16
            : typeof(T) == typeof(ChatWindow) ? 17
            : typeof(T) == typeof(MultiWindow) ? 18
            : typeof(T) == typeof(FileDialogWindow) ? 19
            : typeof(T) == typeof(PlayerInfoWindow) ? 20
            : typeof(T) == typeof(ProgressDialog) ? 21
            : typeof(T) == typeof(SoundDialog) ? 22
            : typeof(T) == typeof(VideoDialog) ? 23
            : typeof(T) == typeof(FastBattleWindow) ? 24
            : typeof(T) == typeof(PyreScreen) ? 25
            : typeof(T) == typeof(NewTurnDialog) ? 26
            : typeof(T) == typeof(ArmyEventDialog) ? 27
            : typeof(T) == typeof(CityJoinDialog) ? 28
            : typeof(T) == typeof(ItemBanner) ? 29
            : typeof(T) == typeof(CityRebelDialog) ? 30
            : typeof(T) == typeof(FactionSelectionWindow) ? 31
            : typeof(T) == typeof(MessageReceiveDialog) ? 32
            : typeof(T) == typeof(HeroInfoDialog) ? 33
            : typeof(T) == typeof(PartyJoinDialog) ? 34
            : typeof(T) == typeof(ArmyInfoDialog) ? 35
            : typeof(T) == typeof(WorldMap) ? 36
            : typeof(T) == typeof(CombatUnitInfo) ? 37
            : typeof(T) == typeof(CombatScanner) ? 38
            : typeof(T) == typeof(ScenarioSetup) ? 39
            : typeof(T) == typeof(CombatChoice) ? 40
            : typeof(T) == typeof(RelationWindow) ? 41
            : typeof(T) == typeof(UnitSelectionDialog) ? 42
            : typeof(T) == typeof(ArenaDialog) ? 43
            : typeof(T) == typeof(ConstructDialog) ? 44
            : typeof(T) == typeof(MagicWindow) ? 45
            : typeof(T) == typeof(WizardsTowerDialog) ? 46
            : typeof(T) == typeof(PowerDialog) ? 47
            : typeof(T) == typeof(SpellBook) ? 48
            : typeof(T) == typeof(LeaderSetupWindow) ? 49
            : typeof(T) == typeof(CosmagicSurgeryDialog) ? 50
            : typeof(T) == typeof(HeroUpgradeDialog) ? 51
            : typeof(T) == typeof(EmailGameSettingsDialog) ? 52
            : typeof(T) == typeof(CastUnitSpellDialog) ? 53
            : typeof(T) == typeof(DisjunctionDialog) ? 54
            : typeof(T) == typeof(HeroJoinDialog) ? 55
            : typeof(T) == typeof(ResultsWindow) ? 56
            : typeof(T) == typeof(SynchronizeDialog) ? 57
            : typeof(T) == typeof(CityScreen) ? 58
            : typeof(T) == typeof(ProductionScreen) ? 59
            : typeof(T) == typeof(RealmWindow) ? 60
            : typeof(T) == typeof(CampaignTransferDialog) ? 61
            : typeof(T) == typeof(TitleScene) ? 62
            : typeof(T) == typeof(IntroScene) ? 63
            : typeof(T) == typeof(SendEmailGameDialog) ? 64
            : typeof(T) == typeof(EmailSettingsDialog) ? 65
            : typeof(T) == typeof(Pop3Dialog) ? 66
            : typeof(T) == typeof(SmtpDialog) ? 67
            : typeof(T) == typeof(HelpWindow) ? 68
            : typeof(T) == typeof(CampaignJoinDialog) ? 69
            : typeof(T) == typeof(ItemsFoundDialog) ? 70
            : typeof(T) == typeof(GamePlayDialog) ? 71
            : typeof(T) == typeof(PasswordDialog) ? 72
            : typeof(T) == typeof(InfoBanner) ? 73
            : typeof(T) == typeof(MessageDialog) ? 74
            : typeof(T) == typeof(TutorialWindow) ? 75
            : typeof(T) == typeof(CampaignSettingsDialog) ? 76
            : -1;
    }
}
