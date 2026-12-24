using System.Reflection;
using Aow.Game.Audio;
using Aow.Game.Draw;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.UI.Grids;
using Aow.Game.UI.Windows;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

/// <summary>
/// The tutorial button calls the private game start. The executable fills the overviews menu,
/// hides the realm window, sizes the player indicator and stores 14 as the chat button up image.
/// A seated player shows the current player image in turn mode, hides it in simultaneous mode,
/// and leaves the auto combat check box at its sentinel. One playing player sizes the indicator to 9.
/// No playing player sizes it to 4.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class GameStartTests
{
    [Fact]
    public void TutorialStartUsesTheExecutableGameStart()
    {
        using StartHarness harness = StartHarness.Open();
        General.StartGame(harness.General);

        DelphiStringList overviews = harness.PopupItems;
        Assert.Equal(1, overviews.Count);
        Assert.Equal(harness.Engine.TranslateResourceString(LayerText.BackgroundText), overviews[0]);
        Assert.Equal(0, harness.TaskBar.WorldStartMenuBar.Items.Count);
        Assert.Equal(14, harness.TaskBar.ChatButton.ImageLibraryIndexUp);
        Assert.False(harness.Realm.Window.Visible);
        Assert.Equal(4, harness.TaskBar.PlayerIndicatorFrame.WinWidth);
        Assert.False(harness.TaskBar.CurrentPlayerImage.Visible);
        Assert.Equal(12, harness.TaskBar.WorldTurnButton.CurrentPlayer);
    }

    [Fact]
    public void SeatedStartUsesTheExecutableArm()
    {
        const int race = 4;
        const bool autoCombatSentinel = true;
        RunSeated(PlayMode.Turn, race, autoCombatSentinel, imageVisible: true);
        RunSeated(PlayMode.Simultaneous, race, autoCombatSentinel, imageVisible: false);
    }

    private static void RunSeated(PlayMode playMode, int race, bool autoCombatSentinel, bool imageVisible)
    {
        using StartHarness harness = StartHarness.Open();
        SeatPlayingPlayer(harness.Map, race);
        harness.Map.SetupPlayerControl(playMode, connection: PlayerConnectionType.Local);
        harness.Map.SeatedPlayer = PlayerId.Player1;
        // Turn mode has to turn the image on. Simultaneous mode has to turn it off.
        harness.TaskBar.CurrentPlayerImage.Visible = playMode == PlayMode.Simultaneous;
        HoldVisible(harness.TaskBar.AutoCombatCheckBox);
        Assert.Equal(autoCombatSentinel, actual: harness.TaskBar.AutoCombatCheckBox.Visible);

        General.StartGame(harness.General);

        Assert.Equal(imageVisible, actual: harness.TaskBar.CurrentPlayerImage.Visible);
        Assert.Equal(autoCombatSentinel, actual: harness.TaskBar.AutoCombatCheckBox.Visible);
        Assert.Equal(race, harness.TaskBar.WorldTurnButton.LastPlayer);
        Assert.Equal(9, harness.TaskBar.PlayerIndicatorFrame.WinWidth);
    }

    [Fact]
    public void StartGameClearsTheStoredSpellPage()
    {
        using StartHarness harness = StartHarness.Open();
        SpellBook book = harness.General.UI.Add(new SpellBook(harness.General.UI));
        book.SpellBookCreate();
        PlayerSpellPages pages = BookPages(book);
        pages.Remember(playerIndex: 1, spellType: SpellType.Global, page: 1);

        General.StartGame(harness.General);

        PlayerSpellPages.PlayerSpellPage stored = pages.Recall(1);
        Assert.Equal(SpellType.Global, stored.SpellType);
        Assert.Equal(0, stored.Page);
    }

    [Fact]
    public void StartGameForgetsTheItemsAndTheBattleUnitOfTheLastMap()
    {
        using StartHarness harness = StartHarness.Open();
        InfoWindow info = harness.General.UI.InfoWindow;
        info.ItemBag = new ItemHexSprite(null) { Holder = EngineFixture.Engine };
        harness.General.CombatUnit = new TacticalBattleUnitHexSprite(null) { Holder = EngineFixture.Engine };

        General.StartGame(harness.General);

        Assert.Null(info.ItemBag);
        Assert.Null(harness.General.CombatUnit);
    }

    private static PlayerSpellPages BookPages(SpellBook book)
    {
        FieldInfo field = typeof(SpellBook).GetField(name: "_playerPages", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The spell book page store is missing.");
        return field.GetValue(book) as PlayerSpellPages
            ?? throw new InvalidOperationException("The spell book page store is missing.");
    }

    private static void SeatPlayingPlayer(StrategicMap map, int race)
    {
        map.Players.SetNumberOfPlayers(2);
        Player player = map.Players.GetPlayers(PlayerId.Player1)
            ?? throw new InvalidOperationException("Player 1 is missing.");
        player.PlayerType = PlayerType.Human;
        player.PlayerRace = (sbyte)race;
        player.Status = PlayerStatus.Playing;
    }

    private sealed class StartHarness : IDisposable
    {
        private readonly SoundSystem? _sound;
        private readonly SongPlayer? _songPlayer;
        private readonly Component _owner;
        private bool _disposed;

        private StartHarness(
            SoundSystem? sound,
            SongPlayer? songPlayer,
            Component owner,
            GameEngine engine,
            General general,
            TaskBar taskBar,
            RealmWindow realm,
            StrategicMap map,
            DelphiStringList popupItems)
        {
            _sound = sound;
            _songPlayer = songPlayer;
            _owner = owner;
            Engine = engine;
            General = general;
            TaskBar = taskBar;
            Realm = realm;
            Map = map;
            PopupItems = popupItems;
        }

        public GameEngine Engine { get; }

        public General General { get; }

        public TaskBar TaskBar { get; }

        public RealmWindow Realm { get; }

        public StrategicMap Map { get; }

        public DelphiStringList PopupItems { get; }

        public static StartHarness Open()
        {
            SoundSystem? sound = AudioHost.SoundSystem;
            SongPlayer? songPlayer = AudioHost.SongPlayer;
            Component owner = new();
            GameEngine engine = EngineFixture.Engine;
            StrategicMap? map = null;
            try
            {
                AudioHost.SoundSystem = null;
                AudioHost.SongPlayer = new SongPlayer();
                UIContext ui = new(engine);
                General general = ui.Add(new General(ui));
                general.GeneralCreate();
                general.Manager = new WindowManager(owner);
                TitleScene titleScene = ui.Add(new TitleScene(ui));
                UserWindow userWindow = new(owner);
                SetMember(titleScene, name: nameof(TitleScene.Window), value: userWindow);
                SoundDialog soundDialog = ui.Add(new SoundDialog(ui));
                SetMember(soundDialog, name: nameof(SoundDialog.MusicVolumeSlider), value: new HorizontalScrollBar(owner));
                PopupWindows popups = ui.Add(new PopupWindows(ui));
                SetMember(popups, name: nameof(PopupWindows.OverviewsMenu), value: new Menu(owner));
                TitleWindow titleWindow = ui.Add(new TitleWindow(ui));
                SetMember(titleWindow, name: nameof(TitleWindow.MainWindow), value: new Window(owner));

                TaskBar taskBar = ui.Add(new TaskBar(ui));
                SetMember(taskBar, name: nameof(TaskBar.TaskWindow), value: new Window(owner));
                SetMember(taskBar, name: nameof(TaskBar.WorldStartMenuBar), value: new MenuBar(owner));
                Panel worldPanel = new(owner)
                {
                    Visible = false,
                };
                SetMember(taskBar, name: nameof(TaskBar.WorldPanel), value: worldPanel);
                SetMember(taskBar, name: nameof(TaskBar.AutoCombatCheckBox), value: new CheckBox(owner));
                taskBar.WorldTurnButton = new TurnButton(owner);
                SetMember(taskBar, name: nameof(TaskBar.ChatButton), value: new Button(owner));
                Image currentPlayerImage = new(owner);
                HoldVisible(currentPlayerImage);
                SetMember(taskBar, name: nameof(TaskBar.CurrentPlayerImage), value: currentPlayerImage);
                SetMember(taskBar, name: nameof(TaskBar.PartyButton), value: new Button(owner));
                SetMember(taskBar, name: nameof(TaskBar.StructureButton), value: new Button(owner));
                taskBar.PlayerIndicatorFrame = new Frame(owner);
                taskBar.WorldMessageEdit = new Edit(owner);

                MapWindow mapWindow = ui.Add(new MapWindow(ui));
                mapWindow.MainWindow = new Window(owner);
                mapWindow.MapViewer = new HexSpriteMapViewer(owner);
                ScannerWindow scannerWindow = ui.Add(new ScannerWindow(ui));
                SetMember(scannerWindow, name: nameof(ScannerWindow.MainWindow), value: new Window(owner));
                SetMember(scannerWindow, name: nameof(ScannerWindow.Scanner), value: new Scanner(owner));
                SetMember(scannerWindow, name: nameof(ScannerWindow.ScannerTabs), value: new TabPanel(owner));

                SetupEvents setupEvents = ui.Add(new SetupEvents(ui));
                setupEvents.DirectPlay = new GDPlay();
                RealmWindow realm = ui.Add(new RealmWindow(ui));
                Window realmWindow = new(owner);
                HoldVisible(realmWindow);
                SetMember(realm, name: nameof(RealmWindow.Window), value: realmWindow);
                _ = ui.Add(new MapEvents(ui));
                PlayerInfoWindow playerInfoWindow = ui.Add(new PlayerInfoWindow(ui));
                SetMember(playerInfoWindow, name: nameof(PlayerInfoWindow.MainWindow), value: new Window(owner));
                SetMember(playerInfoWindow, name: nameof(PlayerInfoWindow.PlayerLabel), value: new Label(owner));
                SetMember(playerInfoWindow, name: nameof(PlayerInfoWindow.RaceLabel), value: new Label(owner));
                SetMember(playerInfoWindow, name: nameof(PlayerInfoWindow.TurnLabel), value: new Label(owner));
                SetMember(playerInfoWindow, name: nameof(PlayerInfoWindow.RaceShield), value: new Image(owner));
                _ = ui.Add(new VideoDialog(ui));

                ControlWindow controlWindow = ui.Add(new ControlWindow(ui));
                SetMember(controlWindow, name: nameof(ControlWindow.MainWindow), value: new Window(owner));
                SetMember(controlWindow, name: nameof(ControlWindow.MovesLabel), value: new Label(owner));
                SetMember(controlWindow, name: nameof(ControlWindow.MoveIcon), value: new Image(owner));
                for (int slot = 1; slot <= 8; slot++)
                {
                    SetMember(controlWindow, name: $"EmptySlot{slot}Frame", value: new Frame(owner));
                    SetMember(controlWindow, name: $"EmptyCheck{slot}Frame", value: new Frame(owner));
                }

                UnitWindow unitWindow = ui.Add(new UnitWindow(ui));
                SetMember(unitWindow, name: nameof(UnitWindow.MainWindow), value: new Window(owner));
                InfoWindow structureInfo = ui.Add(new InfoWindow(ui));
                SetMember(structureInfo, name: nameof(InfoWindow.MainWindow), value: new Window(owner));
                SetMember(structureInfo, name: nameof(InfoWindow.StructureNameLabel), value: new Label(owner));
                SetMember(structureInfo, name: nameof(InfoWindow.StructureLine), value: new ArnoLine(owner));
                SetMember(structureInfo, name: nameof(InfoWindow.SignTextMemo), value: new Memo(owner));

                map = engine.CreateEngineObject<StrategicMap>(StrategicMap.ClassId, owner: engine);
                MapContainer container = new(map)
                {
                    Width = 1,
                    Height = 1,
                    LevelCount = 1,
                };
                MapLevel level = new(container);
                PropertyInfo mapProperty = typeof(MapLevel).GetProperty(nameof(MapLevel.Map))
                    ?? throw new InvalidOperationException("MapLevel.Map is missing.");
                mapProperty.SetValue(obj: level, value: map);
                map.MapContainer = container;
                map.Status = HexSpriteMapStatuses.Editting;
                map.SeatedPlayer = null;
                engine.HexSpriteMap = map;
                PropertyInfo campaignProperty = typeof(GameEngine).GetProperty(nameof(GameEngine.Campaign))
                    ?? throw new InvalidOperationException("Campaign is missing.");
                campaignProperty.SetValue(obj: engine, value: null);

                return new StartHarness(
                    sound,
                    songPlayer: songPlayer,
                    owner: owner,
                    engine: engine,
                    general: general,
                    taskBar: taskBar,
                    realm: realm,
                    map: map,
                    popupItems: popups.OverviewsMenu.Items);
            }
            catch
            {
                if (map is not null)
                {
                    if (ReferenceEquals(engine.HexSpriteMap, map))
                    {
                        engine.HexSpriteMap = null;
                    }

                    map.Dispose();
                }

                owner.Dispose();
                AudioHost.SoundSystem = sound;
                AudioHost.SongPlayer = songPlayer;
                throw;
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (ReferenceEquals(Engine.HexSpriteMap, Map))
            {
                Engine.HexSpriteMap = null;
            }

            Map.Dispose();
            _owner.Dispose();
            AudioHost.SoundSystem = _sound;
            AudioHost.SongPlayer = _songPlayer;
        }
    }

    private static void SetMember(object target, string name, object value)
    {
        PropertyInfo property = target.GetType().GetProperty(name, bindingAttr: BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(name);
        property.SetValue(obj: target, value: value);
    }

    private static void HoldVisible(UIComponent component)
    {
        FieldInfo field = typeof(UIComponent).GetField("_visible", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The window visibility field is missing.");
        field.SetValue(obj: component, value: true);
    }
}
