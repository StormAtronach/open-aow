using System.Reflection;
using Aow.Engine;
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Game.Audio;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Host;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.UI.Grids;
using Aow.Game.UI.Windows;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using Aow.Platform;

namespace Aow.Game.Tests;

/// <summary>
/// A successful load over a running game closes that game. A draw during the read sees the map
/// being read with the old windows hidden. A failed load clears ExitPending and leaves the error
/// up. The title screen's tutorial button is not driven here, because its hit test needs the
/// title images. That button calls the same load and start as the other doors.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class DialogReviewFold3Tests
{
    [Fact]
    public void LoadGameClosesTheRunningGame()
    {
        using RunningGame game = RunningGame.Open();
        string mapFile = game.WriteSave("over.oasg");

        bool loaded = General.LoadGame(game.General, name: mapFile);

        Assert.True(loaded, userMessage: FileBoundary.LastFailure?.ToString());
        AssertClosed(game, playStarted: false);
        Assert.Equal(1, game.Probe.FadeCount);
        Assert.Empty(game.Player.Songs);
        Assert.Same(game.OriginalCampaign, game.Engine.Campaign);
    }

    [Fact]
    public void SetupFileLoadClosesTheRunningGame()
    {
        using RunningGame game = RunningGame.Open();
        string mapFile = game.WriteSave("setup.oasg");
        using SetupControl control = QuietSetup(game);

        game.Setup.LoadMap(mapFile);

        AssertClosed(game, playStarted: false);
        Assert.Equal(1, game.Probe.FadeCount);
        Assert.Same(game.OriginalCampaign, game.Engine.Campaign);
        Assert.False(game.Progress.Window.Visible);
    }

    [Fact]
    public void SetupStreamLoadClosesTheRunningGame()
    {
        using RunningGame game = RunningGame.Open();
        using SetupControl control = QuietSetup(game);
        byte[] bytes = GameFiles.Write(MapDocument());
        control.Stream.Write(bytes, offset: 0, count: bytes.Length);
        control.Stream.Position = 0;

        game.Setup.LoadMap("stream.oasg");

        AssertClosed(game, playStarted: false);
        Assert.Equal(1, game.Probe.FadeCount);
        StrategicMap streamMap = game.Engine.StrategicMap ?? throw new InvalidOperationException("The loaded map is missing.");
        Assert.EndsWith("stream.oasg", streamMap.FileName, comparisonType: StringComparison.OrdinalIgnoreCase);
        Assert.False(game.Progress.Window.Visible);
    }

    [Fact]
    public void LoadHsmClosesTheRunningGameAndLeavesTheSong()
    {
        using RunningGame game = RunningGame.Open();
        string mapFile = game.WriteSave("headless.oasg");
        string songs = Path.Combine(game.User, "Songs");
        _ = Directory.CreateDirectory(songs);
        File.WriteAllBytes(Path.Combine(songs, "keep.it"), bytes: [.. "IMPM"u8, .. "Ti"u8]);
        string previousBase = AudioHost.BaseSoundEnginePath;
        AudioHost.BaseSoundEnginePath = game.User + Path.DirectorySeparatorChar;
        try
        {
            _ = game.Player.Songs.Add("Songs\\keep.it");

            game.Engine.LoadHsm(mapFile, edit: false, progress: null, profile: GameProfile.WorldMap);

            AssertClosed(game, playStarted: false);
            Assert.Equal(0, game.Probe.FadeCount);
            Assert.Equal("Songs\\keep.it", game.Player.Songs[0]);
            Assert.Same(game.OriginalCampaign, game.Engine.Campaign);
        }
        finally
        {
            AudioHost.BaseSoundEnginePath = previousBase;
        }
    }

    [Fact]
    public void FileDialogLoadClosesTheRunningGame()
    {
        using RunningGame game = RunningGame.Open();
        _ = game.WriteSave("picked.oasg");
        game.EnsureCampaignClass();
        Assert.Null(game.Engine.Campaign);
        game.Engine.NewCampaign(WorldMapCampaign.ClassId);
        Assert.NotNull(game.Engine.Campaign);
        Assert.True(RtlHost.Files.SetCurrentDirectory(game.SaveDirectory));
        game.FileDialog.Mode = 0;
        game.FileDialog.SaveFileNameEdit.Text = "picked.oasg";

        game.FileDialog.OpenbutClick();

        AssertClosed(game, playStarted: true);
        Assert.Equal(1, game.Probe.FadeCount);
        Assert.Null(game.Engine.Campaign);
        Assert.False(game.FileDialog.Window.Visible);
        StrategicMap picked = game.Engine.StrategicMap ?? throw new InvalidOperationException("The loaded map is missing.");
        Assert.False(picked.ExitPending);
    }

    [Fact]
    public void Pop3LoadClosesTheRunningGame()
    {
        using RunningGame game = RunningGame.Open();
        string mailDir = Path.Combine(game.User, "EmailIn");
        _ = Directory.CreateDirectory(mailDir);
        File.WriteAllBytes(Path.Combine(mailDir, "mail.oasg"), bytes: GameFiles.Write(MapDocument()));
        _ = game.Pop3.FoundEmailGamesList.Items.Add("mail.oasg");
        game.Pop3.FoundEmailGamesList.Selected = 0;

        game.Pop3.StartBtnClick();

        AssertClosed(game, playStarted: true);
        Assert.Equal(1, game.Probe.FadeCount);
        Assert.Same(game.OriginalCampaign, game.Engine.Campaign);
    }

    [Fact]
    public void WorldMapState7LoadClosesTheRunningGame()
    {
        using RunningGame game = RunningGame.Open();
        string scenarioDir = Path.Combine(game.User, "Scenario", "Campaign");
        _ = Directory.CreateDirectory(scenarioDir);
        File.WriteAllBytes(Path.Combine(scenarioDir, "next.hsm"), bytes: GameFiles.Write(MapDocument()));
        game.EnsureCampaignClass();
        game.Engine.NewCampaign(WorldMapCampaign.ClassId);
        WorldMapCampaign campaign = game.Engine.Campaign ?? throw new InvalidOperationException("The campaign is missing.");
        WorldMapCampaignScenario current = Scenario(campaign, id: 10);
        WorldMapCampaignScenario next = Scenario(campaign, id: 11);
        current.SetPath(0, value: next.Id);
        SetFileName(next, value: "next.hsm");
        campaign.CurrentScenarioId = 0;
        campaign.SelectNextScenario(1);
        campaign.State = 7;
        // Scenario setup reads the human leader. A leader stored on the player is registered
        // during the read, and the hero list clear that follows retires it. The installed map
        // receives one before that setup runs.
        void PlantLeader(object? sender, GameMapEventArgs args)
        {
            _ = sender;
            if (args.Map is not StrategicMap loaded || loaded.Players.Count < 2)
            {
                return;
            }

            Player player = loaded.Players.GetPlayers(1);
            if (player.Leader is not null)
            {
                return;
            }

            Leader leader = new(null) { Holder = game.Engine, Player = player.PlayerIndex };
            player.SetLeader(leader);
            _ = loaded.HeroControl.RegisterHero(leader);
        }

        game.Engine.HexSpriteMapLoaded += PlantLeader;
        try
        {
            game.World.UpdateCampaignState();
        }
        finally
        {
            game.Engine.HexSpriteMapLoaded -= PlantLeader;
        }

        Assert.True(
            game.Closing == 1,
            userMessage: $"state={campaign.State} next={campaign.NextScenarioId} failure={FileBoundary.LastFailure}");
        AssertClosed(game, playStarted: true);
        Assert.Equal(8, campaign.State);
        Assert.True(campaign.ScenarioStarted);
        Assert.Equal(-1, campaign.NextScenarioId);
        Assert.Same(campaign, game.Engine.Campaign);
        Assert.Equal(1, game.Probe.FadeCount);
    }

    [Fact]
    public void ADeferredLibraryMessageWaitsForTheWindowsAfterLoad()
    {
        using RunningGame game = RunningGame.Open();
        string mapFile = game.WriteSave("deferred-message.oasg");
        ShowMagicAndRelation(game);
        game.Engine.FailMapActivation = _ => game.Engine.DeferUserMessage("An old user library was not loaded.");
        Action<string> previousMessage = LegacyApplication.MessageHandler;
        List<(string Text, bool MagicVisible, bool RelationVisible, bool Installed)> messages = [];
        try
        {
            LegacyApplication.MessageHandler = text => messages.Add((text, game.Magic.Visible, game.Relation.Visible, !ReferenceEquals(game.OldMap, game.Engine.HexSpriteMap)));
            Assert.True(General.LoadGame(game.General, name: mapFile), userMessage: FileBoundary.LastFailure?.ToString());
        }
        finally
        {
            LegacyApplication.MessageHandler = previousMessage;
        }

        (string text, bool magicVisible, bool relationVisible, bool installed) = Assert.Single(messages);
        Assert.Equal("An old user library was not loaded.", text);
        Assert.False(magicVisible);
        Assert.False(relationVisible);
        Assert.True(installed);
    }

    [Fact]
    public void DebugKeysLoadOverTheRunningGame()
    {
        using RunningGame game = RunningGame.Open();
        string custom = Path.Combine(game.User, "Scenario", "Custom");
        _ = Directory.CreateDirectory(custom);
        byte[] bytes = GameFiles.Write(MapDocument());
        File.WriteAllBytes(Path.Combine(custom, "Crap.hsm"), bytes);
        File.WriteAllBytes(Path.Combine(custom, "demomap.hsm"), bytes);
        game.Engine.Debug = true;
        LegacyApplication.Application.ExeName = Path.Combine(game.User, "AoW.exe");

        game.General.ManagerKeyDown(122, shift: ShiftStates.None);

        AssertClosed(game, playStarted: true);
        Assert.Equal(1, game.Probe.FadeCount);
        ShowMagicAndRelation(game);

        game.General.ManagerKeyDown(123, shift: ShiftStates.None);

        Assert.Equal(2, game.Closing);
        Assert.False(game.Magic.Visible);
        Assert.False(game.Relation.Visible);
        Assert.NotNull(game.Engine.StrategicMap);
        Assert.Same(game.Engine.StrategicMap, game.MapWindow.MapViewer.HexSpriteMap);
        Assert.Equal(2, game.Probe.FadeCount);
        Assert.Same(game.OriginalCampaign, game.Engine.Campaign);
    }

    [Fact]
    public void StartedCampaignLoadClosesTheRunningGame()
    {
        using RunningGame game = RunningGame.Open();
        string mapFile = game.WriteSave("live.oasg");
        Assert.True(General.LoadGame(game.General, name: mapFile), userMessage: FileBoundary.LastFailure?.ToString());
        ShowMagicAndRelation(game);
        game.EnsureCampaignClass();
        game.Engine.NewCampaign(WorldMapCampaign.ClassId);
        WorldMapCampaign started = game.Engine.Campaign ?? throw new InvalidOperationException("The campaign is missing.");
        started.ScenarioStarted = true;
        Assert.True(RtlHost.Files.SetCurrentDirectory(game.SaveDirectory));
        game.Engine.SaveCampaign("started.oacg");
        game.FileDialog.Mode = 0;
        game.FileDialog.SaveFileNameEdit.Text = "started.oacg";

        game.FileDialog.OpenbutClick();

        Assert.Equal(2, game.Closing);
        Assert.False(game.Magic.Visible);
        Assert.False(game.Relation.Visible);
        WorldMapCampaign installedCampaign = game.Engine.Campaign ?? throw new InvalidOperationException("The campaign is missing.");
        Assert.True(installedCampaign.ScenarioStarted);
        Assert.NotNull(game.Engine.StrategicMap);
        Assert.Same(game.Engine.StrategicMap, game.MapWindow.MapViewer.HexSpriteMap);
        Assert.False(game.FileDialog.Window.Visible);
    }

    [Fact]
    public void ADrawDuringTheReadSeesOneGame()
    {
        using RunningGame game = RunningGame.Open();
        string mapFile = game.WriteSave("reading.oasg");
        game.OldMap.ExecuteExitGame();
        bool drew = false;
        string? during = null;
        string? drawError = null;
        game.Engine.FailMapActivation = _ =>
        {
            during = $"same={ReferenceEquals(game.OldMap, game.Engine.HexSpriteMap)} magic={game.Magic.Visible} relation={game.Relation.Visible} map={game.MapWindow.MainWindow.Visible} viewer={ReferenceEquals(game.OldMap, game.MapWindow.MapViewer.HexSpriteMap)} progress={game.Progress.Window.Visible} exit={game.OldMap.ExitPending} children={game.General.Manager.Children.Count}";
            try
            {
                // The harness manager has no background image. Setup clears IsDrawn when the
                // size flag is clear, and that draw paints the missing image. The flags stay
                // set so the child pass is the draw, and the hidden windows stay out of it.
                WindowManager manager = game.General.Manager;
                manager.Valid = true;
                manager.Sized = true;
                manager.Aligned = true;
                manager.IsDrawn = true;
                game.Progress.Window.Valid = true;
                game.Progress.Window.Sized = true;
                game.Progress.Window.Aligned = true;
                game.Progress.Window.IsDrawn = true;
                using DataSurface surface = new(width: 80, height: 40, pixelFormatId: PixelFormat.Rgb555, palette: null);
                game.General.Manager.DrawSurface(surface);
                drew = true;
            }
            catch (Exception error)
            {
                drawError = error.ToString();
            }

            throw new IOException("activation failed");
        };

        bool loaded = General.LoadGame(game.General, name: mapFile);

        Assert.True(drew, userMessage: $"{during} draw={drawError} failure={FileBoundary.LastFailure}");
        Assert.False(loaded);
        Assert.Same(game.OldMap, game.Engine.HexSpriteMap);
        Assert.True(game.Magic.Visible);
        Assert.True(game.Relation.Visible);
        Assert.True(game.MapWindow.MainWindow.Visible);
        Assert.False(game.Progress.Window.Visible);
        Assert.False(game.OldMap.ExitPending);
        Assert.Equal(0, game.Closing);
        Assert.Equal(0, game.Probe.FadeCount);
        Assert.Equal(0, game.Destroyed);
    }

    [Fact]
    public void AFailedFileLoadClearsExitPendingAndShowsTheError()
    {
        using RunningGame game = RunningGame.Open();
        _ = game.WriteSave("bad.oasg");
        Assert.True(RtlHost.Files.SetCurrentDirectory(game.SaveDirectory));
        game.FileDialog.Mode = 0;
        game.FileDialog.SaveFileNameEdit.Text = "bad.oasg";
        bool sawExit = false;
        game.Engine.FailMapActivation = _ =>
        {
            sawExit = game.OldMap.ExitPending;
            throw new IOException("activation failed");
        };

        game.FileDialog.OpenbutClick();

        Assert.True(sawExit);
        Assert.False(game.OldMap.ExitPending);
        Assert.Same(game.OldMap, game.Engine.HexSpriteMap);
        Assert.True(game.Magic.Visible);
        Assert.True(game.Relation.Visible);
        Assert.True(game.Message.Window.Visible);
        Assert.True(game.Message.MessageMemo.Items.Count > 0);
        Assert.False(game.FileDialog.Window.Visible);
        Assert.Equal(0, game.Closing);
        Assert.Equal(0, game.Probe.FadeCount);
        StrategicMap kept = game.Engine.StrategicMap ?? throw new InvalidOperationException("The running map is missing.");
        Assert.False(kept.ExitPending);
    }

    [Fact]
    public void ANarrowLoadRefusalKeepsTheRunningGameAndShowsTheErrorAfterWindowsReturn()
    {
        using RunningGame game = RunningGame.Open();
        JsonObject document = GameFiles.Import(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(InstalledSave.Save)!, "After the Fall 1.asg")), GameProfile.WorldMap.Profile, kind: "save", fileName: "After the Fall 1.asg").Document;
        Assert.True(NarrowFirstArmyLocation(document["root"]!));
        string mapFile = Path.Combine(game.SaveDirectory, "narrow.oasg");
        File.WriteAllBytes(mapFile, bytes: GameFiles.Write(document));
        FileLogRecord? previousFailure = FileBoundary.LastFailure;

        bool loaded = General.LoadGame(game.General, name: mapFile);
        Assert.False(loaded, userMessage: $"failure={FileBoundary.LastFailure}");
        Assert.Contains("Location", FileBoundary.LastFailure?.ToString(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("X", FileBoundary.LastFailure?.ToString(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("300", FileBoundary.LastFailure?.ToString(), comparisonType: StringComparison.Ordinal);
        game.FileDialog.PresentLoadFailure(mapFile, previousFailure: previousFailure!);

        Assert.Same(game.OldMap, game.Engine.HexSpriteMap);
        Assert.True(game.Magic.Visible);
        Assert.True(game.Relation.Visible);
        Assert.True(game.Message.Window.Visible);
        Assert.Contains("Location", game.Message.MessageMemo.Items.Text, comparisonType: StringComparison.Ordinal);
        Assert.Contains("X", game.Message.MessageMemo.Items.Text, comparisonType: StringComparison.Ordinal);
        Assert.Contains("300", game.Message.MessageMemo.Items.Text, comparisonType: StringComparison.Ordinal);
        Assert.Equal(0, game.Closing);
        Assert.Equal(0, game.Probe.FadeCount);
    }

    [Fact]
    public void GamePlaySettingsSaveWithoutASeat()
    {
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        SoundSystem? previousSound = AudioHost.SoundSystem;
        AudioHost.SoundSystem = null;
        GameEngine engine = EngineFixture.Engine;
        GameMap? parked = engine.HexSpriteMap;
        bool previousAuto = engine.Registry.GetAutoSave();
        bool previousSkip = engine.Registry.GetSkipIntro();
        GameSettings.MovementSpeed previousSpeed = engine.Registry.GetMovementSpeed();
        GameSettings.CombatResolveMode previousCombat = engine.Registry.GetCombatResolveMode();
        StrategicMap? map = null;
        try
        {
            _ = ui.Add(new General(ui));
            map = engine.CreateEngineObject<StrategicMap>(StrategicMap.ClassId, owner: engine);
            engine.HexSpriteMap = map;
            map.SeatedPlayer = null;
            string settings = map.Players.Count > 0 ? map.Players.GetPlayers(0).Settings : "";
            GamePlayDialog dialog = ui.Add(new GamePlayDialog(ui));
            FillControls(dialog, owner);

            _ = dialog.MovementSpeedComboBox.Items.Add("Normal");
            _ = dialog.MovementSpeedComboBox.Items.Add("Fast");
            _ = dialog.MovementSpeedComboBox.Items.Add("Very fast");
            dialog.WindowShow();
            Assert.Null(map.SeatedPlayer);
            dialog.AutoSaveCheckBox.Checked = !previousAuto;
            dialog.OKBtnClick();
            dialog.ChangePasswordBtnClick();

            Assert.Equal(!previousAuto, actual: engine.Registry.GetAutoSave());
            Assert.Equal(previousSkip, actual: engine.Registry.GetSkipIntro());
            Assert.Equal(previousSpeed, engine.Registry.GetMovementSpeed());
            Assert.Equal(previousCombat, engine.Registry.GetCombatResolveMode());
            Assert.Equal(settings, map.Players.Count > 0 ? map.Players.GetPlayers(0).Settings : "");
            Assert.False(dialog.Window.Visible);
        }
        finally
        {
            engine.Registry.SetAutoSave(previousAuto);
            engine.Registry.SetSkipIntro(previousSkip);
            engine.Registry.SetMovementSpeed(previousSpeed);
            engine.Registry.SetCombatResolveMode(previousCombat);
            if (map is not null)
            {
                if (ReferenceEquals(engine.HexSpriteMap, map))
                {
                    engine.HexSpriteMap = parked;
                }

                map.Dispose();
            }

            AudioHost.SoundSystem = previousSound;
        }
    }

    [Fact]
    public void FinishDialogShowsTheHeldEvent()
    {
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        MessageDialog dialog = ui.Add(new MessageDialog(ui));
        FillControls(dialog, owner);
        dialog.Window.Visible = true;
        _ = dialog.MessageMemo.Items.Add("notice");
        int heldDone = 0;
        int shownDone = 0;
        MessageEventLog held = new(null, holder: EngineFixture.Engine);
        MessageEventLog shown = new(null, holder: EngineFixture.Engine);
        try
        {
            _ = held.Message.Add("held-a");
            _ = shown.Message.Add("shown-b");
            MessageDialog.ShowMessageEvent(dialog, eventValue: held, done: _ => heldDone++);
            MessageDialog.ShowMessageEvent(dialog, eventValue: shown, done: _ => shownDone++);

            dialog.FinishDialog();

            Assert.Equal(0, heldDone);
            Assert.Equal(1, shownDone);
            Assert.True(dialog.Window.Visible);
            Assert.Contains("held-a", dialog.MessageMemo.Items.Text, comparisonType: StringComparison.Ordinal);

            dialog.FinishDialog();

            Assert.Equal(1, heldDone);
            Assert.Equal(1, shownDone);
            Assert.False(dialog.Window.Visible);
        }
        finally
        {
            held.Dispose();
            shown.Dispose();
        }
    }

    // A dungeon the fixture engine does not register is dropped and the load goes on. The list
    // is a child of the window manager, the same place the layout puts the message window.
    [Fact]
    public void ALoadThatDropsAnObjectLeavesTheListUp()
    {
        using RunningGame game = RunningGame.Open();
        Assert.False(game.Engine.ClassTable.ContainsKey(EngineClass.Of<Dungeon>().ClassId));
        File.WriteAllBytes(Path.Combine(game.SaveDirectory, "dropped.oasg"), bytes: GameFiles.Write(MapDocument(dropDungeon: true)));
        game.Message.Window.SetOwner(game.General.Manager);
        game.Message.Window.Visible = false;
        Assert.True(RtlHost.Files.SetCurrentDirectory(game.SaveDirectory));
        game.FileDialog.Mode = 0;
        game.FileDialog.SaveFileNameEdit.Text = "dropped.oasg";

        game.FileDialog.OpenbutClick();

        Assert.NotSame(game.OldMap, game.Engine.HexSpriteMap);
        Assert.True(game.Message.Window.Visible);
        Assert.Contains("could not be read", game.Message.MessageMemo.Items.Text, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedStartedCampaignLeavesTheErrorUp()
    {
        using RunningGame game = RunningGame.Open();
        string mapFile = game.WriteSave("live.oasg");
        Assert.True(General.LoadGame(game.General, name: mapFile), userMessage: FileBoundary.LastFailure?.ToString());
        ShowMagicAndRelation(game);
        game.EnsureCampaignClass();
        game.Engine.NewCampaign(WorldMapCampaign.ClassId);
        WorldMapCampaign started = game.Engine.Campaign ?? throw new InvalidOperationException("The campaign is missing.");
        started.ScenarioStarted = true;
        Assert.True(RtlHost.Files.SetCurrentDirectory(game.SaveDirectory));
        game.Engine.SaveCampaign("started.oacg");
        StrategicMap running = game.Engine.StrategicMap ?? throw new InvalidOperationException("The running map is missing.");
        game.Message.Window.SetOwner(game.General.Manager);
        game.Message.Window.Visible = false;
        game.FileDialog.Window.Visible = true;
        game.FileDialog.Mode = 0;
        game.FileDialog.SaveFileNameEdit.Text = "started.oacg";
        bool saw = false;
        game.Engine.FailMapActivation = _ =>
        {
            saw = true;
            throw new IOException("activation failed");
        };

        game.FileDialog.OpenbutClick();

        Assert.True(saw);
        Assert.Same(running, game.Engine.HexSpriteMap);
        Assert.True(game.Magic.Visible);
        Assert.True(game.Relation.Visible);
        Assert.True(game.FileDialog.Window.Visible);
        Assert.True(game.Message.Window.Visible);
        Assert.True(game.Message.MessageMemo.Items.Count > 0);
        Assert.Equal(1, game.Closing);
    }

    [Fact]
    public void ARefusedMapLoadClearsExitPending()
    {
        using RunningGame game = RunningGame.Open();
        game.OldMap.ExecuteExitGame();
        Assert.True(game.OldMap.ExitPending);

        game.FileDialog.LoadSelectedGame(Path.Combine(game.SaveDirectory, "missing.oasg"));

        Assert.False(game.OldMap.ExitPending);
        Assert.Same(game.OldMap, game.Engine.HexSpriteMap);
        Assert.True(game.Message.Window.Visible);
    }

    [Fact]
    public void ARefusedCampaignLoadClearsExitPending()
    {
        using RunningGame game = RunningGame.Open();
        game.EnsureCampaignClass();
        game.OldMap.ExecuteExitGame();
        Assert.True(game.OldMap.ExitPending);

        game.FileDialog.LoadSelectedGame(Path.Combine(game.SaveDirectory, "missing.oacg"));

        Assert.False(game.OldMap.ExitPending);
        Assert.Same(game.OldMap, game.Engine.HexSpriteMap);
        Assert.True(game.Message.Window.Visible);
    }

    private static void AssertClosed(RunningGame game, bool playStarted)
    {
        Assert.Equal(1, game.Closing);
        Assert.Equal(1, game.Destroyed);
        Assert.False(game.Magic.Visible);
        Assert.False(game.Relation.Visible);
        Assert.NotNull(game.Engine.StrategicMap);
        Assert.NotSame(game.OldMap, game.Engine.HexSpriteMap);
        Assert.Same(game.Engine.StrategicMap, LinkedMap(game.Control));
        if (playStarted)
        {
            Assert.Same(game.Engine.StrategicMap, game.MapWindow.MapViewer.HexSpriteMap);
        }
        else
        {
            Assert.Null(game.MapWindow.MapViewer.HexSpriteMap);
        }
    }

    private static void ShowMagicAndRelation(RunningGame game)
    {
        // A started game is not in the hidden-windows state. The next close has to record the
        // windows the player opened again.
        game.General.WindowsHidden = false;
        game.Magic.SetVisibleWithoutUpdate(true);
        game.Relation.SetVisibleWithoutUpdate(true);
        game.MapWindow.MainWindow.SetVisibleWithoutUpdate(true);
    }

    private static SetupControl QuietSetup(RunningGame game)
    {
        SetupControl control = new(game.Setup, host: new QuietHost(), transport: SetupTransport.Unported);
        game.Setup.SetupControl = control;
        return control;
    }

    private static WorldMapCampaignScenario Scenario(WorldMapCampaign campaign, int id)
    {
        WorldMapCampaignScenario scenario = new(null) { Holder = EngineFixture.Engine, Id = id };
        scenario.SetOwner(campaign.Scenarios);
        return scenario;
    }

    private static void SetFileName(CampaignScenario scenario, string value)
    {
        FieldInfo field = typeof(CampaignScenario).GetField("<FileName>k__BackingField", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The scenario file name is missing.");
        field.SetValue(obj: scenario, value: value);
    }

    private static StrategicMap? LinkedMap(MapControl control)
    {
        FieldInfo field = typeof(MapControl).GetField(name: "_linkedMap", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The map control link is missing.");
        return field.GetValue(control) as StrategicMap;
    }

    private static void FillControls(object dialog, Component owner)
    {
        foreach (PropertyInfo property in dialog.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (property.GetIndexParameters().Length != 0 || property.GetSetMethod(nonPublic: true) is null || !typeof(Component).IsAssignableFrom(property.PropertyType) || property.GetValue(dialog) is not null)
            {
                continue;
            }

            ConstructorInfo? constructor = property.PropertyType.GetConstructor([typeof(Component)]);
            MethodInfo? setter = property.GetSetMethod(nonPublic: true);
            if (constructor is null || setter is null)
            {
                continue;
            }

            _ = setter.Invoke(obj: dialog, parameters: [constructor.Invoke([owner])]);
        }
    }

    private static bool NarrowFirstArmyLocation(JsonValue value, bool inArmy = false)
    {
        if (value is JsonObject objectValue)
        {
            bool armyMember = inArmy || objectValue["$class"] is JsonString { Value: "Army" };
            if (armyMember && objectValue["Location"] is JsonObject location)
            {
                location.Find("X")!.Value = new JsonInteger(300);
                return true;
            }

            foreach (JsonMember member in objectValue.Members)
            {
                if (NarrowFirstArmyLocation(member.Value, inArmy: armyMember || member.Name == "Army"))
                {
                    return true;
                }
            }
        }
        else if (value is JsonArray array)
        {
            foreach (JsonValue item in array.Items)
            {
                if (NarrowFirstArmyLocation(item, inArmy))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static JsonObject MapDocument(bool dropDungeon = false)
    {
        JsonArray sprites = new();
        if (dropDungeon)
        {
            _ = sprites.Add(new JsonObject()
                .Add("$class", new JsonString("Dungeon"))
                .Add("ResourceId", new JsonInteger(424_242)));
        }

        JsonObject level = new JsonObject()
            .Add("$class", new JsonString("MapLevel"))
            .Add("$slot", new JsonInteger(0))
            .Add("Width", new JsonInteger(1))
            .Add("Height", new JsonInteger(1))
            .Add("Fields", new JsonArray().Add(new JsonArray().Add(new JsonObject().Add("HexSpriteList", sprites))));
        JsonObject container = new JsonObject()
            .Add("$class", new JsonString("MapContainer"))
            .Add("$slot", new JsonInteger(6))
            .Add("Width", new JsonInteger(48))
            .Add("Height", new JsonInteger(1))
            .Add("LevelCount", new JsonInteger(1))
            .Add("Children", new JsonArray().Add(level));
        JsonObject player1 = new JsonObject()
            .Add("$class", new JsonString("Player"))
            .Add("$slot", new JsonInteger(1))
            .Add("PlayerIndex", new JsonInteger(1));
        JsonObject players = new JsonObject().Add("Children", new JsonArray()
            .Add(new JsonObject().Add("$class", new JsonString("Player")).Add("$slot", new JsonInteger(0)).Add("PlayerIndex", new JsonInteger(0)))
            .Add(player1));
        JsonObject root = new JsonObject()
            .Add("$class", new JsonString("StrategicMap"))
            .Add("Day", new JsonInteger(4))
            .Add("CurrentPlayer", new JsonInteger(1))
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

    private sealed class QuietHost : ISetupHost
    {
        public void LoadMap(string fileName) => _ = fileName;

        public void CustomizeLeader(CustomizeLeaderControl control) => _ = control;

        public void CloseIncompatibleSession(int majorVersion, int minorVersion)
        {
            _ = majorVersion;
            _ = minorVersion;
        }

        public void StartGame()
        {
        }

        public void Synchronize()
        {
        }

        public void SendFailed()
        {
        }

        public void EjectPlayer(int remoteId) => _ = remoteId;
    }

    private sealed class VolumeProbe : SoundSystem
    {
        public int FadeCount { get; private set; }

        public override bool SfxEnabled => false;

        public override bool MusicEnabled => false;

        public override int MusicVolume => 0;

        public override bool FadeMusicVolume(int volume, int speed)
        {
            _ = volume;
            _ = speed;
            FadeCount++;
            return true;
        }

        public override bool SetMusicVolume(int volume)
        {
            _ = volume;
            return true;
        }

        public override bool PlaySong(string fileName, int fadeOut, int fadeIn, bool loop)
        {
            _ = fileName;
            _ = fadeOut;
            _ = fadeIn;
            _ = loop;
            return true;
        }

        public override bool StopSong() => true;
    }

    private sealed class RunningGame : IDisposable
    {
        private readonly SoundSystem? _sound;
        private readonly SongPlayer? _songs;
        private readonly IFileSystem _files;
        private readonly string _executable;
        private readonly bool _debug;
        private readonly int _deferred;
        private readonly Action<string> _message;
        private readonly Action<GameMap>? _fail;
        private readonly string _directory;
        private readonly Component _bins;
        private readonly EventHandler<GameMapEventArgs> _onClosing;
        private readonly EventHandler _onDestroyed;
        private bool _disposed;

        private RunningGame()
        {
            _sound = AudioHost.SoundSystem;
            _songs = AudioHost.SongPlayer;
            _files = RtlHost.Files;
            _executable = LegacyApplication.Application.ExeName;
            _debug = EngineFixture.Engine.Debug;
            _deferred = GameHost.DeferredSetupAction;
            _message = LegacyApplication.MessageHandler;
            _fail = EngineFixture.Engine.FailMapActivation;
            _directory = Path.Combine(Path.GetTempPath(), $"open-aow-fold3-{Guid.NewGuid():N}");
            _bins = new Component();
            Engine = EngineFixture.Engine;
            Parked = Engine.HexSpriteMap;
            OriginalCampaign = Engine.Campaign;
            User = Path.Combine(_directory, "user");
            SaveDirectory = Path.Combine(User, "Save");
            Probe = new VolumeProbe();
            Player = new SongPlayer();
            _onClosing = (_, _) =>
            {
                Closing++;
                Events.TheMapDeactivateHexSpriteMap();
            };
            _onDestroyed = (_, _) => Destroyed++;
        }

        public GameEngine Engine { get; }

        public GameMap? Parked { get; }

        public WorldMapCampaign? OriginalCampaign { get; }

        public string User { get; }

        public string SaveDirectory { get; }

        public VolumeProbe Probe { get; }

        public SongPlayer Player { get; }

        public General General { get; private set; } = null!;

        public ProgressDialog Progress { get; private set; } = null!;

        public MapWindow MapWindow { get; private set; } = null!;

        public Window Magic { get; private set; } = null!;

        public Window Relation { get; private set; } = null!;

        public FileDialogWindow FileDialog { get; private set; } = null!;

        public MessageDialog Message { get; private set; } = null!;

        public SetupEvents Setup { get; private set; } = null!;

        public Pop3Dialog Pop3 { get; private set; } = null!;

        public WorldMap World { get; private set; } = null!;

        public MapEvents Events { get; private set; } = null!;

        public MapControl Control { get; private set; } = null!;

        public StrategicMap OldMap { get; private set; } = null!;

        public int Closing { get; private set; }

        public int Destroyed { get; private set; }

        public bool RegisteredCampaign { get; private set; }

        public static RunningGame Open()
        {
            RunningGame game = new();
            try
            {
                game.Build();
                return game;
            }
            catch
            {
                game.Dispose();
                throw;
            }
        }

        public string WriteSave(string name)
        {
            string path = Path.Combine(SaveDirectory, name);
            File.WriteAllBytes(path, bytes: GameFiles.Write(MapDocument()));
            return path;
        }

        public void EnsureCampaignClass()
        {
            EngineClass campaignClass = EngineClass.Of<WorldMapCampaign>();
            if (!Engine.ClassTable.ContainsKey(campaignClass.ClassId))
            {
                Engine.RegisterEngineClasses([campaignClass]);
                RegisteredCampaign = true;
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Engine.HexSpriteMapClosing -= _onClosing;
            Engine.FailMapActivation = _fail;
            Engine.Debug = _debug;
            GameHost.DeferredSetupAction = _deferred;
            LegacyApplication.Application.ExeName = _executable;
            LegacyApplication.MessageHandler = _message;
            Control?.Dispose();

            if (!ReferenceEquals(Engine.HexSpriteMap, Parked))
            {
                GameMap? extra = Engine.HexSpriteMap;
                Engine.HexSpriteMap = Parked;
                extra?.Dispose();
            }

            if (Engine.Campaign is not null && !ReferenceEquals(Engine.Campaign, OriginalCampaign))
            {
                Engine.CloseCampaign();
            }

            if (RegisteredCampaign)
            {
                Engine.UnregisterEngineClasses([EngineClass.Of<WorldMapCampaign>()]);
            }

            _bins.Dispose();
            AudioHost.SoundSystem = _sound;
            AudioHost.SongPlayer = _songs;
            RtlHost.Files = _files;
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }

        private void Build()
        {
            _ = Directory.CreateDirectory(Path.Combine(_directory, "root"));
            _ = Directory.CreateDirectory(SaveDirectory);
            AudioHost.SoundSystem = Probe;
            AudioHost.SongPlayer = Player;
            RtlHost.Files = new LayeredFileSystem(Path.Combine(_directory, "root"), userDirectory: User);
            Engine.StartupDirectory = User + Path.DirectorySeparatorChar;
            UIContext ui = new(Engine);
            General = ui.Add(new General(ui));
            General.GeneralCreate();
            General.Manager = new WindowManager(_bins);
            Progress = ui.Add(new ProgressDialog(ui));
            FillControls(Progress, owner: _bins);
            TitleScene title = ui.Add(new TitleScene(ui));
            FillControls(title, owner: _bins);
            title.Window.Visible = false;
            SoundDialog sound = ui.Add(new SoundDialog(ui));
            FillControls(sound, owner: _bins);
            PopupWindows popups = ui.Add(new PopupWindows(ui));
            FillControls(popups, owner: _bins);
            TitleWindow titleWindow = ui.Add(new TitleWindow(ui));
            FillControls(titleWindow, owner: _bins);
            TaskBar taskBar = ui.Add(new TaskBar(ui));
            FillControls(taskBar, owner: _bins);
            MapWindow = ui.Add(new MapWindow(ui));
            FillControls(MapWindow, owner: _bins);
            ScannerWindow scanner = ui.Add(new ScannerWindow(ui));
            FillControls(scanner, owner: _bins);
            Setup = ui.Add(new SetupEvents(ui));
            if (Setup.DirectPlay is null)
            {
                Setup.DirectPlay = new GDPlay();
            }

            RealmWindow realm = ui.Add(new RealmWindow(ui));
            FillControls(realm, owner: _bins);
            Events = ui.Add(new MapEvents(ui));
            PlayerInfoWindow playerInfo = ui.Add(new PlayerInfoWindow(ui));
            FillControls(playerInfo, owner: _bins);
            _ = ui.Add(new VideoDialog(ui));
            ControlWindow control = ui.Add(new ControlWindow(ui));
            FillControls(control, owner: _bins);
            UnitWindow unit = ui.Add(new UnitWindow(ui));
            FillControls(unit, owner: _bins);
            InfoWindow info = ui.Add(new InfoWindow(ui));
            FillControls(info, owner: _bins);
            ChatWindow chat = ui.Add(new ChatWindow(ui));
            FillControls(chat, owner: _bins);
            MagicWindow magic = ui.Add(new MagicWindow(ui));
            FillControls(magic, owner: _bins);
            RelationWindow relation = ui.Add(new RelationWindow(ui));
            FillControls(relation, owner: _bins);
            CombatScanner combatScanner = ui.Add(new CombatScanner(ui));
            FillControls(combatScanner, owner: _bins);
            CombatUnitInfo combatUnit = ui.Add(new CombatUnitInfo(ui));
            FillControls(combatUnit, owner: _bins);
            FileDialog = ui.Add(new FileDialogWindow(ui));
            FillControls(FileDialog, owner: _bins);
            Message = ui.Add(new MessageDialog(ui));
            FillControls(Message, owner: _bins);
            Pop3 = ui.Add(new Pop3Dialog(ui));
            FillControls(Pop3, owner: _bins);
            World = ui.Add(new WorldMap(ui));
            FillControls(World, owner: _bins);
            WindowManager manager = General.Manager;
            manager.IsDrawn = true;
            manager.Valid = true;
            manager.Sized = true;
            manager.Aligned = true;
            manager.WinWidth = 80;
            manager.WinHeight = 40;
            Progress.Window.SetOwner(manager);
            Progress.Window.Valid = false;
            Hold(magic.Window, manager);
            Hold(relation.MainWindow, manager);
            Hold(MapWindow.MainWindow, manager);
            Magic = magic.Window;
            Relation = relation.MainWindow;
            OldMap = Engine.CreateEngineObject<StrategicMap>(StrategicMap.ClassId, owner: Engine);
            OldMap.MapDestroying += _onDestroyed;
            Engine.HexSpriteMap = OldMap;
            Engine.HexSpriteMapClosing += _onClosing;
            MapWindow.MapViewer.HexSpriteMap = OldMap;
            Control = new MapControl(General);
        }

        private static void Hold(Window window, WindowManager manager)
        {
            window.SetOwner(manager);
            window.Valid = true;
            window.Visible = true;
            window.WinWidth = 40;
            window.WinHeight = 20;
        }
    }
}
