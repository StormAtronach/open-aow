using System.Buffers.Binary;
using System.Reflection;
using System.Security.Cryptography;
using Aow.Engine;
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Formats.Schema;
using Aow.Formats.Tree;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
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
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Graphics;
using Aow.Platform;

namespace Aow.Game.Tests;

/// <summary>
/// Selection hides the stat cells and draws a refused file as full-width rows in that strip.
/// Open shows the full text in a message, keeps the current map and campaign, and leaves the
/// exit clear. A vanished file is reported. A good file still fills the stats and loads.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class FileDialogPreviewErrorTests
{
    [Fact]
    public void ARefusedOpenKeepsTheMapAndTheCampaignAndNamesTheDiagnostic()
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        WorldMapCampaign campaign = EngineFixture.Engine.Campaign!;
        run.Write("bad.asg", contents: "{ \"x\": 1 }\n");
        run.List("bad.asg");
        int shownBefore = run.Shown.Count;
        run.Dialog.FileLBChange(run.Dialog.FileList);
        Assert.Equal(shownBefore, run.Shown.Count);
        AssertInline(run, fileName: "bad.asg", code: "E_FORMAT");

        int exitCount = 0;
        map.ExitingGame += (_, _) => exitCount++;
        run.Dialog.OpenbutClick();
        Assert.True(run.Shown.Count > shownBefore);
        AssertNames("bad.asg", code: "E_FORMAT", text: run.Shown[^1]);
        Assert.NotEqual("bad.asg", run.Shown[^1]);
        Assert.False(map.ExitPending);
        Assert.Equal(0, exitCount);
        DriveExitFrame(run);
        Assert.Same(map, EngineFixture.Engine.HexSpriteMap);
        Assert.Same(map, EngineFixture.Engine.StrategicMap);
        Assert.Same(campaign, EngineFixture.Engine.Campaign);
    }

    [Fact]
    public void ATreeReadFailureKeepsTheGameAndShowsALocatedDiagnostic()
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        WorldMapCampaign campaign = EngineFixture.Engine.Campaign!;
        run.WriteDocument("tree.oasg");
        string fullName = Path.Combine(RtlHost.Files.CurrentDirectory, "tree.oasg");
        Assert.NotNull(FileBoundary.Open(fullName, profile: GameProfile.WorldMap));
        run.UnregisterMapClass();
        run.List("tree.oasg");
        run.Dialog.SaveFileNameEdit.Text = "tree.oasg";
        run.Dialog.FileNameEdit.Text = "tree.oasg";
        int shownBefore = run.Shown.Count;
        run.Dialog.OpenbutClick();
        Assert.True(run.Shown.Count > shownBefore);
        string message = run.Shown[^1];
        AssertNames("tree.oasg", code: "E_CORRUPT", text: message);
        Assert.Contains("did not read", message, comparisonType: StringComparison.Ordinal);
        Assert.NotEqual(fullName, message);
        Assert.NotEqual("tree.oasg", message);
        Assert.Same(map, EngineFixture.Engine.HexSpriteMap);
        Assert.Same(map, EngineFixture.Engine.StrategicMap);
        Assert.Same(campaign, EngineFixture.Engine.Campaign);
    }

    [Fact]
    public void RefusedOpenDoesNotPoisonTheCachedPreviewReport()
    {
        using DialogRun run = new();
        run.Write("cached.oasg", contents: "{}\n");
        string fullName = Path.Combine(RtlHost.Files.CurrentDirectory, "cached.oasg");
        byte[] bytes;
        using (Stream input = RtlHost.Files.Open(fullName, mode: FileOpenMode.Read))
        {
            using MemoryStream memory = new();
            input.CopyTo(memory);
            bytes = memory.ToArray();
        }

        PreviewKey key = new(RtlHost.Files.Layer(fullName), Path: fullName, Profile: GameProfile.WorldMap.Name, Version: OwnFormat.CurrentVersion, Sha256: Convert.ToHexStringLower(SHA256.HashData(bytes)));
        GameFileReport report = new() { Operation = "preview", Profile = GameProfile.WorldMap, Validation = "passed" };
        FileBoundary.Previews.Clear();
        FileBoundary.Previews.Add(key, entry: new PreviewEntry([0], report));
        Assert.Null(FileBoundary.Open(fullName, profile: GameProfile.WorldMap, operation: "preview"));
        Assert.True(FileBoundary.Previews.TryGet(key, entry: out PreviewEntry? cachedEntry));
        Assert.Same(report, cachedEntry.Report);
        List<FileLogRecord> records = [];
        Action<FileLogRecord>? previousLog = FileBoundary.Log;
        FileBoundary.Log = records.Add;
        try
        {
            Assert.Empty(FileBoundary.ListingHeader(fullName, profile: GameProfile.WorldMap, count: 16));
        }
        finally
        {
            FileBoundary.Log = previousLog;
            FileBoundary.Previews.Clear();
        }

        FileLogRecord cached = Assert.Single(records);
        Assert.True(cached.Cached);
        Assert.True(cached.Succeeded);
    }

    [Fact]
    public void AGoodFilePreviewsFillsTheStatsAndLoads()
    {
        using DialogRun run = new();
        StrategicMap prior = run.InstallGame();
        run.PrepareLoadSurface();
        run.WriteDocument("good.oasg");
        run.List("good.oasg");
        int shownBefore = run.Shown.Count;
        run.Dialog.FileLBChange(run.Dialog.FileList);
        Assert.Equal(shownBefore, run.Shown.Count);
        Assert.Equal("1", run.Dialog.SavedPlayersLabel.Text);
        Assert.False(string.IsNullOrEmpty(run.Dialog.SavedSizeLabel.Text));
        Assert.Equal("2", run.Dialog.SavedTownsLabel.Text);
        Assert.Equal("4", run.Dialog.SavedTurnsLabel.Text);
        Assert.DoesNotContain("E_", run.Dialog.SavedPlayersLabel.Text, comparisonType: StringComparison.Ordinal);

        run.Dialog.OpenbutClick();
        StrategicMap? loaded = EngineFixture.Engine.StrategicMap;
        Assert.NotNull(loaded);
        Assert.NotSame(prior, loaded);
        Assert.Equal(4, loaded.Day);
        Assert.Equal(shownBefore, run.Shown.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SelectingAnotherSaveLeavesBothSeedsToTheSwitch(bool emulate)
    {
        using EmulatedOriginalBugs emulation = new(emulate);
        using DialogRun run = new();
        _ = run.InstallGame();
        run.WriteDocument("good.oasg");
        run.List("good.oasg");
        const int gameSeed = 123_456;
        const int pictureSeed = 654_321;
        DelphiRandom.RandSeed = gameSeed;
        PresentationRandom.SetSeed(pictureSeed, emulate: false);
        run.Dialog.FileLBChange(run.Dialog.FileList);
        int pictureAfter = PresentationRandom.GetSeed(emulate: false);
        if (emulate)
        {
            Assert.NotEqual(gameSeed, DelphiRandom.RandSeed);
            Assert.NotEqual(pictureSeed, pictureAfter);
        }
        else
        {
            Assert.Equal(gameSeed, DelphiRandom.RandSeed);
            Assert.Equal(pictureSeed, pictureAfter);
        }
    }

    [Fact]
    public void AVanishedFileOnOpenReportsAndKeepsTheGame()
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        WorldMapCampaign campaign = EngineFixture.Engine.Campaign!;
        run.WriteDocument("gone.oasg");
        run.WriteDocument("gone2.oasg");
        run.List("gone.oasg");
        run.Dialog.FileLBChange(run.Dialog.FileList);
        File.Delete(Path.Combine(run.User, "Save", "gone.oasg"));
        int shownBefore = run.Shown.Count;
        run.Dialog.OpenbutClick();
        Assert.True(run.Shown.Count > shownBefore);
        AssertNames("gone.oasg", code: "E_OUTPUT", text: run.Shown[^1]);
        Assert.Contains("cannot be read", run.Shown[^1], comparisonType: StringComparison.OrdinalIgnoreCase);
        Assert.Same(map, EngineFixture.Engine.HexSpriteMap);
        Assert.Same(map, EngineFixture.Engine.StrategicMap);
        Assert.Same(campaign, EngineFixture.Engine.Campaign);

        run.List("gone2.oasg");
        run.Dialog.FileLBChange(run.Dialog.FileList);
        File.Delete(Path.Combine(run.User, "Save", "gone2.oasg"));
        run.Dialog.Mode = 2;
        int shownMode2 = run.Shown.Count;
        run.Dialog.OpenbutClick();
        Assert.True(run.Shown.Count > shownMode2);
        AssertNames("gone2.oasg", code: "E_OUTPUT", text: run.Shown[^1]);
        Assert.Same(map, EngineFixture.Engine.HexSpriteMap);
        Assert.Same(map, EngineFixture.Engine.StrategicMap);
        Assert.Same(campaign, EngineFixture.Engine.Campaign);
    }

    // Issue 528. Load Game with a typed name the host refuses answers as a missing file and the
    // map stays. ab:c and a drive other than the virtual drive are refused on every host. Windows
    // also refuses "?". Linux and macOS accept "?" and report an ordinary missing file.
    [Fact]
    public void ATypedNameTheHostRefusesReportsNoSuchFileAndTheGameGoesOn()
    {
        using DialogRun run = new();
        _ = run.InstallGame();
        LayeredFileSystem files = (LayeredFileSystem)RtlHost.Files;
        char letter = files.VirtualDrive[0] == 'E' ? 'F' : 'E';
        OpenTypedName(run, name: "ab:c", expected: "no such file");
        OpenTypedName(run, name: $"{letter}:\\x.asg", expected: "no such file");
        OpenTypedName(run, name: "a?b", expected: OperatingSystem.IsWindows() ? "no such file" : "cannot be read");
        run.Dialog.Mode = 2;
        run.Dialog.FileNameEdit.Text = "ab:c";
        int shown = run.Shown.Count;
        run.Dialog.OpenbutClick();
        Assert.True(run.Shown.Count > shown);
        Assert.Contains("no such file", run.Shown[^1], comparisonType: StringComparison.OrdinalIgnoreCase);
        Assert.Same(EngineFixture.Engine.HexSpriteMap, EngineFixture.Engine.StrategicMap);
    }

    // A typed save the expansion refuses shows the file error a failed write shows. The dialog
    // stays open and its name and directory stay as they were.
    [Fact]
    public void ATypedSaveNameTheHostRefusesStaysInTheDialog()
    {
        using DialogRun run = new();
        _ = run.InstallGame();
        SetCampaign(EngineFixture.Engine, campaign: null);
        foreach (string name in RefusedSaveNames())
        {
            SaveTypedName(run, name: name, saveEvent: false);
        }
    }

    [Fact]
    public void ATypedCampaignSaveNameTheHostRefusesStaysInTheDialog()
    {
        using DialogRun run = new();
        _ = run.InstallGame();
        Assert.NotNull(EngineFixture.Engine.Campaign);
        foreach (string name in RefusedSaveNames())
        {
            SaveTypedName(run, name: name, saveEvent: false);
        }
    }

    [Fact]
    public void ATypedSaveEventNameTheHostRefusesStaysInTheDialog()
    {
        using DialogRun run = new();
        _ = run.InstallGame();
        SetCampaign(EngineFixture.Engine, campaign: null);
        foreach (string name in RefusedSaveNames())
        {
            SaveTypedName(run, name: name, saveEvent: true);
        }
    }

    [Fact]
    public void AFailedExitSaveWarnsAndLeavesTheExitClear()
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        SetCampaign(EngineFixture.Engine, campaign: null);
        List<string> warnings = [];
        map.ShowingMessage += (_, args) => warnings.Add(args.Info.Text);
        map.SetupPlayerControl(PlayMode.Simultaneous, connection: PlayerConnectionType.Local);
        map.SetModified();
        int calls = 0;
        bool lastExited = true;
        map.PlayerControl.ExitGame(ExitGameMode.Exit, (mode, exited) =>
        {
            calls++;
            lastExited = exited;
        });
        Assert.Equal(0, calls);
        SaveGameEventLog save = new(null, holder: map) { FileName = "ab:c" };
        Exception? error = Record.Exception(() => map.PlayerControl.ExitSaveGameCallback(save));
        Assert.Null(error);
        Assert.False(map.ExitPending);
        Assert.Equal(1, calls);
        Assert.False(lastExited);
        Assert.Contains("Could not save", warnings[^1], comparisonType: StringComparison.Ordinal);
        // The second exit does not set the flag again. A cleared flag skips the prompt.
        bool stillModified = map.Status.Contains(HexSpriteMapStatuses.Modified);
        map.PlayerControl.ExitGame(ExitGameMode.Exit, (mode, exited) =>
        {
            calls++;
            lastExited = exited;
        });
        Assert.Equal(1, calls);
        MessageEventLog cancel = new(null, holder: map);
        _ = cancel.Cancel();
        map.PlayerControl.SaveGameOnExitCallback(cancel);
        Assert.True(stillModified && calls == 2, userMessage: $"modified={stillModified} calls={calls} exited={lastExited}");
        Assert.False(lastExited);
        Assert.False(map.ExitPending);
    }

    [Fact]
    public void AFailedDirectExitSaveWarnsAndLeavesTheExitClear()
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        SetCampaign(EngineFixture.Engine, campaign: null);
        List<string> warnings = [];
        map.ShowingMessage += (_, args) => warnings.Add(args.Info.Text);
        map.SetupPlayerControl(PlayMode.Simultaneous, connection: PlayerConnectionType.Local);
        map.FileName = "";
        map.SetModified();
        int calls = 0;
        bool lastExited = true;
        map.PlayerControl.ExitGame(ExitGameMode.Exit, (mode, exited) =>
        {
            calls++;
            lastExited = exited;
        });
        Assert.Equal(0, calls);
        // The written name is a directory, so the replacement fails after the tree writer clears the flag.
        map.FileName = "blocked.asg";
        string written = FileBoundary.WriteName(map.FileName);
        _ = Directory.CreateDirectory(Path.Combine(run.User, "Save", written));
        MessageEventLog yes = new(null, holder: map);
        _ = yes.Yes();
        Exception? error = Record.Exception(() => map.PlayerControl.SaveGameOnExitCallback(yes));
        Assert.Null(error);
        Assert.False(map.ExitPending);
        Assert.Equal(1, calls);
        Assert.False(lastExited);
        Assert.Contains("Could not save", warnings[^1], comparisonType: StringComparison.Ordinal);
        bool stillModified = map.Status.Contains(HexSpriteMapStatuses.Modified);
        map.FileName = "";
        map.PlayerControl.ExitGame(ExitGameMode.Exit, (mode, exited) =>
        {
            calls++;
            lastExited = exited;
        });
        Assert.Equal(1, calls);
        MessageEventLog cancel = new(null, holder: map);
        _ = cancel.Cancel();
        map.PlayerControl.SaveGameOnExitCallback(cancel);
        Assert.True(stillModified && calls == 2, userMessage: $"modified={stillModified} calls={calls} exited={lastExited}");
        Assert.False(lastExited);
    }

    [Fact]
    public void AFailedConnectionExitSaveWarnsAndASecondExitLeaves()
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        SetCampaign(EngineFixture.Engine, campaign: null);
        List<string> warnings = [];
        map.ShowingMessage += (_, args) => warnings.Add(args.Info.Text);
        map.SetupPlayerControl(PlayMode.Simultaneous, connection: PlayerConnectionType.Local);
        map.SetModified();
        PlayerConnectionEventLog connection = new(null, holder: map);
        SaveGameEventLog save = new(null, holder: map) { FileName = "ab:c" };
        Exception? error = Record.Exception(() => connection.ExitSaveGameCallback(save));
        Assert.Null(error);
        Assert.False(map.ExitPending);
        Assert.Contains("Could not save", warnings[^1], comparisonType: StringComparison.Ordinal);
        bool stillModified = map.Status.Contains(HexSpriteMapStatuses.Modified);
        int calls = 0;
        bool lastExited = true;
        map.PlayerControl.ExitGame(ExitGameMode.Exit, (mode, exited) =>
        {
            calls++;
            lastExited = exited;
        });
        Assert.Equal(0, calls);
        MessageEventLog cancel = new(null, holder: map);
        _ = cancel.Cancel();
        map.PlayerControl.SaveGameOnExitCallback(cancel);
        Assert.True(stillModified && calls == 1, userMessage: $"modified={stillModified} calls={calls} exited={lastExited}");
        Assert.False(lastExited);
        Assert.False(map.ExitPending);
        save.FileName = "";
        connection.ExitSaveGameCallback(save);
        Assert.True(map.ExitPending);
    }

    [Fact]
    public void ARefusedStoredExitNameStaysInThePrompt()
    {
        using IDisposable isolation = InputFault.IsolateForTests();
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        SetCampaign(EngineFixture.Engine, campaign: null);
        // A NUL in the name is refused on every host. A question mark is a real character on Linux.
        map.FileName = "bad\u0000.asg";
        map.SetModified();
        map.SetupPlayerControl(PlayMode.Simultaneous, connection: PlayerConnectionType.Local);
        string prompt = "";
        map.ExecutingEventLog += (_, args) =>
        {
            if (args.Info.Log is MessageEventLog message && message.Message.Count > 0)
            {
                prompt = message.Message[0];
            }
        };
        int calls = 0;
        int postmortem = Directory.Exists(Path.Combine(run.User, "Postmortem")) ? Directory.GetFiles(Path.Combine(run.User, "Postmortem")).Length : 0;
        Exception? error = Record.Exception(() => map.PlayerControl.ExitGame(ExitGameMode.Exit, (mode, exited) => calls++));
        Assert.Null(error);
        Assert.Contains("bad\u0000.asg", prompt, comparisonType: StringComparison.Ordinal);
        Assert.Equal(0, calls);
        Assert.False(InputFault.StateUnknown);
        int written = Directory.Exists(Path.Combine(run.User, "Postmortem")) ? Directory.GetFiles(Path.Combine(run.User, "Postmortem")).Length : 0;
        Assert.Equal(postmortem, written);
    }

    [Fact]
    public void ARefusedStoredSaveNameStaysInTheDialog()
    {
        using IDisposable isolation = InputFault.IsolateForTests();
        using DialogRun run = new();
        _ = run.InstallGame();
        SetCampaign(EngineFixture.Engine, campaign: null);
        SetMember(run.Dialog, nameof(FileDialogWindow.TitleLabel), new Label(run.Owner));
        SetMember(run.Dialog, nameof(FileDialogWindow.OpenButton), new Button(run.Owner));
        SetMember(run.Dialog, nameof(FileDialogWindow.SavePanel), new Panel(run.Owner));
        SetMember(run.Dialog, nameof(FileDialogWindow.NewPanel), new Panel(run.Owner));
        SetMember(run.Dialog, nameof(FileDialogWindow.DriveComboBox), new ComboBox(run.Owner));
        run.Dialog.Directory = RtlHost.Files.CurrentDirectory;
        run.Dialog.LastFileName = "bad\u0000.asg";
        run.Dialog.Mode = 1;
        int shown = run.Shown.Count;
        Exception? error = Record.Exception(run.Dialog.FileDialogShow);
        Assert.Null(error);
        Assert.Equal("bad\u0000.asg", run.Dialog.SaveFileNameEdit.Text);
        Assert.DoesNotContain(".oasg", run.Dialog.SaveFileNameEdit.Text, comparisonType: StringComparison.Ordinal);
        Assert.False(InputFault.StateUnknown);
        Assert.Equal(shown, run.Shown.Count);
    }

    [Fact]
    public void AnExternalStoredExitNameOpensTheSaveDialog()
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        SetCampaign(EngineFixture.Engine, campaign: null);
        string outside = Path.Combine(Path.GetDirectoryName(run.User)!, "outside");
        _ = Directory.CreateDirectory(outside);
        string fileName = Path.Combine(outside, "named.oasg");
        File.WriteAllText(fileName, contents: "outside");
        map.FileName = fileName;
        map.SetupPlayerControl(PlayMode.Simultaneous, connection: PlayerConnectionType.Local);
        SaveGameEventLog? save = null;
        map.ExecutingEventLog += (_, args) => save = args.Info.Log as SaveGameEventLog;
        MessageEventLog yes = new(null!, holder: map);
        _ = yes.Yes();

        map.PlayerControl.SaveGameOnExitCallback(yes);
        map.ExecuteNextEventLog();

        Assert.NotNull(save);
        Assert.Equal("named", save.DefaultName);
        Assert.Equal($"{EngineFixture.Engine.StartupDirectory}Save\\", save.Directory);
        Assert.Equal("outside", File.ReadAllText(fileName));
        Assert.DoesNotContain(run.Shown, text => text.Contains("Could not save", comparisonType: StringComparison.Ordinal));
    }

    [Fact]
    public void ADeletedExternalSaveOpensTheSaveDialog() => AssertDeletedExternalExitOpensTheSaveDialog(campaign: false);

    [Fact]
    public void ADeletedExternalCampaignOpensTheSaveDialogWithTheCampaignName() => AssertDeletedExternalExitOpensTheSaveDialog(campaign: true);

    private static void AssertDeletedExternalExitOpensTheSaveDialog(bool campaign)
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        SetCampaign(EngineFixture.Engine, campaign: campaign ? EngineFixture.Engine.Campaign : null);
        string outside = Path.Combine(Path.GetDirectoryName(run.User)!, "outside");
        _ = Directory.CreateDirectory(outside);
        string fileName = Path.Combine(outside, campaign ? "campaign.oacg" : "named.oasg");
        File.WriteAllText(fileName, contents: "outside");
        map.FileName = "world.oasg";
        if (campaign)
        {
            EngineFixture.Engine.Campaign!.FileName = fileName;
        }
        else
        {
            map.FileName = fileName;
        }
        map.SetupPlayerControl(PlayMode.Simultaneous, connection: PlayerConnectionType.Local);
        SaveGameEventLog? save = null;
        map.ExecutingEventLog += (_, args) => save = args.Info.Log as SaveGameEventLog;
        MessageEventLog yes = new(null!, holder: map);
        _ = yes.Yes();
        File.Delete(fileName);

        map.PlayerControl.SaveGameOnExitCallback(yes);
        map.ExecuteNextEventLog();

        Assert.NotNull(save);
        Assert.Equal(campaign ? "campaign" : "named", save.DefaultName);
        Assert.Equal($"{EngineFixture.Engine.StartupDirectory}Save\\", save.Directory);
        Assert.False(File.Exists(fileName));
        Assert.DoesNotContain(run.Shown, text => text.Contains("Could not save", comparisonType: StringComparison.Ordinal));
    }

    // A stored map or campaign name the host refuses stays unexpanded. The compare reads a
    // different file, so the load uses ExitGameMode.Load and goes on. There is no postmortem
    // and no fault mark. A NUL in the name is refused on every host.
    [Fact]
    public void ARefusedStoredLoadNameLoadsAsADifferentFile()
    {
        using IDisposable isolation = InputFault.IsolateForTests();
        RefusedLoadResult campaign = ProbeRefusedStoredLoad(campaign: true);
        RefusedLoadResult map = ProbeRefusedStoredLoad(campaign: false);
        Assert.True(
            campaign.Error is null && map.Error is null
                && campaign.Mode == ExitGameMode.Load && map.Mode == ExitGameMode.Load
                && campaign.Day == 4 && map.Day == 4
                && !campaign.Fault && !map.Fault
                && campaign.Postmortem == campaign.PostmortemAfter
                && map.Postmortem == map.PostmortemAfter,
            userMessage: $"campaign={campaign.Error} mode={campaign.Mode} day={campaign.Day} fault={campaign.Fault} postmortem={campaign.PostmortemAfter - campaign.Postmortem} map={map.Error} mode={map.Mode} day={map.Day} fault={map.Fault} postmortem={map.PostmortemAfter - map.Postmortem}");
    }

    [Fact]
    public void AFailedPbemExitSaveWarnsAndDoesNotExit()
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        SetCampaign(EngineFixture.Engine, campaign: null);
        map.ConnectionType = PlayerConnectionType.Email;
        map.SetupPlayerControl(PlayMode.Turn, connection: PlayerConnectionType.Email);
        _ = Assert.IsType<PbemPlayerControl>(map.PlayerControl);
        Player player = map.Players.GetPlayers(PlayerId.Independent);
        player.Status = PlayerStatus.Playing;
        player.PbemSettings.Status = PbemPlayerStatuses.Playing;
        map.FileName = "bad\u0000.asg";
        List<string> warnings = [];
        map.ShowingMessage += (_, args) => warnings.Add(args.Info.Text);
        Exception? error = Record.Exception(() => map.PlayerControl.ExitGame(ExitGameMode.Exit, done: null));
        Assert.Null(error);
        Assert.Contains("Could not save", warnings[^1], comparisonType: StringComparison.Ordinal);
        Assert.False(map.ExitPending);
    }

    [Fact]
    public void AFailedTokenSaveKeepsTheModifiedFlag()
    {
        using DialogRun run = new();
        LoadOwnScenario(run);
        StrategicMap map = EngineFixture.Engine.StrategicMap;
        SetCampaign(EngineFixture.Engine, campaign: null);
        map.SeatedPlayer = PlayerId.Independent;
        map.FileName = "ab:c";
        map.SetModified();
        TokenExecutor executor = new(null) { ExecuteCount = 1 };
        SaveGameTokenEvent token = new(null) { Holder = map, FileName = "ab:c" };
        _ = token.Execute(executor);
        Assert.True(map.Status.Contains(HexSpriteMapStatuses.Modified));
    }

    [Fact]
    public void AThrowingExitContinuationAfterASuccessfulSaveInvokesOnce()
    {
        using DialogRun run = new();
        LoadOwnScenario(run);
        StrategicMap map = EngineFixture.Engine.StrategicMap;
        SetCampaign(EngineFixture.Engine, campaign: null);
        map.FileName = "ok.asg";
        map.SetupPlayerControl(PlayMode.Simultaneous, connection: PlayerConnectionType.Local);
        map.SetModified();
        List<string> warnings = [];
        map.ShowingMessage += (_, args) => warnings.Add(args.Info.Text);
        int calls = 0;
        map.PlayerControl.ExitGame(ExitGameMode.Exit, (mode, exited) =>
        {
            calls++;
            throw new InvalidOperationException("continuation");
        });
        Assert.Equal(0, calls);
        MessageEventLog yes = new(null, holder: map);
        _ = yes.Yes();
        Exception? error = Record.Exception(() => map.PlayerControl.SaveGameOnExitCallback(yes));
        bool warned = warnings.Exists(text => text.Contains("Could not save", comparisonType: StringComparison.Ordinal));
        FieldInfo callbackField = typeof(PlayerControl).GetField("_exitCallback", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The exit callback is missing.");
        bool cleared = callbackField.GetValue(map.PlayerControl) is null;
        Assert.True(calls == 1 && !warned && cleared, userMessage: $"calls={calls} warned={warned} cleared={cleared} error={error}");
    }

    private static IEnumerable<string> RefusedSaveNames()
    {
        LayeredFileSystem files = (LayeredFileSystem)RtlHost.Files;
        char letter = files.VirtualDrive[0] == 'E' ? 'F' : 'E';
        yield return "ab:c";
        yield return $"{letter}:\\x.asg";
    }

    private static void SaveTypedName(DialogRun run, string name, bool saveEvent)
    {
        run.Dialog.Mode = 1;
        run.Dialog.LastFileName = "kept.asg";
        run.Dialog.Directory = "kept\\";
        run.Dialog.Window.Visible = true;
        run.Dialog.SaveFileNameEdit.Text = name;
        if (saveEvent)
        {
            FieldInfo field = typeof(FileDialogWindow).GetField("_saveEvent", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("The save event is missing.");
            field.SetValue(run.Dialog, value: new SaveGameEventLog(null!, holder: EngineFixture.Engine.StrategicMap!));
        }

        int shown = run.Shown.Count;
        Exception? error = Record.Exception(run.Dialog.OpenbutClick);
        Assert.Null(error);
        Assert.True(run.Shown.Count > shown);
        Assert.Contains("shown folder", run.Shown[^1], comparisonType: StringComparison.OrdinalIgnoreCase);
        Assert.Contains("letter or digit", run.Shown[^1], comparisonType: StringComparison.Ordinal);
        Assert.Equal("kept.asg", run.Dialog.LastFileName);
        Assert.Equal("kept\\", run.Dialog.Directory);
        Assert.True(run.Dialog.Window.Visible);
        Assert.Equal(name, run.Dialog.SaveFileNameEdit.Text);
        if (saveEvent)
        {
            FieldInfo field = typeof(FileDialogWindow).GetField("_saveEvent", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("The save event is missing.");
            SaveGameEventLog log = (SaveGameEventLog)field.GetValue(run.Dialog)!;
            Assert.Equal("", log.FileName);
        }
    }

    private static void OpenTypedName(DialogRun run, string name, string expected)
    {
        StrategicMap map = EngineFixture.Engine.StrategicMap!;
        WorldMapCampaign campaign = EngineFixture.Engine.Campaign!;
        run.Dialog.Mode = 0;
        run.Dialog.SaveFileNameEdit.Text = name;
        int shown = run.Shown.Count;
        run.Dialog.OpenbutClick();
        Assert.True(run.Shown.Count > shown);
        Assert.Contains(expected, run.Shown[^1], comparisonType: StringComparison.OrdinalIgnoreCase);
        Assert.Same(map, EngineFixture.Engine.HexSpriteMap);
        Assert.Same(map, EngineFixture.Engine.StrategicMap);
        Assert.Same(campaign, EngineFixture.Engine.Campaign);
    }

    [Fact]
    public void ARefusedCampaignOpenKeepsTheMapAndTheCampaign()
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        WorldMapCampaign campaign = EngineFixture.Engine.Campaign!;
        run.Write("bad.oacg", contents: "{ \"x\": 1 }\n");
        run.List("bad.oacg");
        run.Dialog.FileLBChange(run.Dialog.FileList);
        AssertInline(run, fileName: "bad.oacg", code: "E_FORMAT");

        int exitCount = 0;
        map.ExitingGame += (_, _) => exitCount++;
        int shownBefore = run.Shown.Count;
        run.Dialog.OpenbutClick();
        Assert.True(run.Shown.Count > shownBefore);
        AssertNames("bad.oacg", code: "E_FORMAT", text: run.Shown[^1]);
        Assert.False(map.ExitPending);
        Assert.Equal(0, exitCount);
        DriveExitFrame(run);
        Assert.Same(map, EngineFixture.Engine.HexSpriteMap);
        Assert.Same(map, EngineFixture.Engine.StrategicMap);
        Assert.Same(campaign, EngineFixture.Engine.Campaign);
    }

    [Fact]
    public void ANarrowCampaignTreeReadIsRecordedAndKeepsTheInstalledCampaign()
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        WorldMapCampaign campaign = EngineFixture.Engine.Campaign!;
        ImportResult imported = GameFiles.Import(File.ReadAllBytes(Path.Combine(InstalledSave.Root, "Scenario", "Campaign", "Keepers.CAM")),
            GameProfile.Campaign.Profile, kind: "campaign", fileName: "narrow.ocam");
        JsonObject document = imported.Document;
        document.Find("$kind")!.Value = new JsonString("campaign-save");
        string fullName = Path.Combine(run.User, "Save", "narrow.oacg");
        JsonObject transfer = new();
        _ = ((JsonObject)document["root"]!).Remove("TransferSettings");
        _ = ((JsonObject)document["root"]!).Add("TransferSettings", transfer);
        using HeroLibrary template = new(null) { Holder = EngineFixture.Engine };
        _ = new Hero(template) { Holder = EngineFixture.Engine };
        JsonObject library = DocumentBackend.Write(TreeWriter.Write(template, factory: new EnginePersistableFactory(EngineFixture.Engine)),
            classValue: FormatSchema.Current.Get("HeroLibrary"), schema: FormatSchema.Current, engine: "game");
        JsonObject hero = (JsonObject)((JsonArray)library["Heroes"]!).Items[0];
        _ = transfer.Remove("Heroes");
        _ = transfer.Add("Heroes", new JsonArray().Add(hero));
        if (hero.Find("Player") is { } player)
        {
            player.Value = new JsonInteger(300);
        }
        else
        {
            _ = hero.Add("Player", new JsonInteger(300));
        }
        run.WriteJson("narrow.oacg", document);

        List<FileLogRecord> records = [];
        Action<FileLogRecord>? previousLog = FileBoundary.Log;
        try
        {
            FileBoundary.Log = records.Add;
            run.List("narrow.oacg");
            run.Dialog.FileLBChange(run.Dialog.FileList);
            int shownBefore = run.Shown.Count;
            Exception? error = Record.Exception(run.Dialog.OpenbutClick);
            Assert.Null(error);
            Assert.True(run.Shown.Count > shownBefore);
            Assert.Contains("narrow.oacg", run.Shown[^1], comparisonType: StringComparison.Ordinal);
            Assert.Contains("Player", run.Shown[^1], comparisonType: StringComparison.Ordinal);
            Assert.Contains("300", run.Shown[^1], comparisonType: StringComparison.Ordinal);
            Assert.Contains(records, record => record.Report.Error?.Path?.Contains("Player", comparisonType: StringComparison.Ordinal) == true && record.Report.Error.Value == "300");
            Assert.Same(map, EngineFixture.Engine.HexSpriteMap);
            Assert.Same(map, EngineFixture.Engine.StrategicMap);
            Assert.Same(campaign, EngineFixture.Engine.Campaign);
        }
        finally
        {
            FileBoundary.Log = previousLog;
        }
    }

    [Fact]
    public void AFutureMemberIsRefusedInlineAndOnOpen()
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        WorldMapCampaign campaign = EngineFixture.Engine.Campaign!;
        run.WriteJson("future.oasg", document: FutureDocument());
        run.List("future.oasg");
        int shownBefore = run.Shown.Count;
        run.Dialog.FileLBChange(run.Dialog.FileList);
        Assert.Equal(shownBefore, run.Shown.Count);
        AssertInline(run, fileName: "future.oasg", code: "E_UNKNOWN_MEMBER");
        Assert.Contains("FutureMember", Inline(run), comparisonType: StringComparison.Ordinal);

        int exitCount = 0;
        map.ExitingGame += (_, _) => exitCount++;
        run.Dialog.OpenbutClick();
        Assert.True(run.Shown.Count > shownBefore);
        AssertNames("future.oasg", code: "E_UNKNOWN_MEMBER", text: run.Shown[^1]);
        Assert.Contains("FutureMember", run.Shown[^1], comparisonType: StringComparison.Ordinal);
        Assert.False(map.ExitPending);
        Assert.Equal(0, exitCount);
        DriveExitFrame(run);
        Assert.Same(map, EngineFixture.Engine.HexSpriteMap);
        Assert.Same(campaign, EngineFixture.Engine.Campaign);
    }

    [Fact]
    public void ANestedDroppedChildShowsOnSelectionAndOnOpen()
    {
        using DialogRun run = new();
        MessageDialog messages = run.InstallMessageDialog();
        run.WriteJson("drop.oasg", document: DroppedMapDocument());
        run.List("drop.oasg");
        run.Dialog.FileLBChange(run.Dialog.FileList);
        Assert.False(run.Dialog.SavedPlayersLabel.Visible);
        string inline = Inline(run);
        Assert.Contains("Dungeon", inline, comparisonType: StringComparison.Ordinal);
        Assert.Equal(1, CountOf("Dungeon", text: inline));

        run.PrepareLoadSurface();
        run.Dialog.SaveFileNameEdit.Text = "drop.oasg";
        run.Dialog.FileNameEdit.Text = "drop.oasg";
        int shownBefore = run.Shown.Count;
        Exception? error = Record.Exception(run.Dialog.OpenbutClick);
        Assert.Equal(shownBefore, run.Shown.Count);
        Assert.Contains("Dungeon", messages.MessageMemo.Items.Text, comparisonType: StringComparison.Ordinal);
        if (error is not null)
        {
            Assert.Contains("StartGame", error.ToString(), comparisonType: StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ABadExistingMapInMode2IsReportedBeforeTheDialogHides()
    {
        using DialogRun run = new();
        run.InstallScenarioPick();
        run.Write("bad.asg", contents: "{ \"x\": 1 }\n");
        run.List("bad.asg");
        run.Dialog.Mode = 2;
        run.Dialog.FileNameEdit.Text = "bad.asg";
        bool visibleAtMessage = false;
        run.ReplaceMessages(text => visibleAtMessage = run.Dialog.Window.Visible);
        int shownBefore = run.Shown.Count;
        run.Dialog.OpenbutClick();
        Assert.True(run.Shown.Count > shownBefore);
        Assert.True(visibleAtMessage);
        Assert.False(run.Dialog.Window.Visible);
        AssertNames("bad.asg", code: "E_", text: run.Shown[^1]);
    }

    [Fact]
    public void APendingMapThatVanishesIsReported()
    {
        using DialogRun run = new();
        MultiWindow multi = run.InstallPendingHost();
        int shownBefore = run.Shown.Count;
        Exception? error = Record.Exception(multi.SingleBtnClick);
        Assert.True(run.Shown.Count > shownBefore);
        Assert.Contains("E_", run.Shown[^1], comparisonType: StringComparison.Ordinal);
        Assert.Contains("missing.hsm", run.Shown[^1], comparisonType: StringComparison.OrdinalIgnoreCase);
        if (error is not null)
        {
            Assert.DoesNotContain("PickMap", error.ToString(), comparisonType: StringComparison.Ordinal);
        }
    }

    [Fact]
    public void PresentFileErrorFillsTheMessageMemo()
    {
        using DialogRun run = new();
        MessageDialog messages = run.InstallMessageDialog();
        StrategicMap map = run.InstallGame();
        run.Write("memo.asg", contents: "{ \"x\": 1 }\n");
        run.List("memo.asg");
        run.Dialog.SaveFileNameEdit.Text = "memo.asg";
        run.Dialog.FileNameEdit.Text = "memo.asg";
        run.Dialog.OpenbutClick();
        Assert.Empty(run.Shown);
        Assert.Contains("memo.asg", messages.MessageMemo.Items.Text, comparisonType: StringComparison.OrdinalIgnoreCase);
        Assert.Contains("E_FORMAT", messages.MessageMemo.Items.Text, comparisonType: StringComparison.Ordinal);
        Assert.True(messages.Window.Visible);
        Assert.Same(map, EngineFixture.Engine.HexSpriteMap);
        Assert.False(map.ExitPending);
    }

    [Fact]
    public void AGoodPreviewWhoseLoadThenFailsReportsAndKeepsTheGame()
    {
        using DialogRun run = new();
        StrategicMap prior = run.InstallGame();
        WorldMapCampaign? campaign = EngineFixture.Engine.Campaign;
        Assert.NotNull(campaign);
        run.PrepareLoadSurface();
        run.Ui.MapWindow.MainWindow.Visible = true;
        run.WriteDocument("good.oasg");
        run.List("good.oasg");
        run.Dialog.SaveFileNameEdit.Text = "good.oasg";
        run.Dialog.FileNameEdit.Text = "good.oasg";
        // The preview, the stamp and the match each open the file. The install's read is the one that fails.
        RtlHost.Files = new SecondOpenFails(RtlHost.Files, name: "good.oasg", failAfter: 3);
        int shownBefore = run.Shown.Count;
        run.Dialog.OpenbutClick();
        Assert.True(run.Shown.Count > shownBefore);
        AssertNames("good.oasg", code: "E_OUTPUT", text: run.Shown[^1]);
        Assert.Contains("cannot be read", run.Shown[^1], comparisonType: StringComparison.OrdinalIgnoreCase);
        Assert.Same(prior, EngineFixture.Engine.StrategicMap);
        Assert.Same(prior, EngineFixture.Engine.HexSpriteMap);
        Assert.Same(campaign, EngineFixture.Engine.Campaign);
        Assert.True(run.Ui.MapWindow.MainWindow.Visible);
    }

    [Fact]
    public void ASecondReadThatFailsAtActivationShowsTheErrorAndKeepsTheGame()
    {
        using DialogRun run = new();
        StrategicMap prior = run.InstallGame();
        WorldMapCampaign? campaign = EngineFixture.Engine.Campaign;
        Assert.NotNull(campaign);
        run.PrepareLoadSurface();
        run.Ui.MapWindow.MainWindow.Visible = true;
        run.WriteDocument("good.oasg");
        run.List("good.oasg");
        run.Dialog.SaveFileNameEdit.Text = "good.oasg";
        run.Dialog.FileNameEdit.Text = "good.oasg";
        int startedCount = 0;
        void OnLoaded(object? sender, GameMapEventArgs args)
        {
            _ = sender;
            _ = args;
            startedCount++;
        }

        EngineFixture.Engine.HexSpriteMapLoaded += OnLoaded;
        EngineFixture.Engine.FailMapActivation = _ => throw new IOException("missing image library");
        try
        {
            int shownBefore = run.Shown.Count;
            run.Dialog.OpenbutClick();
            Assert.True(run.Shown.Count > shownBefore);
            Assert.Contains("good.oasg", run.Shown[^1], comparisonType: StringComparison.OrdinalIgnoreCase);
            Assert.Contains("missing image library", run.Shown[^1], comparisonType: StringComparison.Ordinal);
            Assert.Same(prior, EngineFixture.Engine.StrategicMap);
            Assert.Same(prior, EngineFixture.Engine.HexSpriteMap);
            Assert.Same(prior, StrategicMap.Current);
            Assert.Same(campaign, EngineFixture.Engine.Campaign);
            Assert.True(run.Ui.MapWindow.MainWindow.Visible);
            Assert.Equal(0, startedCount);
        }
        finally
        {
            EngineFixture.Engine.HexSpriteMapLoaded -= OnLoaded;
            EngineFixture.Engine.FailMapActivation = null;
        }
    }

    [Fact]
    public void ADetachedReadFailureKeepsTheParkedCombatMap()
    {
        GameEngine engine = EngineFixture.Engine;
        GameMap? previousHex = engine.HexSpriteMap;
        StrategicMap? previousStrategic = engine.StrategicMap;
        StrategicMap? previousCurrent = StrategicMap.Current;
        CombatMap? previousCombat = engine.CombatMap;
        CombatMap parked = new(owner: null, holder: engine);
        engine.SetHexSpriteMapWithoutCurrentMap(parked);
        engine.FailMapActivation = _ => throw new IOException("missing image library");
        try
        {
            byte[] bytes = GameFiles.Write(SaveDocument());
            using MemoryStream stream = new(bytes);
            List<DroppedObject> dropped = [];
            GameMap? read = engine.ReadDetachedMap(stream, dropped: dropped, fileName: "parked.oasg");
            Assert.Null(read);
            Assert.Same(parked, engine.HexSpriteMap);
            Assert.Null(engine.StrategicMap);
            Assert.Null(StrategicMap.Current);
            _ = parked.Status;
        }
        finally
        {
            engine.FailMapActivation = null;
            engine.SetHexSpriteMapWithoutCurrentMap(previousHex);
            EngineFixture.SetMap(previousStrategic);
            StrategicMap.Current = previousCurrent;
            if (!ReferenceEquals(parked, previousCombat))
            {
                parked.Dispose();
            }

            EngineFixture.SetCombatMap(previousCombat);
        }
    }

    // Draws a refused save and a refused campaign at the game resolution, in the stat strip.
    [InstalledFact("Int/Fonts/Age10.ILB")]
    public void ARefusedSelectionDrawsTheInlineError()
    {
        string fontFile = Path.Combine(InstalledGamePaths.Fonts, "Age10.ILB");
        string previousBase = ImageLibraries.BaseImageLibraryPath;
        (LookupBlendTableCollection100 Alpha, LookupBlendTableCollection100 Intensity, LookupBlendTableCollection100 Brighten, LookupBlendTableCollection100 Shadow, LookupBlendTableCollection100 Linear) previousTables =
            (GraphicsState.AlphaBlendTable, GraphicsState.IntensityBlendTable, GraphicsState.BrightenBlendTable, GraphicsState.ShadowBlendTable, GraphicsState.LinearAlphaBlendTable);
        ImageLibraryFont font = new(null!);
        try
        {
            (GraphicsState.AlphaBlendTable, GraphicsState.IntensityBlendTable, GraphicsState.BrightenBlendTable, GraphicsState.ShadowBlendTable, GraphicsState.LinearAlphaBlendTable) =
                (new(), new(), new(), new(), new());
            GraphicsState.InitializeBlendTables(5, count: 31);
            ImageLibraries.BaseImageLibraryPath = InstalledGamePaths.Root + Path.DirectorySeparatorChar;
            using IDisposable imageClasses = ImageClassListRestore.Replace([]);
            ImageLibraries.RegisterLibraryImageClasses([
                LibraryImageClass.Of<Picture08>(), LibraryImageClass.Of<RleSprite08>(),
                LibraryImageClass.Of<Picture16>(), LibraryImageClass.Of<TransparentPicture16>(),
                LibraryImageClass.Of<RleSprite16>(), LibraryImageClass.Of<TransparentRleSprite16>(),
                LibraryImageClass.Of<Shadow>(), LibraryImageClass.Of<ImageNode>(), LibraryImageClass.Of<Sprite16>()]);
            // The engine fixture rejects a path outside its temporary root. The installed font is
            // read through the physical files, then the fixture host goes back.
            IFileSystem hostFiles = RtlHost.Files;
            RtlHost.Files = new PhysicalFileSystem();
            try
            {
                font.LoadFromFile(fontFile);
            }
            finally
            {
                RtlHost.Files = hostFiles;
            }

            using DialogRun run = new();
            Panel saveStrip = new(run.Owner) { WinWidth = 310, WinHeight = 60 };
            Label[] saveLabels =
            [
                run.Dialog.SavedPlayersLabel, run.Dialog.SavedSizeLabel, run.Dialog.SavedTownsLabel, run.Dialog.SavedTurnsLabel,
            ];
            for (int i = 0; i < saveLabels.Length; i++)
            {
                Panel cell = new(run.Owner) { WinWidth = 77, WinHeight = 39, WinTop = 20, Window = saveStrip };
                saveLabels[i].Window = cell;
                saveLabels[i].Font = font;
            }

            run.Dialog.SaveFileNameEdit.Window = saveStrip;
            run.Dialog.SaveFileNameEdit.WinHeight = 14;
            run.Write("bad.asg", contents: "{ \"x\": 1 }\n");
            run.List("bad.asg");
            run.Dialog.FileLBChange(run.Dialog.FileList);
            AssertReadableRows(font, rows: run.Dialog.InlineRows(scenario: false), fileName: "bad.asg");
            WriteInlineFrame(font, rows: run.Dialog.InlineRows(scenario: false), fileName: "inline-error-save.png", top: 294 + 14);

            Panel scenarioStrip = new(run.Owner) { WinWidth = 310, WinHeight = 60 };
            Label[] scenarioLabels =
            [
                run.Dialog.ScenarioPlayersLabel, run.Dialog.ScenarioSizeLabel, run.Dialog.ScenarioTownsLabel,
            ];
            for (int i = 0; i < scenarioLabels.Length; i++)
            {
                Panel cell = new(run.Owner) { WinWidth = 105, WinHeight = 39, WinTop = 20, Window = scenarioStrip };
                scenarioLabels[i].Window = cell;
                scenarioLabels[i].Font = font;
            }

            run.Dialog.FileNameEdit.Window = scenarioStrip;
            run.Dialog.FileNameEdit.WinHeight = 14;
            run.Write("bad.oacg", contents: "{ \"x\": 1 }\n");
            run.List("bad.oacg");
            run.Dialog.Mode = 2;
            run.Dialog.FileLBChange(run.Dialog.FileList);
            AssertReadableRows(font, rows: run.Dialog.InlineRows(scenario: true), fileName: "bad.oacg");
            WriteInlineFrame(font, rows: run.Dialog.InlineRows(scenario: true), fileName: "inline-error-new.png", top: 294 + 14);
            MethodInfo wrap = typeof(FileDialogWindow).GetMethod("WrapInline", bindingAttr: BindingFlags.NonPublic | BindingFlags.Static)
                ?? throw new InvalidOperationException("WrapInline is missing.");
            string longName = new string('p', count: 120) + ".oasg";
            string longCode = "E_FORMAT root.children.item " + new string('N', count: 80);
            string[] longRows = Assert.IsType<string[]>(wrap.Invoke(obj: null, parameters: [longName, longCode, "The open did not read the file.", font, 306, 60]));
            AssertReadableRows(font, rows: longRows, fileName: "pppppppp");
            Assert.Contains("...", longRows[0], comparisonType: StringComparison.Ordinal);
        }
        finally
        {
            RestoreSteps.Run(
                static _ => { },
                ("font", font.Dispose),
                ("image path", () => ImageLibraries.BaseImageLibraryPath = previousBase),
                ("blend tables", () => BlendTableRestore.Restore(previousTables)));
        }
    }

    private static void AssertReadableRows(ImageLibraryFont font, string[] rows, string fileName)
    {
        Assert.NotEmpty(rows);
        Assert.Contains(fileName, rows[0], comparisonType: StringComparison.OrdinalIgnoreCase);
        Assert.Contains("E_", string.Join(separator: " ", values: rows), comparisonType: StringComparison.Ordinal);
        for (int i = 0; i < rows.Length; i++)
        {
            int drawn = font.GetTextWidth(rows[i]);
            Assert.True(drawn <= 306, userMessage: $"'{rows[i]}' is {drawn} wide in a strip of 306");
            Assert.DoesNotContain("\n", rows[i], comparisonType: StringComparison.Ordinal);
            if (i < rows.Length - 1 && i != 0 && rows[i].Contains(' ', comparisonType: StringComparison.Ordinal))
            {
                Assert.DoesNotContain("...", rows[i], comparisonType: StringComparison.Ordinal);
            }
        }
    }

    private static void AssertNames(string fileName, string code, string text)
    {
        Assert.Contains(fileName, text, comparisonType: StringComparison.OrdinalIgnoreCase);
        Assert.Contains(code, text, comparisonType: StringComparison.Ordinal);
    }

    private static void AssertInline(DialogRun run, string fileName, string code)
    {
        bool scenario = run.Dialog.Mode == 2;
        string[] rows = run.Dialog.InlineRows(scenario);
        string text = run.Dialog.InlineText(scenario);
        Assert.NotEmpty(rows);
        Assert.Contains(fileName, rows[0], comparisonType: StringComparison.OrdinalIgnoreCase);
        Assert.Contains(code, text, comparisonType: StringComparison.Ordinal);
        Assert.DoesNotContain("\n", text, comparisonType: StringComparison.Ordinal);
        Assert.DoesNotContain(code, rows[0], comparisonType: StringComparison.Ordinal);
        Assert.False(scenario ? run.Dialog.ScenarioPlayersLabel.Visible : run.Dialog.SavedPlayersLabel.Visible);
    }

    private static string Inline(DialogRun run) => run.Dialog.InlineText(scenario: run.Dialog.Mode == 2);

    [Fact]
    public void ANullRetrieveThroughLoadCampaignKeepsTheInstalledCampaign()
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        WorldMapCampaign campaign = EngineFixture.Engine.Campaign!;
        SaveCampaignWithoutTheLiveMap(run, name: @"Save\kept.oacg");
        EngineClass campaignClass = EngineClass.Of<WorldMapCampaign>();
        EngineFixture.Engine.UnregisterEngineClasses([campaignClass]);
        try
        {
            EngineFixture.Engine.LoadCampaign(@"Save\kept.oacg");
            Assert.Same(campaign, EngineFixture.Engine.Campaign);
            Assert.Same(map, EngineFixture.Engine.HexSpriteMap);
            string text = FileBoundary.LastFailure?.ToString() ?? "";
            Assert.Contains("Unregistered", text, comparisonType: StringComparison.Ordinal);
            Assert.DoesNotContain("was not read", text, comparisonType: StringComparison.Ordinal);
            Assert.Equal(1, CountOf("Unregistered", text: text));
        }
        finally
        {
            EngineFixture.Engine.RegisterEngineClasses([campaignClass]);
        }
    }

    [Fact]
    public void AFailingCampaignThroughLoadWorldCampaignKeepsTheInstalledCampaign()
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        WorldMapCampaign campaign = EngineFixture.Engine.Campaign!;
        string saveDirectory = RtlHost.Files.CurrentDirectory;
        string rootDirectory = Path.GetDirectoryName(saveDirectory.TrimEnd('\\')) ?? saveDirectory;
        if (!rootDirectory.EndsWith('\\'))
        {
            rootDirectory += "\\";
        }

        string previousStartup = EngineFixture.Engine.StartupDirectory;
        EngineClass campaignClass = EngineClass.Of<WorldMapCampaign>();
        try
        {
            EngineFixture.Engine.StartupDirectory = rootDirectory;
            Assert.True(RtlHost.Files.SetCurrentDirectory(rootDirectory));
            Assert.True(RtlHost.Files.CreateDirectory(@"Scenario\Campaign"));
            SaveCampaignWithoutTheLiveMap(run, name: @"Scenario\Campaign\fold.ocam");
            Assert.True(RtlHost.Files.FileExists(@"Scenario\Campaign\fold.ocam"));
            Assert.True(RtlHost.Files.SetCurrentDirectory(saveDirectory));
            WorldMap world = run.Ui.Add(new WorldMap(run.Ui));
            _ = run.InstallMessageDialog();
            EngineFixture.Engine.UnregisterEngineClasses([campaignClass]);
            MethodInfo load = typeof(FactionSelectionWindow).GetMethod("LoadWorldCampaign", bindingAttr: BindingFlags.NonPublic | BindingFlags.Static)
                ?? throw new InvalidOperationException("LoadWorldCampaign is missing.");
            _ = load.Invoke(obj: null, parameters: [world, "fold.cam"]);
            Assert.Same(campaign, EngineFixture.Engine.Campaign);
            Assert.Same(map, EngineFixture.Engine.HexSpriteMap);
            string text = FileBoundary.LastFailure?.ToString() ?? "";
            Assert.Contains("Unregistered", text, comparisonType: StringComparison.Ordinal);
            Assert.Equal(1, CountOf("Unregistered", text: text));
        }
        finally
        {
            EngineFixture.Engine.StartupDirectory = previousStartup;
            EngineFixture.Engine.RegisterEngineClasses([campaignClass]);
        }
    }

    [Fact]
    public void ANullCampaignRootShowsTheDroppedEntryOnce()
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        WorldMapCampaign campaign = EngineFixture.Engine.Campaign!;
        SaveCampaignWithoutTheLiveMap(run, name: "nullroot.oacg");
        run.List("nullroot.oacg");
        run.Dialog.FileLBChange(run.Dialog.FileList);
        EngineClass campaignClass = EngineClass.Of<WorldMapCampaign>();
        EngineFixture.Engine.UnregisterEngineClasses([campaignClass]);
        try
        {
            int shownBefore = run.Shown.Count;
            run.Dialog.OpenbutClick();
            Assert.True(run.Shown.Count > shownBefore);
            string joined = string.Join(separator: "\n", values: run.Shown);
            Assert.Equal(1, CountOf("Unregistered", text: joined));
            Assert.DoesNotContain("was not read", joined, comparisonType: StringComparison.Ordinal);
            Assert.Same(campaign, EngineFixture.Engine.Campaign);
            Assert.Same(map, EngineFixture.Engine.HexSpriteMap);
            Assert.False(map.ExitPending);
            FileDialogWindow.OpenSelectedGame(run.Dialog);
            Assert.Same(campaign, EngineFixture.Engine.Campaign);
            Assert.Same(map, EngineFixture.Engine.HexSpriteMap);
            Assert.False(map.ExitPending);
        }
        finally
        {
            EngineFixture.Engine.RegisterEngineClasses([campaignClass]);
        }
    }

    [Fact]
    public void AFileChangedAfterTheClickRefusesAndKeepsTheGame()
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        WorldMapCampaign campaign = EngineFixture.Engine.Campaign!;
        HoldExit(map);
        run.PrepareLoadSurface();
        run.WriteDocument("good.oasg");
        run.List("good.oasg");
        run.Dialog.FileLBChange(run.Dialog.FileList);
        int shownBefore = run.Shown.Count;
        run.Dialog.OpenbutClick();
        Assert.Equal(shownBefore, run.Shown.Count);
        Assert.Contains("good.oasg", run.Dialog.LastFileName, comparisonType: StringComparison.OrdinalIgnoreCase);
        Assert.Same(map, EngineFixture.Engine.HexSpriteMap);
        Assert.False(map.ExitPending);
        File.WriteAllText(Path.Combine(run.User, "Save", "good.oasg"), contents: "{ \"x\": 1 }\n");
        _ = Record.Exception(() => FileDialogWindow.OpenSelectedGame(run.Dialog));
        Assert.Same(map, EngineFixture.Engine.HexSpriteMap);
        Assert.Same(map, EngineFixture.Engine.StrategicMap);
        Assert.Same(campaign, EngineFixture.Engine.Campaign);
        Assert.False(map.ExitPending);
    }

    [Fact]
    public void ARefusedOpenWithACombatMapKeepsTheGame()
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        WorldMapCampaign campaign = EngineFixture.Engine.Campaign!;
        map.CombatMap = new CombatMap(owner: map);
        run.Write("bad.asg", contents: "{ \"x\": 1 }\n");
        run.List("bad.asg");
        run.Dialog.OpenbutClick();
        FileDialogWindow.OpenSelectedGame(run.Dialog);
        Assert.Same(map, EngineFixture.Engine.HexSpriteMap);
        Assert.Same(map, EngineFixture.Engine.StrategicMap);
        Assert.Same(campaign, EngineFixture.Engine.Campaign);
        Assert.NotNull(map.CombatMap);
        Assert.False(map.ExitPending);
    }

    [Fact]
    public void APreviewFailureHidesTheStatCells()
    {
        using DialogRun run = new();
        run.Write("bad.asg", contents: "{ \"x\": 1 }\n");
        run.List("bad.asg");
        run.Dialog.FileLBChange(run.Dialog.FileList);
        Assert.False(run.Dialog.SavedPlayersLabel.Visible);
        Assert.False(run.Dialog.SavedSizeLabel.Visible);
        Assert.False(run.Dialog.SavedTownsLabel.Visible);
        Assert.False(run.Dialog.SavedTurnsLabel.Visible);

        run.Write("bad.oacg", contents: "{ \"x\": 1 }\n");
        run.List("bad.oacg");
        run.Dialog.Mode = 2;
        run.Dialog.FileLBChange(run.Dialog.FileList);
        Assert.False(run.Dialog.ScenarioPlayersLabel.Visible);
        Assert.False(run.Dialog.ScenarioSizeLabel.Visible);
        Assert.False(run.Dialog.ScenarioTownsLabel.Visible);
    }

    [Fact]
    public void ATruePickWithADroppedChildShowsANotice()
    {
        using DialogRun run = new();
        MultiWindow multi = run.InstallPendingHost();
        run.WriteJson("drop.oasg", document: DroppedMapDocument());
        string previousStartup = EngineFixture.Engine.StartupDirectory;
        string previousSetFileName = EngineFixture.Engine.HssFileName;
        MethodInfo setName = typeof(GameEngine).GetProperty(nameof(GameEngine.HssFileName))?.GetSetMethod(nonPublic: true)
            ?? throw new InvalidOperationException("HssFileName has no setter.");
        try
        {
            previousStartup = PointStartupAtTheSaveParent();
            // The pick joins the startup directory to the map's empty set name and expands that path
            // before the compare. The engine holds the expanded path, so the pick does not open a set.
            string heldSetFileName = DelphiPaths.ExpandFileName(EngineFixture.Engine.StartupDirectory).Replace('/', '\\');
            _ = setName.Invoke(obj: EngineFixture.Engine, parameters: [heldSetFileName]);
            FieldInfo field = typeof(MultiWindow).GetField("_pendingMap", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("The pending map field is missing.");
            field.SetValue(obj: multi, value: @"Save\drop.oasg");
            int shownBefore = run.Shown.Count;
            _ = Record.Exception(multi.SingleBtnClick);
            Assert.True(run.Shown.Count > shownBefore);
            Assert.Contains("could not be read", run.Shown[^1], comparisonType: StringComparison.Ordinal);
            Assert.Contains("Dungeon", run.Shown[^1], comparisonType: StringComparison.Ordinal);
            Assert.Equal(1, CountOf("Dungeon", text: run.Shown[^1]));
        }
        finally
        {
            _ = setName.Invoke(obj: EngineFixture.Engine, parameters: [previousSetFileName]);
            EngineFixture.Engine.StartupDirectory = previousStartup;
        }
    }

    [Fact]
    public void ARejectedPartialPreviewRecordsTheDropAsANotice()
    {
        using DialogRun run = new();
        run.InstallScenarioPick();
        run.WriteJson("drop.oasg", document: DroppedMapDocument());
        string previousStartup = EngineFixture.Engine.StartupDirectory;
        try
        {
            previousStartup = PointStartupAtTheSaveParent();
            SetupControl control = run.Ui.SetupEvents.SetupControl;
            control.Settings.HostRemoteId = 4;
            Assert.False(control.GetHost());
            FileLogRecord? previousFailure = FileBoundary.LastFailure;
            bool picked = control.PickMap(@"Save\drop.oasg");
            Assert.False(picked);
            Assert.False(ReferenceEquals(previousFailure, objB: FileBoundary.LastFailure));
            Assert.Equal("continued", FileBoundary.LastFailure!.Report.Validation);
            run.Dialog.PresentIfNewFailure(@"Save\drop.oasg", previousFailure: previousFailure!, picked: picked);
            Assert.Contains("could not be read", run.Shown[^1], comparisonType: StringComparison.Ordinal);
            Assert.Contains("Dungeon", run.Shown[^1], comparisonType: StringComparison.Ordinal);
            Assert.DoesNotContain("did not read the file", run.Shown[^1], comparisonType: StringComparison.Ordinal);
        }
        finally
        {
            EngineFixture.Engine.StartupDirectory = previousStartup;
        }
    }

    [Fact]
    public void ANullPreviewWithADropBeforeItsThrowShowsTheRefusal()
    {
        using DialogRun run = new();
        run.InstallScenarioPick();
        run.WriteJson("drop.oasg", document: DroppedMapDocument());
        string previousStartup = EngineFixture.Engine.StartupDirectory;
        try
        {
            previousStartup = PointStartupAtTheSaveParent();
            EngineFixture.Engine.FailPreviewRead = _ => throw new IOException("preview stopped");
            SetupControl control = run.Ui.SetupEvents.SetupControl;
            FileLogRecord? previousFailure = FileBoundary.LastFailure;
            bool picked = control.PickMap(@"Save\drop.oasg");
            Assert.False(picked);
            Assert.NotEqual("continued", FileBoundary.LastFailure!.Report.Validation);
            Assert.Contains("preview stopped", FileBoundary.LastFailure.ToString(), comparisonType: StringComparison.Ordinal);
            int shownBefore = run.Shown.Count;
            run.Dialog.PresentIfNewFailure(@"Save\drop.oasg", previousFailure: previousFailure!, picked: picked);
            Assert.True(run.Shown.Count > shownBefore);
            Assert.Contains("preview stopped", run.Shown[^1], comparisonType: StringComparison.Ordinal);
            Assert.DoesNotContain("could not be read", run.Shown[^1], comparisonType: StringComparison.Ordinal);
        }
        finally
        {
            EngineFixture.Engine.FailPreviewRead = null;
            EngineFixture.Engine.StartupDirectory = previousStartup;
        }
    }

    [Fact]
    public void ATruePickWhoseCrcPrepareRefusesShowsNoRefusal()
    {
        using DialogRun run = new();
        run.InstallScenarioPick();
        run.WriteDocument("crc.oasg");
        string previousStartup = EngineFixture.Engine.StartupDirectory;
        string previousSetFileName = EngineFixture.Engine.HssFileName;
        MethodInfo setName = typeof(GameEngine).GetProperty(nameof(GameEngine.HssFileName))?.GetSetMethod(nonPublic: true)
            ?? throw new InvalidOperationException("HssFileName has no setter.");
        IFileSystem previousFiles = RtlHost.Files;
        try
        {
            previousStartup = PointStartupAtTheSaveParent();
            // Same expanded empty set name as the dropped-child pick, so this pick does not open a set.
            string heldSetFileName = DelphiPaths.ExpandFileName(EngineFixture.Engine.StartupDirectory).Replace('/', '\\');
            _ = setName.Invoke(obj: EngineFixture.Engine, parameters: [heldSetFileName]);
            RtlHost.Files = new SecondOpenFails(previousFiles, name: "crc.oasg", failAfter: 1);
            SetupControl control = run.Ui.SetupEvents.SetupControl;
            Assert.True(control.GetHost());
            FileLogRecord? previousFailure = FileBoundary.LastFailure;
            int shownBefore = run.Shown.Count;
            bool picked = false;
            try
            {
                picked = control.PickMap(@"Save\crc.oasg");
            }
            finally
            {
                run.Dialog.PresentIfNewFailure(@"Save\crc.oasg", previousFailure: previousFailure!, picked: picked);
            }

            Assert.True(picked);
            Assert.Equal(0, control.Settings.MapCrc);
            Assert.Equal(shownBefore, run.Shown.Count);
        }
        finally
        {
            RtlHost.Files = previousFiles;
            _ = setName.Invoke(obj: EngineFixture.Engine, parameters: [previousSetFileName]);
            EngineFixture.Engine.StartupDirectory = previousStartup;
        }
    }

    [Fact]
    public void APendingMapClickFromTheHostAndFromPbemReportsTheFile()
    {
        using DialogRun run = new();
        MultiWindow host = run.InstallPendingHost();
        SetMember(host, nameof(MultiWindow.TcpNameEdit), new Edit(run.Owner));
        SetMember(host, nameof(MultiWindow.IPAddressEdit), new Edit(run.Owner));
        SetupEvents events = run.Ui.SetupEvents;
        events.DirectPlay = new SessionPlay();
        int shownBefore = run.Shown.Count;
        _ = Record.Exception(host.HostClick);
        Assert.True(run.Shown.Count > shownBefore);
        Assert.Contains("missing.hsm", run.Shown[^1], comparisonType: StringComparison.OrdinalIgnoreCase);

        MultiWindow pbem = run.InstallPendingHost();
        // The fixture settings store records a write and returns nothing on a read.
        ISettingsStore? previousStore = RtlHost.Settings;
        GameSettings previousRegistry = EngineFixture.Engine.Registry;
        string settingsDirectory = Path.Combine(run.User, "email-settings");
        _ = Directory.CreateDirectory(settingsDirectory);
        RtlHost.Settings = new JsonSettingsStore(settingsDirectory);
        EngineFixture.Engine.Registry = new GameSettings();
        try
        {
            EngineFixture.Engine.Registry.SetLocalEmailAddress("ada@example.test");
            Assert.Contains("ada@example.test", EngineFixture.Engine.Registry.GetLocalEmailAddress(), comparisonType: StringComparison.Ordinal);
            int shownPbem = run.Shown.Count;
            Exception? pbemError = Record.Exception(pbem.NewPBEMGameBtnClick);
            Assert.True(run.Shown.Count > shownPbem);
            Assert.Contains("missing.hsm", run.Shown[^1], comparisonType: StringComparison.OrdinalIgnoreCase);
            _ = pbemError;
        }
        finally
        {
            EngineFixture.Engine.Registry = previousRegistry;
            RtlHost.Settings = previousStore;
        }
    }

    [Fact]
    public void AGoodStartedCampaignInstallsItsMapAndCampaign()
    {
        using DialogRun run = new();
        _ = run.InstallGame();
        run.PrepareLoadSurface();
        run.WriteDocument("good.oasg");
        run.List("good.oasg");
        run.Dialog.SaveFileNameEdit.Text = "good.oasg";
        run.Dialog.FileNameEdit.Text = "good.oasg";
        run.Dialog.OpenbutClick();
        Assert.NotNull(EngineFixture.Engine.StrategicMap);
        EngineFixture.Engine.NewCampaign(WorldMapCampaign.ClassId);
        WorldMapCampaign priorCampaign = EngineFixture.Engine.Campaign!;
        StrategicMap priorMap = EngineFixture.Engine.StrategicMap!;
        priorCampaign.ScenarioStarted = true;
        EngineFixture.Engine.SaveCampaign("started.oacg");
        MethodInfo setter = typeof(StrategicMap).GetProperty(nameof(StrategicMap.PlayerControl))?.GetSetMethod(nonPublic: true)
            ?? throw new InvalidOperationException("PlayerControl has no setter.");
        _ = setter.Invoke(obj: priorMap, parameters: [null]);
        run.List("started.oacg");
        run.Dialog.SaveFileNameEdit.Text = "started.oacg";
        run.Dialog.FileNameEdit.Text = "started.oacg";
        Exception? error = Record.Exception(run.Dialog.OpenbutClick);
        Assert.NotSame(priorCampaign, EngineFixture.Engine.Campaign);
        Assert.NotNull(EngineFixture.Engine.Campaign);
        Assert.True(EngineFixture.Engine.Campaign!.ScenarioStarted);
        Assert.NotNull(EngineFixture.Engine.StrategicMap);
        Assert.NotSame(priorMap, EngineFixture.Engine.StrategicMap);
        if (error is not null)
        {
            Assert.Contains("StartGame", error.ToString(), comparisonType: StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AStartedCampaignWithABadMapStreamKeepsTheGame()
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        run.PrepareLoadSurface();
        WorldMapCampaign campaign = EngineFixture.Engine.Campaign!;
        campaign.ScenarioStarted = true;
        SaveCampaignWithoutTheLiveMap(run, name: "badmap.oacg");
        run.List("badmap.oacg");
        run.Dialog.SaveFileNameEdit.Text = "badmap.oacg";
        run.Dialog.FileNameEdit.Text = "badmap.oacg";
        int shownBefore = run.Shown.Count;
        run.Dialog.OpenbutClick();
        Assert.True(run.Shown.Count > shownBefore);
        Assert.Same(map, EngineFixture.Engine.HexSpriteMap);
        Assert.Same(map, EngineFixture.Engine.StrategicMap);
        Assert.Same(campaign, EngineFixture.Engine.Campaign);
        Assert.False(map.ExitPending);
        FileDialogWindow.OpenSelectedGame(run.Dialog);
        Assert.Same(map, EngineFixture.Engine.HexSpriteMap);
        Assert.Same(campaign, EngineFixture.Engine.Campaign);
        Assert.False(map.ExitPending);
    }

    [Fact]
    public void AStartedCampaignWhoseActivationFailsKeepsTheGame()
    {
        using DialogRun run = new();
        _ = run.InstallGame();
        run.PrepareLoadSurface();
        run.WriteDocument("good.oasg");
        run.List("good.oasg");
        run.Dialog.SaveFileNameEdit.Text = "good.oasg";
        run.Dialog.FileNameEdit.Text = "good.oasg";
        run.Dialog.OpenbutClick();
        EngineFixture.Engine.NewCampaign(WorldMapCampaign.ClassId);
        WorldMapCampaign priorCampaign = EngineFixture.Engine.Campaign!;
        StrategicMap priorMap = EngineFixture.Engine.StrategicMap!;
        priorCampaign.ScenarioStarted = true;
        EngineFixture.Engine.SaveCampaign("started.oacg");
        MethodInfo setter = typeof(StrategicMap).GetProperty(nameof(StrategicMap.PlayerControl))?.GetSetMethod(nonPublic: true)
            ?? throw new InvalidOperationException("PlayerControl has no setter.");
        _ = setter.Invoke(obj: priorMap, parameters: [null]);
        run.List("started.oacg");
        run.Dialog.SaveFileNameEdit.Text = "started.oacg";
        run.Dialog.FileNameEdit.Text = "started.oacg";
        EngineFixture.Engine.FailMapActivation = _ => throw new IOException("missing image library");
        try
        {
            int shownBefore = run.Shown.Count;
            run.Dialog.OpenbutClick();
            Assert.True(run.Shown.Count > shownBefore);
            Assert.Contains("started.oacg", run.Shown[^1], comparisonType: StringComparison.OrdinalIgnoreCase);
            Assert.Contains("missing image library", run.Shown[^1], comparisonType: StringComparison.Ordinal);
            Assert.Same(priorMap, EngineFixture.Engine.StrategicMap);
            Assert.Same(priorMap, EngineFixture.Engine.HexSpriteMap);
            Assert.Same(priorCampaign, EngineFixture.Engine.Campaign);
        }
        finally
        {
            EngineFixture.Engine.FailMapActivation = null;
        }
    }

    [Fact]
    public void ACorruptCampaignDictionaryRefusesWithTheFile()
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        WorldMapCampaign campaign = EngineFixture.Engine.Campaign!;
        SaveCampaignWithoutTheLiveMap(run, name: "kept.oacg");
        string previousStartup = EngineFixture.Engine.StartupDirectory;
        string dictionaryDirectory = Path.Combine(run.User, "Dict");
        _ = Directory.CreateDirectory(dictionaryDirectory);
        File.WriteAllText(Path.Combine(dictionaryDirectory, "Campaign.mld"), contents: "not a dictionary");
        try
        {
            previousStartup = PointStartupAtTheSaveParent();
            run.List("kept.oacg");
            run.Dialog.SaveFileNameEdit.Text = "kept.oacg";
            run.Dialog.FileNameEdit.Text = "kept.oacg";
            int shownBefore = run.Shown.Count;
            run.Dialog.OpenbutClick();
            Assert.True(run.Shown.Count > shownBefore);
            Assert.Contains("Campaign.mld", run.Shown[^1], comparisonType: StringComparison.OrdinalIgnoreCase);
            Assert.Same(map, EngineFixture.Engine.HexSpriteMap);
            Assert.Same(map, EngineFixture.Engine.StrategicMap);
            Assert.Same(campaign, EngineFixture.Engine.Campaign);
        }
        finally
        {
            EngineFixture.Engine.StartupDirectory = previousStartup;
        }
    }

    [Fact]
    public void AFactionStartWithACorruptDictionaryShowsTheFileAndStartsNothing()
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        WorldMapCampaign campaign = EngineFixture.Engine.Campaign!;
        string saveDirectory = RtlHost.Files.CurrentDirectory;
        string previousStartup = EngineFixture.Engine.StartupDirectory;
        try
        {
            previousStartup = PointStartupAtTheSaveParent();
            Assert.True(RtlHost.Files.SetCurrentDirectory(EngineFixture.Engine.StartupDirectory));
            Assert.True(RtlHost.Files.CreateDirectory(@"Scenario\Campaign"));
            SaveCampaignWithoutTheLiveMap(run, name: @"Scenario\Campaign\Keepers.ocam");
            string dictionaryDirectory = Path.Combine(run.User, "Dict");
            _ = Directory.CreateDirectory(dictionaryDirectory);
            File.WriteAllText(Path.Combine(dictionaryDirectory, "Campaign.mld"), contents: "not a dictionary");
            CampaignJoinDialog dialog = PrepareCampaignJoin(run);
            int shownBefore = run.Shown.Count;
            InvokeStartCampaignJoin(dialog, faction: 0);
            string shown = string.Join(separator: "\n", values: run.Shown);
            Assert.True(run.Shown.Count > shownBefore);
            Assert.Contains("Campaign.mld", shown, comparisonType: StringComparison.OrdinalIgnoreCase);
            Assert.Same(campaign, EngineFixture.Engine.Campaign);
            Assert.Same(map, EngineFixture.Engine.StrategicMap);
            Assert.Same(map, EngineFixture.Engine.HexSpriteMap);
            Assert.Equal(0, dialog.Stage);
        }
        finally
        {
            _ = RtlHost.Files.SetCurrentDirectory(saveDirectory);
            EngineFixture.Engine.StartupDirectory = previousStartup;
        }
    }

    [Fact]
    public void AFactionStartWithoutAHumanPlayerReportsTheScenarioAndStartsNothing()
    {
        using DialogRun run = new();
        _ = run.InstallGame();
        string saveDirectory = RtlHost.Files.CurrentDirectory;
        string previousStartup = EngineFixture.Engine.StartupDirectory;
        List<EngineClass> added = [];
        try
        {
            previousStartup = PointStartupAtTheSaveParent();
            EnsureClass(added, engineClass: EngineClass.Of<WorldMapCampaignScenario>());
            EnsureClass(added, engineClass: EngineClass.Of<CampaignScenarioPage>());
            Assert.True(RtlHost.Files.SetCurrentDirectory(EngineFixture.Engine.StartupDirectory));
            Assert.True(RtlHost.Files.CreateDirectory(@"Scenario\Campaign"));
            WorldMapCampaign campaign = EngineFixture.Engine.Campaign!;
            WorldMapCampaignScenario introduction = new(null) { Holder = EngineFixture.Engine, Id = 1 };
            introduction.SetPath(0, value: 2);
            introduction.Owner = campaign.Scenarios;
            WorldMapCampaignScenario first = new(null) { Holder = EngineFixture.Engine, Id = 2 };
            FieldInfo field = typeof(CampaignScenario).GetField("<FileName>k__BackingField", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("The campaign scenario file-name field is missing.");
            field.SetValue(first, value: "nohuman.ohsm");
            first.Owner = campaign.Scenarios;
            SaveCampaignWithoutTheLiveMap(run, name: @"Scenario\Campaign\Keepers.ocam");
            string scenarioDirectory = Path.Combine(run.User, "Scenario", "Campaign");
            _ = Directory.CreateDirectory(scenarioDirectory);
            File.WriteAllBytes(Path.Combine(scenarioDirectory, "nohuman.ohsm"), bytes: GameFiles.Write(NoHumanDocument()));
            string campaignFile = Path.Combine(scenarioDirectory, "Keepers.ocam");
            EngineFixture.Engine.LoadCampaign(campaignFile);
            WorldMapCampaign loaded = EngineFixture.Engine.Campaign!;
            Assert.True(loaded.Scenarios.Count == 2, userMessage: File.ReadAllText(campaignFile));

            CampaignJoinDialog dialog = PrepareCampaignJoin(run);
            int shownBefore = run.Shown.Count;
            int previewDisposals = 0;
            EngineFixture.Engine.FailPreviewRead = preview => preview.MapDestroying += (_, _) => previewDisposals++;
            InvokeStartCampaignJoin(dialog, faction: 0);

            string shown = string.Join(separator: "\n", values: run.Shown);
            Assert.True(run.Shown.Count > shownBefore, userMessage: shown);
            Assert.Contains("nohuman.ohsm", shown, comparisonType: StringComparison.OrdinalIgnoreCase);
            Assert.Contains("no human player", shown, comparisonType: StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, dialog.Stage);
            Assert.Equal("", dialog.Leader.HeroName);
            Assert.Equal(1, previewDisposals);
        }
        finally
        {
            if (added.Count > 0)
            {
                EngineFixture.Engine.UnregisterEngineClasses([.. added]);
            }

            EngineFixture.Engine.FailPreviewRead = null;
            _ = RtlHost.Files.SetCurrentDirectory(saveDirectory);
            EngineFixture.Engine.StartupDirectory = previousStartup;
        }
    }

    // The shipped Keepers campaign names a real first scenario. A bad user-layer copy of that
    // file is the preview the faction start reads. The campaign load itself succeeds.
    [InstalledManifestFact]
    public void AFactionStartWithARefusedScenarioPreviewShowsTheFileAndStartsNothing()
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        IFileSystem previousFiles = RtlHost.Files;
        string previousStartup = EngineFixture.Engine.StartupDirectory;
        try
        {
            RtlHost.Files = new LayeredFileSystem(InstalledSave.Root, userDirectory: run.User);
            string root = InstalledSave.Root;
            if (!root.EndsWith('\\'))
            {
                root += "\\";
            }

            EngineFixture.Engine.StartupDirectory = root;
            List<EngineClass> added = [];
            EnsureClass(added, engineClass: EngineClass.Of<WorldMapCampaignScenario>());
            EnsureClass(added, engineClass: EngineClass.Of<CampaignScenarioPage>());
            try
            {
                EngineFixture.Engine.LoadCampaign(root + @"Scenario\Campaign\Keepers.cam");
                WorldMapCampaign loaded = EngineFixture.Engine.Campaign ?? throw new InvalidOperationException("Keepers did not load.");
                Assert.True(loaded.Scenarios.Count > 0, userMessage: $"scenarios={loaded.Scenarios.Count} failure={FileBoundary.LastFailure}");
                int id = WorldMapCampaign.GetCampaignScenario(loaded, index: 0).GetPath(0);
                string scenarioFile = WorldMapCampaign.GetCampaignScenario(index: loaded.Scenarios.IndexOfId(id), campaign: loaded).FileName;
                string scenarioDirectory = Path.Combine(run.User, "Scenario", "Campaign");
                _ = Directory.CreateDirectory(scenarioDirectory);
                // The own-extension sibling stays absent, so the read opens this named file.
                File.WriteAllBytes(Path.Combine(scenarioDirectory, scenarioFile), bytes: [1, 2, 3, 4]);

                CampaignJoinDialog dialog = PrepareCampaignJoin(run);
                int shownBefore = run.Shown.Count;
                InvokeStartCampaignJoin(dialog, faction: 0);
                string shown = string.Join(separator: "\n", values: run.Shown);
                Assert.True(run.Shown.Count > shownBefore, userMessage: shown);
                Assert.True(shown.Contains(scenarioFile, comparisonType: StringComparison.OrdinalIgnoreCase), userMessage: shown);
                Assert.Same(map, EngineFixture.Engine.StrategicMap);
                Assert.Same(map, EngineFixture.Engine.HexSpriteMap);
                Assert.Equal(0, dialog.Stage);
            }
            finally
            {
                if (added.Count > 0)
                {
                    EngineFixture.Engine.UnregisterEngineClasses([.. added]);
                }
            }
        }
        finally
        {
            RtlHost.Files = previousFiles;
            EngineFixture.Engine.StartupDirectory = previousStartup;
        }
    }

    private static void EnsureClass(List<EngineClass> added, EngineClass engineClass)
    {
        if (!EngineFixture.Engine.ClassTable.ContainsKey(engineClass.ClassId))
        {
            EngineFixture.Engine.RegisterEngineClasses([engineClass]);
            added.Add(engineClass);
        }
    }

    [Fact]
    public void ARefusedTacticalMapLeavesCombatUnsetAndShowsTheFile()
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        string saveDirectory = RtlHost.Files.CurrentDirectory;
        string previousStartup = EngineFixture.Engine.StartupDirectory;
        string directory = Path.Combine(run.User, "TCMaps");
        _ = Directory.CreateDirectory(directory);
        File.WriteAllBytes(Path.Combine(directory, "bad.HSM"), bytes: [1, 2, 3, 4]);
        bool created = false;
        void OnCreated(object? sender, EventArgs arguments) => created = true;
        map.CombatMapCreated += OnCreated;
        try
        {
            previousStartup = PointStartupAtTheSaveParent();
            bool loaded = map.InitializeCombatMap(combat: null!, fileName: @"TCMaps\bad.HSM");
            Assert.False(loaded);
            Assert.False(created);
            Assert.Null(map.CombatMap);
            Assert.Same(map, EngineFixture.Engine.StrategicMap);
            Assert.Same(map, EngineFixture.Engine.HexSpriteMap);
            string shown = string.Join(separator: "\n", values: run.Shown);
            Assert.Contains("bad.HSM", shown, comparisonType: StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            map.CombatMapCreated -= OnCreated;
            _ = RtlHost.Files.SetCurrentDirectory(saveDirectory);
            EngineFixture.Engine.StartupDirectory = previousStartup;
        }
    }

    [Fact]
    public void ANetworkMapInstallsThroughTheNetworkArm()
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        HoldExit(map);
        run.PrepareLoadSurface();
        MagicWindow magic = run.Ui.Add(new MagicWindow(run.Ui));
        SetMember(magic, nameof(MagicWindow.Window), new Window(run.Owner));
        ChatWindow chat = run.Ui.Add(new ChatWindow(run.Ui));
        SetMember(chat, nameof(ChatWindow.MainWindow), new Window(run.Owner));
        SetMember(run.Ui.TitleWindow, nameof(TitleWindow.TitlePanel), new Panel(run.Owner));
        MultiWindow multi = run.Ui.Add(new MultiWindow(run.Ui));
        SetMember(multi, nameof(MultiWindow.MultiPanel), new Panel(run.Owner));
        SetMember(multi, nameof(MultiWindow.GamePanel), new Panel(run.Owner));
        SetMember(multi, nameof(MultiWindow.TcpPanel), new Panel(run.Owner));
        SetMember(multi, nameof(MultiWindow.LanPanel), new Panel(run.Owner));
        SetMember(multi, nameof(MultiWindow.JoinPanel), new Panel(run.Owner));
        SetMember(multi, nameof(MultiWindow.EmailPanel), new Panel(run.Owner));
        SetMember(multi, nameof(MultiWindow.TcpButton), new Button(run.Owner));
        SetMember(multi, nameof(MultiWindow.IpxButton), new Button(run.Owner));
        run.WriteDocument("net.oasg");
        run.List("net.oasg");
        run.Dialog.FileLBChange(run.Dialog.FileList);
        run.Dialog.OpenbutClick();
        Assert.Same(map, EngineFixture.Engine.HexSpriteMap);
        Assert.False(map.ExitPending);
        FieldInfo attempt = typeof(FileDialogWindow).GetField("_attemptMap", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The attempt map is missing.");
        StrategicMap preview = (StrategicMap)attempt.GetValue(run.Dialog)!;
        preview.ConnectionType = PlayerConnectionType.Network;
        Exception? error = Record.Exception(() => FileDialogWindow.OpenSelectedGame(run.Dialog));
        Assert.Null(error);
        Assert.Null(EngineFixture.Engine.HexSpriteMap);
        Assert.Null(EngineFixture.Engine.Campaign);
        Assert.True(multi.TcpButton.Visible);
        FieldInfo pending = typeof(MultiWindow).GetField("_pendingMap", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The pending map field is missing.");
        string pendingMap = (string)pending.GetValue(multi)!;
        Assert.Contains("net.oasg", pendingMap, comparisonType: StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AScenarioPostmortemWritesAFileThatLoads()
    {
        using DialogRun run = new();
        LoadOwnScenario(run);
        SetCampaign(EngineFixture.Engine, campaign: null);
        string path = PostmortemSave.Write(EngineFixture.Engine);
        Assert.NotNull(FileBoundary.Open(path, profile: GameProfile.WorldMap));
    }

    [Fact]
    public void ACampaignPostmortemWritesAFileThatLoads()
    {
        using DialogRun run = new();
        LoadOwnScenario(run);
        EngineFixture.Engine.NewCampaign(WorldMapCampaign.ClassId);
        string path = PostmortemSave.Write(EngineFixture.Engine);
        Assert.NotNull(FileBoundary.Open(path, profile: GameProfile.Campaign));
    }

    [Fact]
    public void ASecondPostmortemInTheSameSecondTakesTheSuffix()
    {
        using DialogRun run = new();
        LoadOwnScenario(run);
        SetCampaign(EngineFixture.Engine, campaign: null);
        IClock previous = RtlHost.Clock;
        RtlHost.Clock = new FixtureClock(new DateTime(year: 2020, month: 1, day: 2, hour: 3, minute: 4, second: 5, kind: DateTimeKind.Utc));
        try
        {
            string first = PostmortemSave.Write(EngineFixture.Engine);
            string second = PostmortemSave.Write(EngineFixture.Engine);
            Assert.Contains("-2", Path.GetFileName(second), comparisonType: StringComparison.Ordinal);
            Assert.NotNull(FileBoundary.Open(first, profile: GameProfile.WorldMap));
            Assert.NotNull(FileBoundary.Open(second, profile: GameProfile.WorldMap));
        }
        finally
        {
            RtlHost.Clock = previous;
        }
    }

    [Fact]
    public void ACampaignPostmortemWithoutAMapLeavesTheHeldMap()
    {
        using DialogRun run = new();
        _ = run.InstallGame();
        WorldMapCampaign campaign = EngineFixture.Engine.Campaign!;
        NestedDocumentNode held = NestedMaps.Unknown();
        campaign.Map = held;
        EngineFixture.SetMap(null);
        // The no-map branch stores the held map, and the write refuses its class.
        Exception? error = Record.Exception(() => PostmortemSave.Write(EngineFixture.Engine));
        GameFileErrorException fileError = Assert.IsType<GameFileErrorException>(error);
        Assert.Contains(Codes.UnknownClass, fileError.Message, comparisonType: StringComparison.Ordinal);
        Assert.Same(held, campaign.Map);
    }

    [Fact]
    public void ACampaignPostmortemThatThrowsAfterTheMapIsWrittenLeavesTheHeldMap()
    {
        using DialogRun run = new();
        LoadOwnScenario(run);
        EngineFixture.Engine.NewCampaign(WorldMapCampaign.ClassId);
        WorldMapCampaign campaign = EngineFixture.Engine.Campaign!;
        NestedDocumentNode held = NestedMaps.Unknown();
        campaign.Map = held;
        EngineFixture.Engine.StrategicMap!.SetModified();
        IClock previous = RtlHost.Clock;
        DateTime stamp = new(year: 2020, month: 1, day: 2, hour: 3, minute: 4, second: 5, kind: DateTimeKind.Utc);
        RtlHost.Clock = new FixtureClock(stamp);
        try
        {
            string folder = Path.Combine(run.User, "Postmortem");
            _ = Directory.CreateDirectory(folder);
            string extension = FileBoundary.WriteExtension(DocumentKind.CampaignSave);
            string name = $"Postmortem{stamp.ToString("yyyyMMdd-HHmmss", provider: System.Globalization.CultureInfo.InvariantCulture)}{extension}";
            _ = Directory.CreateDirectory(Path.Combine(folder, name));
            Exception? error = Record.Exception(() => PostmortemSave.Write(EngineFixture.Engine));
            Assert.Same(held, campaign.Map);
            Assert.True(EngineFixture.Engine.StrategicMap!.Status.Contains(HexSpriteMapStatuses.Modified));
            Assert.NotNull(error);
        }
        finally
        {
            RtlHost.Clock = previous;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACampaignSaveThatFailsPutsTheHeldMapBack(bool hasMap)
    {
        using DialogRun run = new();
        LoadOwnScenario(run);
        EngineFixture.Engine.NewCampaign(WorldMapCampaign.ClassId);
        WorldMapCampaign campaign = EngineFixture.Engine.Campaign!;
        NestedDocumentNode held = NestedMaps.Unknown();
        campaign.Map = held;
        EngineFixture.Engine.StrategicMap!.SetModified();
        // A directory with the name of the file refuses the store after the map is written.
        string path = Path.Combine(run.User, "Save", $"refused{FileBoundary.WriteExtension(DocumentKind.CampaignSave)}");
        _ = Directory.CreateDirectory(path);
        if (!hasMap)
        {
            EngineFixture.SetMap(null);
        }

        _ = Assert.Throws<GameFileErrorException>(() => EngineFixture.Engine.SaveCampaign(path));
        Assert.Same(held, campaign.Map);
        if (hasMap)
        {
            Assert.True(EngineFixture.Engine.StrategicMap!.Status.Contains(HexSpriteMapStatuses.Modified));
            Directory.Delete(path);
            EngineFixture.Engine.SaveCampaign(path);
            Assert.NotSame(held, campaign.Map);
            Assert.NotNull(FileBoundary.Open(path, profile: GameProfile.Campaign));
        }
    }

    [Fact]
    public void ACampaignPostmortemLeavesTheModifiedFlagAndTheHeldMap()
    {
        using DialogRun run = new();
        LoadOwnScenario(run);
        EngineFixture.Engine.NewCampaign(WorldMapCampaign.ClassId);
        StrategicMap map = EngineFixture.Engine.StrategicMap!;
        map.SetModified();
        WorldMapCampaign campaign = EngineFixture.Engine.Campaign!;
        NestedDocumentNode held = NestedMaps.Unknown();
        campaign.Map = held;
        string path = PostmortemSave.Write(EngineFixture.Engine);
        Assert.True(map.Status.Contains(HexSpriteMapStatuses.Modified));
        Assert.Same(held, campaign.Map);
        Assert.NotNull(FileBoundary.Open(path, profile: GameProfile.Campaign));
    }

    [Fact]
    public void AScenarioPostmortemLeavesTheModifiedFlag()
    {
        using DialogRun run = new();
        LoadOwnScenario(run);
        SetCampaign(EngineFixture.Engine, campaign: null);
        StrategicMap map = EngineFixture.Engine.StrategicMap;
        map.SetModified();
        string path = PostmortemSave.Write(EngineFixture.Engine);
        Assert.True(map.Status.Contains(HexSpriteMapStatuses.Modified));
        Assert.NotNull(FileBoundary.Open(path, profile: GameProfile.WorldMap));
    }

    private static void LoadOwnScenario(DialogRun run)
    {
        _ = run.InstallGame();
        run.PrepareLoadSurface();
        run.WriteDocument("good.oasg");
        run.List("good.oasg");
        run.Dialog.SaveFileNameEdit.Text = "good.oasg";
        run.Dialog.FileNameEdit.Text = "good.oasg";
        run.Dialog.OpenbutClick();
        Assert.NotNull(EngineFixture.Engine.StrategicMap);
    }

    // The deferred open is the frame's action. A refusal leaves the exit clear, so the old
    // hand copy of the frame tail never reached it.
    private static void DriveExitFrame(DialogRun run) => FileDialogWindow.OpenSelectedGame(run.Dialog);

    // ResetCampaignJoin reads the panels and the title window before any file read. The message
    // dialog stays out, so a refusal reaches Shown through ShowMessage.
    private static CampaignJoinDialog PrepareCampaignJoin(DialogRun run)
    {
        TitleWindow titles = run.Ui.Add(new TitleWindow(run.Ui));
        SetMember(titles, nameof(TitleWindow.MainWindow), new Window(run.Owner));
        _ = run.Ui.Add(new UIFonts());
        _ = run.Ui.Add(new WorldMap(run.Ui));
        CampaignJoinDialog dialog = new(run.Ui);
        dialog.CampaignJoinDialogCreate();
        SetMember(dialog, nameof(CampaignJoinDialog.CharacterGenerationPanel), new Panel(run.Owner));
        SetMember(dialog, nameof(CampaignJoinDialog.LeaderTypePanel), new Panel(run.Owner));
        SetMember(dialog, nameof(CampaignJoinDialog.ScrollTextView), new UserDrawBox(run.Owner));
        return dialog;
    }

    private static void InvokeStartCampaignJoin(CampaignJoinDialog dialog, int faction)
    {
        MethodInfo method = typeof(FactionSelectionWindow).GetMethod("StartCampaignJoin", bindingAttr: BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("StartCampaignJoin is missing.");
        try
        {
            _ = method.Invoke(obj: null, parameters: [dialog, faction]);
        }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw();
        }
    }

    private static void SaveCampaignWithoutTheLiveMap(DialogRun run, string name)
    {
        GameEngine engine = EngineFixture.Engine;
        GameMap? parked = engine.HexSpriteMap;
        engine.SetHexSpriteMapWithoutCurrentMap(null);
        try
        {
            engine.SaveCampaign(name);
        }
        finally
        {
            engine.SetHexSpriteMapWithoutCurrentMap(parked);
        }

        _ = run;
    }

    private static string PointStartupAtTheSaveParent()
    {
        string saveDirectory = RtlHost.Files.CurrentDirectory.TrimEnd('\\');
        string rootDirectory = Path.GetDirectoryName(saveDirectory) ?? saveDirectory;
        if (!rootDirectory.EndsWith('\\'))
        {
            rootDirectory += "\\";
        }

        string previousStartup = EngineFixture.Engine.StartupDirectory;
        EngineFixture.Engine.StartupDirectory = rootDirectory;
        return previousStartup;
    }

    private static void HoldExit(StrategicMap map)
    {
        MethodInfo setter = typeof(StrategicMap).GetProperty(nameof(StrategicMap.PlayerControl))?.GetSetMethod(nonPublic: true)
            ?? throw new InvalidOperationException("PlayerControl has no setter.");
        _ = setter.Invoke(obj: map, parameters: [new HoldingPlayerControl()]);
    }

    private static int CountOf(string needle, string text)
    {
        int count = 0;
        int index = 0;
        while (index < text.Length)
        {
            int foundIndex = text.IndexOf(needle, startIndex: index, comparisonType: StringComparison.Ordinal);
            if (foundIndex < 0)
            {
                return count;
            }

            count++;
            index = foundIndex + needle.Length;
        }

        return count;
    }

    private readonly record struct RefusedLoadResult(Exception? Error, ExitGameMode? Mode, int Day, bool Fault, int Postmortem, int PostmortemAfter);

    // The compare runs before ExitGame. The recorder keeps the mode, marks the exit, and then
    // leaves the control empty so the load that follows matches a map with no control.
    private sealed class ModeRecordingPlayerControl(StrategicMap map) : PlayerControl(null)
    {
        public ExitGameMode? RequestedMode { get; private set; }

        public override void ExitGame(ExitGameMode mode, ExitGameCallBack? done)
        {
            RequestedMode = mode;
            map.ExecuteExitGame();
            done?.Invoke(mode, Exited: true);
            MethodInfo setter = typeof(StrategicMap).GetProperty(nameof(StrategicMap.PlayerControl))?.GetSetMethod(nonPublic: true)
                ?? throw new InvalidOperationException("PlayerControl has no setter.");
            _ = setter.Invoke(obj: map, parameters: [null]);
        }
    }

    private static RefusedLoadResult ProbeRefusedStoredLoad(bool campaign)
    {
        using DialogRun run = new();
        StrategicMap map = run.InstallGame();
        run.PrepareLoadSurface();
        run.WriteDocument("good.oasg");
        run.List("good.oasg");
        run.Dialog.FileLBChange(run.Dialog.FileList);
        if (campaign)
        {
            EngineFixture.Engine.Campaign!.FileName = "bad\u0000.asg";
        }
        else
        {
            SetCampaign(EngineFixture.Engine, campaign: null);
            map.FileName = "bad\u0000.asg";
        }

        ModeRecordingPlayerControl recorder = new(map);
        MethodInfo setter = typeof(StrategicMap).GetProperty(nameof(StrategicMap.PlayerControl))?.GetSetMethod(nonPublic: true)
            ?? throw new InvalidOperationException("PlayerControl has no setter.");
        _ = setter.Invoke(obj: map, parameters: [recorder]);
        string postmortemDirectory = Path.Combine(run.User, "Postmortem");
        int postmortem = Directory.Exists(postmortemDirectory) ? Directory.GetFiles(postmortemDirectory).Length : 0;
        Exception? error = Record.Exception(run.Dialog.OpenbutClick);
        int day = EngineFixture.Engine.StrategicMap?.Day ?? -1;
        int written = Directory.Exists(postmortemDirectory) ? Directory.GetFiles(postmortemDirectory).Length : 0;
        return new RefusedLoadResult(
            Error: error,
            Mode: recorder.RequestedMode,
            Day: day,
            Fault: InputFault.StateUnknown,
            Postmortem: postmortem,
            PostmortemAfter: written);
    }

    private sealed class HoldingPlayerControl : PlayerControl
    {
        public HoldingPlayerControl() : base(null)
        {
        }

        public override void ExitGame(ExitGameMode mode, ExitGameCallBack? done)
        {
        }
    }

    private sealed class SessionPlay : GDPlay
    {
        public override int CreateSession() => 0;
    }

    private static void WriteInlineFrame(ImageLibraryFont font, string[] rows, string fileName, int top)
    {
        string? directory = Environment.GetEnvironmentVariable("AOW_INLINE_ERROR_DIR");
        if (string.IsNullOrEmpty(directory))
        {
            return;
        }

        string path = Path.Combine(directory, fileName);
        WriteFramePng(path, font: font, rows: rows, top: top);
        Assert.True(new FileInfo(path).Length > 32);
    }

    private static void WriteFramePng(string path, ImageLibraryFont font, string[] rows, int top)
    {
        const int width = 640;
        const int height = 480;
        const int left = 165;
        Dib16Surface surface = new(width, height, pixelFormatId: PixelFormat.Rgb555);
        try
        {
            _ = surface.Clear(Color.Black);
            LockedSurface locked = default;
            _ = surface.Lock(ref locked);
            IFileSystem hostFiles = RtlHost.Files;
            RtlHost.Files = new PhysicalFileSystem();
            try
            {
                font.Color = new(160, 169, 143);
                int rowHeight = Math.Max(font.Height, 1);
                for (int i = 0; i < rows.Length; i++)
                {
                    font.ShowText(left, top + (i * rowHeight), text: rows[i], lockedSurface: locked);
                }

                byte[] rgb = new byte[width * height * 3];
                int ink = 0;
                for (int y = 0; y < height; y++)
                {
                    int row = locked.DataIndex + (y * locked.Pitch);
                    for (int x = 0; x < width; x++)
                    {
                        int pixel = locked.Data![row + (x * 2)] | (locked.Data[row + (x * 2) + 1] << 8);
                        int index = ((y * width) + x) * 3;
                        rgb[index] = (byte)(((pixel >> 10) & 31) * 255 / 31);
                        rgb[index + 1] = (byte)(((pixel >> 5) & 31) * 255 / 31);
                        rgb[index + 2] = (byte)((pixel & 31) * 255 / 31);
                        if (pixel != 0)
                        {
                            ink++;
                        }
                    }
                }

                Assert.True(ink > 8, userMessage: "The inline rows drew no glyphs.");
                File.WriteAllBytes(path, bytes: Png(width, height, rgb: rgb));
            }
            finally
            {
                RtlHost.Files = hostFiles;
                _ = surface.Unlock();
            }
        }
        finally
        {
            surface.Dispose();
        }
    }

    private static byte[] Png(int width, int height, byte[] rgb)
    {
        byte[] rows = new byte[height * ((width * 3) + 1)];
        for (int y = 0; y < height; y++)
        {
            int source = y * width * 3;
            int destination = y * ((width * 3) + 1);
            rows[destination] = 0;
            rgb.AsSpan(source, length: width * 3).CopyTo(rows.AsSpan(destination + 1));
        }

        using MemoryStream stream = new();
        stream.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, value: width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), value: height);
        header[8] = 8;
        header[9] = 2;
        PngChunk(stream, type: "IHDR"u8, data: header);
        PngChunk(stream, type: "IDAT"u8, data: Zlib(rows));
        PngChunk(stream, type: "IEND"u8, data: []);
        return stream.ToArray();
    }

    private static byte[] Zlib(byte[] data)
    {
        using MemoryStream blocks = new();
        int offset = 0;
        while (offset < data.Length)
        {
            int count = Math.Min(65_535, data.Length - offset);
            bool last = offset + count >= data.Length;
            blocks.WriteByte((byte)(last ? 0x01 : 0x00));
            blocks.WriteByte((byte)count);
            blocks.WriteByte((byte)(count >> 8));
            ushort complement = (ushort)~count;
            blocks.WriteByte((byte)complement);
            blocks.WriteByte((byte)(complement >> 8));
            blocks.Write(data, offset, count);
            offset += count;
        }

        byte[] raw = blocks.ToArray();
        byte[] stored = new byte[2 + raw.Length + 4];
        stored[0] = 0x78;
        stored[1] = 0x01;
        raw.CopyTo(stored, index: 2);
        BinaryPrimitives.WriteUInt32BigEndian(stored.AsSpan(2 + raw.Length), value: Adler(data));
        return stored;
    }

    private static uint Adler(byte[] data)
    {
        uint first = 1;
        uint second = 0;
        foreach (byte value in data)
        {
            first = (first + value) % 65_521;
            second = (second + first) % 65_521;
        }

        return (second << 16) | first;
    }

    private static void PngChunk(Stream stream, ReadOnlySpan<byte> type, byte[] data)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, value: data.Length);
        stream.Write(length);
        stream.Write(type);
        stream.Write(data);
        Span<byte> crc = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, value: PngCrc(type, data));
        stream.Write(crc);
    }

    private static uint PngCrc(ReadOnlySpan<byte> type, byte[] data)
    {
        uint crc = 0xFFFF_FFFF;
        void Feed(byte value)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
            {
                uint mask = (uint)-(int)(crc & 1) & 0xEDB8_8320;
                crc = (crc >> 1) ^ mask;
            }
        }

        foreach (byte value in type)
        {
            Feed(value);
        }

        foreach (byte value in data)
        {
            Feed(value);
        }

        return ~crc;
    }

    private static void KeepTheLoadedMapQuiet(StrategicMap map)
    {
        MethodInfo setter = typeof(StrategicMap).GetProperty(nameof(StrategicMap.PlayerControl))?.GetSetMethod(nonPublic: true)
            ?? throw new InvalidOperationException("PlayerControl has no setter.");
        _ = setter.Invoke(obj: map, parameters: [new PlayerControl(null)]);
    }

    private static void SetMember(object target, string name, object value)
    {
        PropertyInfo property = target.GetType().GetProperty(name, bindingAttr: BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(name);
        MethodInfo setter = property.GetSetMethod(nonPublic: true) ?? throw new InvalidOperationException(name);
        _ = setter.Invoke(target, parameters: [value]);
    }

    private static void SetCampaign(GameEngine engine, WorldMapCampaign? campaign)
    {
        PropertyInfo property = typeof(GameEngine).GetProperty(nameof(GameEngine.Campaign))
            ?? throw new InvalidOperationException(nameof(GameEngine.Campaign));
        property.SetValue(obj: engine, value: campaign);
    }

    private static void HoldVisible(UIComponent component)
    {
        FieldInfo field = typeof(UIComponent).GetField("_visible", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The window visibility field is missing.");
        field.SetValue(component, value: true);
    }

    private static JsonObject SaveDocument()
    {
        JsonObject level = new JsonObject()
            .Add("$class", new JsonString("MapLevel"))
            .Add("Width", new JsonInteger(1))
            .Add("Height", new JsonInteger(1))
            .Add("Fields", new JsonArray().Add(new JsonArray().Add(new JsonObject().Add("HexSpriteList", new JsonArray()))));
        JsonObject container = new JsonObject()
            .Add("$class", new JsonString("MapContainer"))
            .Add("Width", new JsonInteger(1))
            .Add("Height", new JsonInteger(1))
            .Add("LevelCount", new JsonInteger(1))
            .Add("Levels", new JsonArray().Add(level));
        JsonArray players = new JsonArray()
            .Add(new JsonObject().Add("$class", new JsonString("Player")).Add("PlayerIndex", new JsonInteger(0)))
            .Add(new JsonObject().Add("$class", new JsonString("Player")).Add("PlayerIndex", new JsonInteger(1)));
        JsonObject root = new JsonObject()
            .Add("$class", new JsonString("StrategicMap"))
            .Add("Day", new JsonInteger(4))
            .Add("Players", players)
            .Add("StructureControl", new JsonObject().Add("CityCount", new JsonInteger(2)))
            .Add("Map", container);
        return new JsonObject()
            .Add("$format", new JsonString(OwnFormat.FormatName))
            .Add("$version", new JsonInteger(OwnFormat.CurrentVersion))
            .Add("$kind", new JsonString("save"))
            .Add("$container", new JsonObject().Add("profile", new JsonString("world-hsm")).Add("compression", new JsonString("cfs")).Add("level", new JsonInteger(2)))
            .Add("root", root);
    }

    private static JsonObject NoHumanDocument()
    {
        JsonObject document = SaveDocument();
        JsonObject root = (JsonObject)document["root"]!;
        JsonArray players = (JsonArray)root["Players"]!;
        foreach (JsonObject player in players.Items.Cast<JsonObject>())
        {
            _ = player.Add("PlayerType", new JsonInteger((int)PlayerType.Cpu1));
        }

        return document;
    }

    private static JsonObject FutureDocument()
    {
        JsonObject document = SaveDocument();
        JsonObject root = (JsonObject)document["root"]!;
        _ = root.Add("FutureMember", new JsonInteger(1));
        return document;
    }

    // A dungeon the fixture engine does not register, stored as a map child. A preview reads
    // those children and leaves the stored map levels unread, so a dungeon on a field stays
    // invisible until a full load. Both reads go on without the child.
    private static JsonObject DroppedMapDocument()
    {
        JsonObject document = SaveDocument();
        JsonObject root = (JsonObject)document["root"]!;
        JsonObject dungeon = new JsonObject()
            .Add("$class", new JsonString("Dungeon"));
        // A map with a second child holds a list of them, the levels first.
        root.Find("Map")!.Value = new JsonArray().Add(root["Map"]!).Add(dungeon);
        return document;
    }

    private sealed class DialogRun : IDisposable
    {
        private readonly string _directory;
        private readonly GameMap? _parkedHex;
        private readonly StrategicMap? _parkedMap;
        private readonly WorldMapCampaign? _parkedCampaign;
        private readonly SoundSystem? _sound;
        private readonly SongPlayer? _songs;
        private readonly Action<string> _previousMessages;
        private StrategicMap? _installed;
        private EngineClass? _removedClass;
        private EngineClass? _registeredCampaign;
        private Action<StrategicMap>? _previousLoadedHook;
        private bool _hookInstalled;

        internal DialogRun()
        {
            _directory = Path.Combine(Path.GetTempPath(), $"open-aow-fold-{Guid.NewGuid():N}");
            string root = Path.Combine(_directory, "root");
            User = Path.Combine(_directory, "user");
            _previousMessages = LegacyApplication.MessageHandler;
            _sound = AudioHost.SoundSystem;
            _songs = AudioHost.SongPlayer;
            GameEngine engine = EngineFixture.Engine;
            _parkedHex = engine.HexSpriteMap;
            _parkedMap = engine.StrategicMap;
            _parkedCampaign = engine.Campaign;
            try
            {
                AudioHost.SoundSystem = null;
                AudioHost.SongPlayer = new SongPlayer();
                engine.SetHexSpriteMapWithoutCurrentMap(null);
                EngineFixture.SetMap(null);
                SetCampaign(engine, campaign: null);
                _ = Directory.CreateDirectory(root);
                _ = Directory.CreateDirectory(Path.Combine(User, "Save"));
                RtlHost.Files = new LayeredFileSystem(root, userDirectory: User);
                Shown = [];
                LegacyApplication.MessageHandler = Shown.Add;
                Owner = new Component();
                Ui = new UIContext(engine);
                _ = Ui.Add(new General(Ui));
                Dialog = Ui.Add(new FileDialogWindow(Ui));
                Dialog.Directories = [];
                Dialog.Files = [];
                Dialog.Drives = [];
                Dialog.Mode = 0;
                Dialog.FileList = new ListBox<FileTime>(Owner);
                Dialog.SaveList = new ListBox<FileTime>(Owner);
                Dialog.DateList = new ListBox<FileTime>(Owner);
                Dialog.PathEdit = new Edit(Owner);
                Dialog.SaveFileNameEdit = new Edit(Owner);
                Dialog.FileNameEdit = new Edit(Owner);
                Dialog.ScenarioPlayersLabel = new Label(Owner);
                Dialog.ScenarioSizeLabel = new Label(Owner);
                Dialog.ScenarioTownsLabel = new Label(Owner);
                Dialog.SavedPlayersLabel = new Label(Owner);
                Dialog.SavedSizeLabel = new Label(Owner);
                Dialog.SavedTownsLabel = new Label(Owner);
                Dialog.SavedTurnsLabel = new Label(Owner);
                SetMember(Dialog, nameof(FileDialogWindow.Window), new Window(Owner));
                Assert.True(RtlHost.Files.SetCurrentDirectory("Save"));
            }
            catch
            {
                ConstructionUndo.Call(Dispose);
                throw;
            }
        }

        internal string User { get; }

        internal Component Owner { get; }

        internal UIContext Ui { get; }

        internal FileDialogWindow Dialog { get; }

        internal List<string> Shown { get; }

        internal StrategicMap InstallGame()
        {
            GameEngine engine = EngineFixture.Engine;
            EngineClass campaignClass = EngineClass.Of<WorldMapCampaign>();
            if (!engine.ClassTable.ContainsKey(campaignClass.ClassId))
            {
                engine.RegisterEngineClasses([campaignClass]);
                _registeredCampaign = campaignClass;
            }

            StrategicMap map = engine.CreateEngineObject<StrategicMap>(StrategicMap.ClassId, owner: engine);
            engine.HexSpriteMap = map;
            _installed = map;
            engine.NewCampaign(WorldMapCampaign.ClassId);
            return map;
        }

        internal void UnregisterMapClass()
        {
            _removedClass = EngineClass.Of<StrategicMap>();
            EngineFixture.Engine.UnregisterEngineClasses([_removedClass]);
        }

        internal void PrepareLoadSurface()
        {
            Ui.General.GeneralCreate();
            ProgressDialog progress = Ui.Add(new ProgressDialog(Ui));
            SetMember(progress, nameof(ProgressDialog.TitleLabel), new Label(Owner));
            SetMember(progress, nameof(ProgressDialog.StatusLabel), new Label(Owner));
            SetMember(progress, nameof(ProgressDialog.ProgressBar), new Gauge(Owner));
            Window window = new(Owner);
            HoldVisible(window);
            SetMember(progress, nameof(ProgressDialog.Window), window);
            TitleScene title = Ui.Add(new TitleScene(Ui));
            UserWindow titleWindow = new(Owner);
            HoldVisible(titleWindow);
            SetMember(title, nameof(TitleScene.Window), titleWindow);
            Ui.General.Manager = new WindowManager(Owner);

            SoundDialog sound = Ui.Add(new SoundDialog(Ui));
            SetMember(sound, nameof(SoundDialog.MusicVolumeSlider), new HorizontalScrollBar(Owner));
            PopupWindows popups = Ui.Add(new PopupWindows(Ui));
            SetMember(popups, nameof(PopupWindows.OverviewsMenu), new Menu(Owner));
            TitleWindow titles = Ui.Add(new TitleWindow(Ui));
            SetMember(titles, nameof(TitleWindow.MainWindow), new Window(Owner));

            TaskBar bar = Ui.Add(new TaskBar(Ui));
            SetMember(bar, nameof(TaskBar.TaskWindow), new Window(Owner));
            bar.WorldTurnButton = new TurnButton(Owner);
            SetMember(bar, nameof(TaskBar.ChatButton), new Button(Owner));
            SetMember(bar, nameof(TaskBar.CurrentPlayerImage), new Image(Owner));
            SetMember(bar, nameof(TaskBar.PartyButton), new Button(Owner));
            SetMember(bar, nameof(TaskBar.StructureButton), new Button(Owner));
            bar.PlayerIndicatorFrame = new Frame(Owner);
            bar.WorldMessageEdit = new Edit(Owner);

            MapWindow mapWindow = Ui.Add(new MapWindow(Ui));
            mapWindow.MainWindow = new Window(Owner);
            mapWindow.MapViewer = new HexSpriteMapViewer(Owner);
            ScannerWindow scanner = Ui.Add(new ScannerWindow(Ui));
            SetMember(scanner, nameof(ScannerWindow.MainWindow), new Window(Owner));
            SetMember(scanner, nameof(ScannerWindow.Scanner), new Scanner(Owner));
            SetMember(scanner, nameof(ScannerWindow.ScannerTabs), new TabPanel(Owner));

            SetupEvents events = Ui.Add(new SetupEvents(Ui));
            events.DirectPlay = new GDPlay();
            RealmWindow realm = Ui.Add(new RealmWindow(Ui));
            SetMember(realm, nameof(RealmWindow.Window), new Window(Owner));
            _ = Ui.Add(new MapEvents(Ui));
            PlayerInfoWindow playerInfo = Ui.Add(new PlayerInfoWindow(Ui));
            SetMember(playerInfo, nameof(PlayerInfoWindow.MainWindow), new Window(Owner));
            SetMember(playerInfo, nameof(PlayerInfoWindow.PlayerLabel), new Label(Owner));
            SetMember(playerInfo, nameof(PlayerInfoWindow.RaceLabel), new Label(Owner));
            SetMember(playerInfo, nameof(PlayerInfoWindow.TurnLabel), new Label(Owner));
            SetMember(playerInfo, nameof(PlayerInfoWindow.RaceShield), new Image(Owner));
            _ = Ui.Add(new VideoDialog(Ui));

            ControlWindow control = Ui.Add(new ControlWindow(Ui));
            SetMember(control, nameof(ControlWindow.MainWindow), new Window(Owner));
            SetMember(control, nameof(ControlWindow.MovesLabel), new Label(Owner));
            SetMember(control, nameof(ControlWindow.MoveIcon), new Image(Owner));
            for (int slot = 1; slot <= 8; slot++)
            {
                SetMember(control, name: $"EmptySlot{slot}Frame", value: new Frame(Owner));
                SetMember(control, name: $"EmptyCheck{slot}Frame", value: new Frame(Owner));
            }

            UnitWindow units = Ui.Add(new UnitWindow(Ui));
            SetMember(units, nameof(UnitWindow.MainWindow), new Window(Owner));
            InfoWindow structureInfo = Ui.Add(new InfoWindow(Ui));
            SetMember(structureInfo, nameof(InfoWindow.MainWindow), new Window(Owner));
            SetMember(structureInfo, nameof(InfoWindow.StructureNameLabel), new Label(Owner));
            SetMember(structureInfo, nameof(InfoWindow.StructureLine), new ArnoLine(Owner));
            SetMember(structureInfo, nameof(InfoWindow.SignTextMemo), new Memo(Owner));

            // Activation builds a turn control whose loaded-map start runs the tactical queue.
            // The fact only needs the map installed, so the hook leaves a control that starts quiet.
            _previousLoadedHook = HeadlessHooks.BeforeStartLoadedMap;
            HeadlessHooks.BeforeStartLoadedMap = KeepTheLoadedMapQuiet;
            _hookInstalled = true;
        }

        internal void Write(string name, string contents)
            => File.WriteAllText(Path.Combine(User, "Save", name), contents);

        internal void WriteDocument(string name)
            => File.WriteAllBytes(Path.Combine(User, "Save", name), bytes: GameFiles.Write(SaveDocument()));

        internal void WriteJson(string name, JsonObject document)
            => File.WriteAllBytes(Path.Combine(User, "Save", name), bytes: GameFiles.Write(document));

        internal void ReplaceMessages(Action<string> onMessage)
        {
            LegacyApplication.MessageHandler = text =>
            {
                onMessage(text);
                Shown.Add(text);
            };
        }

        internal MessageDialog InstallMessageDialog()
        {
            MessageDialog dialog = Ui.Add(new MessageDialog(Ui));
            SetMember(dialog, nameof(MessageDialog.Window), new Window(Owner));
            SetMember(dialog, nameof(MessageDialog.TitleLabel), new Label(Owner));
            SetMember(dialog, nameof(MessageDialog.YesNoPanel), new Panel(Owner));
            SetMember(dialog, nameof(MessageDialog.OKPanel), new Panel(Owner));
            SetMember(dialog, nameof(MessageDialog.OKCancelPanel), new Panel(Owner));
            SetMember(dialog, nameof(MessageDialog.YesNoCancelPanel), new Panel(Owner));
            SetMember(dialog, nameof(MessageDialog.MessageMemo), new Memo(Owner));
            SetMember(dialog, nameof(MessageDialog.MemoPanel), new Panel(Owner));
            SetMember(dialog, nameof(MessageDialog.HeaderMemoPanel), new Panel(Owner));
            SetMember(dialog, nameof(MessageDialog.HeaderMemo), new Memo(Owner));
            SetMember(dialog, nameof(MessageDialog.HeaderLabel), new Label(Owner));
            return dialog;
        }

        internal void InstallScenarioPick()
        {
            ScenarioSetup setup = Ui.Add(new ScenarioSetup(Ui));
            SetupEvents events = Ui.Add(new SetupEvents(Ui));
            SetupControl control = new(events);
            events.SetupControl = control;
            setup.SetupControl = control;
        }

        internal MultiWindow InstallPendingHost()
        {
            InstallScenarioPick();
            MultiWindow multi = Ui.Add(new MultiWindow(Ui));
            SetMember(multi, nameof(MultiWindow.MultiPanel), new Panel(Owner));
            FieldInfo field = typeof(MultiWindow).GetField("_pendingMap", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("The pending map field is missing.");
            field.SetValue(obj: multi, value: "missing.hsm");
            return multi;
        }

        internal void List(string name)
        {
            Dialog.FindFiles();
            int index = Dialog.FileList.Items.IndexOf(name);
            Assert.True(index >= 0);
            Dialog.FileList.Selected = index;
        }

        public void Dispose()
        {
            try
            {
                GameEngine engine = EngineFixture.Engine;
                if (_removedClass is not null)
                {
                    engine.RegisterEngineClasses([_removedClass]);
                }

                if (_installed is not null && ReferenceEquals(engine.HexSpriteMap, _installed))
                {
                    engine.SetHexSpriteMapWithoutCurrentMap(null);
                    EngineFixture.SetMap(null);
                    _installed.Dispose();
                }
                else if (_installed is not null && ReferenceEquals(engine.StrategicMap, _installed))
                {
                    EngineFixture.SetMap(null);
                }

                StrategicMap? loaded = engine.StrategicMap;
                if (loaded is not null && !ReferenceEquals(loaded, _parkedMap) && !ReferenceEquals(loaded, _installed))
                {
                    engine.SetHexSpriteMapWithoutCurrentMap(null);
                    EngineFixture.SetMap(null);
                    loaded.Dispose();
                }

                if (!ReferenceEquals(engine.Campaign, _parkedCampaign))
                {
                    engine.CloseCampaign();
                }

                if (_registeredCampaign is not null)
                {
                    engine.UnregisterEngineClasses([_registeredCampaign]);
                }

                SetCampaign(engine, campaign: _parkedCampaign);
                engine.SetHexSpriteMapWithoutCurrentMap(_parkedHex);
                EngineFixture.SetMap(_parkedMap);
                Dialog?.FileDialogWindowDestroy();
                Dialog?.Dispose();
                Owner?.Dispose();
            }
            finally
            {
                AudioHost.SoundSystem = _sound;
                AudioHost.SongPlayer = _songs;
                LegacyApplication.MessageHandler = _previousMessages;
                if (_hookInstalled)
                {
                    HeadlessHooks.BeforeStartLoadedMap = _previousLoadedHook;
                }

                if (Directory.Exists(_directory))
                {
                    Directory.Delete(_directory, recursive: true);
                }
            }
        }
    }

    // The preview, the stamp and the match open the file. A later open throws, so the install's
    // read fails after those three.
    private sealed class SecondOpenFails(IFileSystem inner, string name, int failAfter) : DelegatingFileSystem(inner)
    {
        private int _count;

        public override Stream Open(string path, FileOpenMode mode)
        {
            if (path.EndsWith(name, comparisonType: StringComparison.OrdinalIgnoreCase))
            {
                _count++;
                if (_count > failAfter)
                {
                    throw new FileNotFoundException(path);
                }
            }

            return Inner.Open(path, mode: mode);
        }
    }
}
