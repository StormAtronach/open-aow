using System.Reflection;
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Game.Audio;
using Aow.Game.Events;
using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.UI.Windows;
using Aow.Game.World.Map;
using Aow.Platform;

namespace Aow.Game.Tests;

/// <summary>
/// Headless pins for the dialog review of issues 646 and 647. A load that fails after the file
/// has opened leaves the installed game and does not fade the music. A throwing string sort
/// unlocks its lists. The task bar and the start menu do nothing while the seat is empty, and
/// game play settings still open. An event window that closes clears the overlay while another
/// window stays open.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class DialogReview646Tests
{
    [Fact]
    public void AFailedActivationLeavesTheGameItsWindowAndTheMusic()
    {
        using UnitMapScope scope = new();
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        SoundSystem? previousSound = AudioHost.SoundSystem;
        SongPlayer? previousSongs = AudioHost.SongPlayer;
        VolumeProbe probe = new();
        AudioHost.SoundSystem = probe;
        AudioHost.SongPlayer = new SongPlayer();
        General general = ui.Add(new General(ui));
        general.Manager = new WindowManager(owner);
        ProgressDialog progress = ui.Add(new ProgressDialog(ui));
        DialogControls.Fill(progress, owner);
        progress.Window.Visible = false;
        MapWindow mapWindow = ui.Add(new MapWindow(ui));
        mapWindow.MainWindow = new Window(owner) { Visible = true };
        TitleScene title = ui.Add(new TitleScene(ui));
        SetMember(title, name: nameof(TitleScene.Window), value: new UserWindow(owner));
        string directory = Path.Combine(Path.GetTempPath(), $"open-aow-beside-{Guid.NewGuid():N}");
        string root = Path.Combine(directory, "root");
        IFileSystem previousFiles = RtlHost.Files;
        int closing = 0;
        void OnClosing(object? sender, GameMapEventArgs args)
        {
            _ = sender;
            _ = args;
            closing++;
            mapWindow.MainWindow.Visible = false;
        }

        EngineFixture.Engine.HexSpriteMapClosing += OnClosing;
        bool activated = false;
        EngineFixture.Engine.FailMapActivation = _ =>
        {
            activated = true;
            throw new IOException("activation failed");
        };
        // The running game sits in the hex slot. A failed read restores that slot, and the
        // strategic copy follows it.
        GameMap? previousHex = EngineFixture.Engine.HexSpriteMap;
        try
        {
            EngineFixture.Engine.HexSpriteMap = scope.Map;
            string user = Path.Combine(directory, "user");
            _ = Directory.CreateDirectory(root);
            _ = Directory.CreateDirectory(Path.Combine(user, "Save"));
            RtlHost.Files = new LayeredFileSystem(root, userDirectory: user);
            // A file added to the game root after the layer is built is absent from that
            // layer's snapshot. The user directory is read from the disk, so the save is there.
            string mapFile = Path.Combine(user, "Save", "broken.oasg");
            File.WriteAllBytes(mapFile, bytes: GameFiles.Write(MapDocument()));

            bool loaded = General.LoadGame(general, name: mapFile);

            Assert.False(loaded);
            Assert.True(activated, userMessage: FileBoundary.LastFailure?.ToString() ?? "the read never reached activation");
            Assert.Same(scope.Map, EngineFixture.Engine.HexSpriteMap);
            Assert.Same(scope.Map, EngineFixture.Engine.StrategicMap);
            Assert.True(mapWindow.MainWindow.Visible);
            Assert.Equal(0, closing);
            Assert.Equal(0, probe.FadeCount);
            Assert.False(progress.Window.Visible);
        }
        finally
        {
            EngineFixture.Engine.HexSpriteMap = previousHex;
            EngineFixture.Engine.HexSpriteMapClosing -= OnClosing;
            EngineFixture.Engine.FailMapActivation = null;
            AudioHost.SoundSystem = previousSound;
            AudioHost.SongPlayer = previousSongs;
            RtlHost.Files = previousFiles;
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void AFailedSetupLoadLeavesTheGameAndTheMusic()
    {
        using UnitMapScope scope = new();
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        SoundSystem? previousSound = AudioHost.SoundSystem;
        SongPlayer? previousSongs = AudioHost.SongPlayer;
        Action<string> previousMessage = LegacyApplication.MessageHandler;
        VolumeProbe probe = new();
        AudioHost.SoundSystem = probe;
        AudioHost.SongPlayer = new SongPlayer();
        List<string> shown = [];
        LegacyApplication.MessageHandler = shown.Add;
        General general = ui.Add(new General(ui)
        {
            Manager = new WindowManager(owner),
        });
        general.Manager.SetOverlayPriorityImmediately(1);
        general.Manager.OverlayPriority = 3;
        ProgressDialog progress = ui.Add(new ProgressDialog(ui));
        DialogControls.Fill(progress, owner);
        progress.Window.Visible = false;
        _ = ui.Add(new FileDialogWindow(ui));
        SetupEvents events = ui.Add(new SetupEvents(ui));
        events.SetupControl = new SetupControl(events);
        string missing = Path.Combine(EngineFixture.Root, $"missing-{Guid.NewGuid():N}.hsm");
        try
        {
            events.LoadMap(missing);

            Assert.Same(scope.Map, EngineFixture.Engine.StrategicMap);
            Assert.Equal(0, probe.FadeCount);
            Assert.False(progress.Window.Visible);
            Assert.Equal(1, general.Manager.OverlayPriority);
            Assert.Equal(3, general.Manager.PendingOverlayPriority);
            Assert.Contains(shown, filter: line => line.Contains(Path.GetFileName(missing), comparisonType: StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            events.SetupControl.Dispose();
            AudioHost.SoundSystem = previousSound;
            AudioHost.SongPlayer = previousSongs;
            LegacyApplication.MessageHandler = previousMessage;
        }
    }

    [Fact]
    public void AThrowingCompareLeavesTheListsUnlocked()
    {
        Probe primary = new();
        Probe partner = new();
        _ = primary.Add("b");
        _ = primary.Add("a");
        _ = partner.Add("b");
        _ = partner.Add("a");
        DelphiStringCollection[] linked = [partner];

        IOException error = Assert.Throws<IOException>(() => primary.SortStrings((_, _, _, _) => throw new IOException("compare"), linkedStrings: linked));

        Assert.Equal("compare", error.Message);
        Assert.Equal(0, primary.OpenUpdates);
        Assert.Equal(0, partner.OpenUpdates);
        _ = primary.Add("c");
        Assert.Equal(3, primary.Count);
    }

    // The your-turn window is at (80, 45) and is 480 by 343, so its bottom is 388.
    // The task bar is at y 432 and is 48 high. On the 480-high screen the two do not meet.
    // Game play settings need no seat. The password field and its buttons do.
    [Fact]
    public void SeatedCommandsDoNothingAndGamePlaySettingsOpenWhileNobodyIsSeated()
    {
        using UnitMapScope scope = new();
        scope.Map.Players.SetNumberOfPlayers(2);
        scope.Map.SeatedPlayer = null;
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        SoundSystem? previousSound = AudioHost.SoundSystem;
        AudioHost.SoundSystem = null;
        try
        {
            General general = ui.Add(new General(ui));
            general.Manager = new WindowManager(owner);
            MagicWindow magic = ui.Add(new MagicWindow(ui));
            SetMember(magic, name: nameof(MagicWindow.Window), value: new Window(owner));
            magic.Window.Visible = false;
            RelationWindow relations = ui.Add(new RelationWindow(ui));
            relations.MainWindow = new Window(owner) { Visible = false };
            TaskBar bar = ui.Add(new TaskBar(ui));
            PopupWindows popups = ui.Add(new PopupWindows(ui));
            GamePlayDialog settings = ui.Add(new GamePlayDialog(ui));
            SetMember(settings, name: nameof(GamePlayDialog.Window), value: new Window(owner) { Visible = false });

            bar.OV2BtnClick();
            bar.RelationsBtnClick();
            relations.ShowRelations(null);
            bar.TBNextButtonClick();
            popups.SettingsMenuSelect(new Menu(owner) { SelectedItem = 2 });
            popups.EndMenuSelect(new Menu(owner) { SelectedItem = 0 });
            magic.SpellIcnDraw(new Image(owner), surface: default);

            Assert.True(settings.Window.Visible);
            Assert.False(magic.Window.Visible);
            Assert.False(relations.MainWindow.Visible);
            Assert.Equal(0, PendingOverlay(general.Manager));
        }
        finally
        {
            AudioHost.SoundSystem = previousSound;
        }
    }

    [Fact]
    public void AnEventWindowClearsTheOverlayWhileTheRelationWindowStaysOpen()
    {
        using UnitMapScope scope = new();
        scope.Map.Players.SetNumberOfPlayers(2);
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        General general = ui.Add(new General(ui));
        general.Manager = new WindowManager(owner);
        _ = ui.Add(new ConfirmationDialog(ui));
        RelationWindow relations = ui.Add(new RelationWindow(ui));
        relations.MainWindow = new Window(owner) { Visible = true };
        CombatChoice choice = ui.Add(new CombatChoice(ui));
        SetMember(choice, name: nameof(CombatChoice.Window), value: new Window(owner));
        SetMember(choice, name: nameof(CombatChoice.FightButton), value: new Button(owner));
        SetMember(choice, name: nameof(CombatChoice.CancelButton), value: new Button(owner));
        SetMember(choice, name: nameof(CombatChoice.TacticalCombatCheckBox), value: new CheckBox(owner));
        choice.Window.Hidden += (_, _) => choice.DlgHide();
        using CombatTypeRequestEventLog request = new(null, holder: EngineFixture.Engine);

        CombatChoice.ShowCombatType(choice, eventValue: request, done: static _ => { });
        Assert.Equal(49, PendingOverlay(general.Manager));
        Assert.True(choice.Window.Visible);
        choice.Window.Visible = false;

        Assert.Equal(0, PendingOverlay(general.Manager));
        Assert.False(choice.Window.Visible);
        Assert.True(relations.MainWindow.Visible);
    }

    // OverlayPriority stores the next value and Draw copies it. A headless test reads the stored value.
    private static int PendingOverlay(WindowManager manager) => manager.PendingOverlayPriority;

    private static void SetMember(object target, string name, object value)
    {
        PropertyInfo property = target.GetType().GetProperty(name)
            ?? throw new InvalidOperationException(name);
        property.SetValue(target, value: value);
    }

    private static JsonObject MapDocument()
    {
        JsonObject level = new JsonObject()
            .Add("$class", new JsonString("MapLevel"))
            .Add("$slot", new JsonInteger(0))
            .Add("Width", new JsonInteger(1))
            .Add("Height", new JsonInteger(1))
            .Add("Fields", new JsonArray().Add(new JsonArray().Add(new JsonObject().Add("HexSpriteList", new JsonArray()))));
        JsonObject container = new JsonObject()
            .Add("$class", new JsonString("MapContainer"))
            .Add("$slot", new JsonInteger(6))
            .Add("Width", new JsonInteger(48))
            .Add("Height", new JsonInteger(1))
            .Add("LevelCount", new JsonInteger(1))
            .Add("Children", new JsonArray().Add(level));
        JsonObject players = new JsonObject().Add("Children", new JsonArray()
            .Add(new JsonObject().Add("$class", new JsonString("Player")).Add("$slot", new JsonInteger(0)).Add("PlayerIndex", new JsonInteger(0)))
            .Add(new JsonObject().Add("$class", new JsonString("Player")).Add("$slot", new JsonInteger(1)).Add("PlayerIndex", new JsonInteger(1))));
        JsonObject root = new JsonObject()
            .Add("$class", new JsonString("StrategicMap"))
            .Add("Day", new JsonInteger(4))
            .Add("Players", players)
            .Add("StructureControl", new JsonObject().Add("CityCount", new JsonInteger(2)))
            .Add("Children", new JsonArray().Add(container));
        return new JsonObject()
            .Add("$format", new JsonString(OwnFormat.FormatName))
            .Add("$version", new JsonInteger(OwnFormat.CurrentVersion))
            .Add("$kind", new JsonString("save"))
            .Add("$container", new JsonObject().Add("profile", new JsonString("world-hsm")).Add("compression", new JsonString("cfs")).Add("level", new JsonInteger(2)))
            .Add("root", root);
    }

    private sealed class VolumeProbe : SoundSystem
    {
        public int FadeCount { get; private set; }

        public override bool FadeMusicVolume(int volume, int speed)
        {
            FadeCount++;
            return true;
        }

        public override bool PlaySong(string fileName, int fadeOut, int fadeIn, bool loop) => true;

        public override bool StopSong() => true;
    }

    private sealed class Probe : DelphiStringList
    {
        public int OpenUpdates => UpdateCount;
    }
}
