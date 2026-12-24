using System.Reflection;
using Aow.Engine;
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Game.Draw.Images;
using Aow.Game.Events;
using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.UI.Windows;
using Aow.Game.World.Map;
using Aow.Platform;

namespace Aow.Game.Tests;

[Collection("Engine")]
[EngineState]
public sealed class FileDialogRegressionTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"open-aow-file-dialog-{Guid.NewGuid():N}");
    private bool _registeredCampaign;

    public FileDialogRegressionTests()
    {
        _ = Directory.CreateDirectory(Path.Combine(_directory, "root"));
        _ = Directory.CreateDirectory(Path.Combine(_directory, "user", "Save"));
    }

    public void Dispose()
    {
        EngineFixture.Engine.FailPreviewRead = null;
        if (_registeredCampaign)
        {
            EngineFixture.Engine.UnregisterEngineClasses([EngineClass.Of<WorldMapCampaign>()]);
        }

        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("v1.2", "v1.2")]
    [InlineData("a.b.c", "a.b.c")]
    [InlineData("x.ASG", "x")]
    [InlineData("x.asg.asg", "x.asg")]
    [InlineData("x.oasg", "x")]
    public void ATypedSaveNameLosesOnlyItsFinalSaveExtension(string typed, string expectedBase)
    {
        UseLayers();
        using DialogFixture fixture = new();
        StrategicMap map = InstallMap(fixture);
        SaveGameEventLog save = new(null, holder: map);
        SetField(fixture.Dialog, name: "_saveEvent", value: save);
        fixture.Dialog.Mode = 1;
        fixture.Dialog.LastFileName = "kept";
        fixture.Dialog.SaveFileNameEdit.Text = typed;

        fixture.Dialog.OpenbutClick();

        string expectedName = FileBoundary.WriteName(expectedBase + DocumentKind.Save.OriginalExtension);
        Assert.Equal(expectedName, fixture.Dialog.LastFileName);
        Assert.Equal(expectedName, fixture.Dialog.SaveFileNameEdit.Text);
        Assert.Equal(expectedName, save.FileName);
    }

    [Fact]
    public void ATypedNameThatIsOnlyAnExtensionDoesNotSave()
    {
        UseLayers();
        using DialogFixture fixture = new();
        StrategicMap map = InstallMap(fixture);
        SaveGameEventLog save = new(null, holder: map);
        SetField(fixture.Dialog, name: "_saveEvent", value: save);
        fixture.Dialog.Mode = 1;
        fixture.Dialog.LastFileName = "kept";
        fixture.Dialog.SaveFileNameEdit.Text = ".asg";
        fixture.Dialog.Window.Visible = true;
        List<string> messages = [];
        LegacyApplication.MessageHandler = messages.Add;

        fixture.Dialog.OpenbutClick();

        Assert.Equal("kept", fixture.Dialog.LastFileName);
        Assert.Equal(".asg", fixture.Dialog.SaveFileNameEdit.Text);
        Assert.Equal("", save.FileName);
        Assert.True(fixture.Dialog.Window.Visible);
        Assert.Contains("letter or digit", Assert.Single(messages), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void ATypedCampaignSaveNameKeepsItsDots()
    {
        UseLayers();
        using DialogFixture fixture = new();
        StrategicMap map = InstallMap(fixture);
        map.SeatedPlayer = null;
        NewCampaign();
        fixture.Dialog.Mode = 1;
        fixture.Dialog.SaveFileNameEdit.Text = "v1.2.acg";

        fixture.Dialog.OpenbutClick();

        Assert.Equal(FileBoundary.WriteName("v1.2.acg"), fixture.Dialog.LastFileName);
    }

    [Theory]
    [InlineData("v1.2.oasg", "v1.2")]
    [InlineData("a.b.c.oasg", "a.b.c")]
    [InlineData("Mountain Clash.hsgn", "Mountain Clash")]
    [InlineData("v1.2.ASG", "v1.2")]
    [InlineData("x.asg.asg", "x.asg")]
    public void AStoredSaveNameLosesExactlyOneLastFileEnding(string stored, string expectedBase)
    {
        UseLayers();
        using DialogFixture fixture = new();
        _ = InstallMap(fixture);
        fixture.Dialog.Mode = 1;
        fixture.Dialog.Directory = RtlHost.Files.CurrentDirectory;
        fixture.Dialog.LastFileName = stored;

        fixture.Dialog.FileDialogShow();

        Assert.Equal(FileBoundary.WriteName(expectedBase + DocumentKind.Save.OriginalExtension), fixture.Dialog.SaveFileNameEdit.Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LoadFromAnotherRememberedDirectoryStillRecognizesReload(bool campaign)
    {
        UseLayers();
        using DialogFixture fixture = new();
        StrategicMap map = InstallMap(fixture);
        PendingPlayerControl control = SetPendingControl(map);
        string chosen;
        if (campaign)
        {
            NewCampaign();
            EngineFixture.Engine.Campaign!.ScenarioStarted = false;
            chosen = WriteCampaign("reload.oacg");
            EngineFixture.Engine.Campaign.FileName = chosen;
        }
        else
        {
            EngineFixture.Engine.CloseCampaign();
            chosen = WriteSave("reload.oasg");
            map.FileName = chosen;
        }

        fixture.Dialog.Mode = 0;
        fixture.Dialog.Directory = @"C:\remembered\";
        fixture.Dialog.SaveFileNameEdit.Text = DelphiPaths.ExtractFileName(chosen);

        fixture.Dialog.OpenbutClick();

        Assert.Equal(ExitGameMode.Reload, control.Mode);
    }

    [Fact]
    public void ARefusedExitReleasesThePreparedMap()
    {
        UseLayers();
        using DialogFixture fixture = new();
        StrategicMap running = InstallMap(fixture);
        PendingPlayerControl control = SetPendingControl(running);
        EngineFixture.Engine.CloseCampaign();
        string chosen = WriteSave("held.oasg");
        fixture.Dialog.Mode = 0;
        fixture.Dialog.SaveFileNameEdit.Text = DelphiPaths.ExtractFileName(chosen);
        fixture.Dialog.OpenbutClick();
        StrategicMap? prepared = GetField<StrategicMap>(fixture.Dialog, name: "_attemptMap");
        Assert.NotNull(prepared);
        int disposals = 0;
        prepared.MapDestroying += (_, _) => disposals++;

        control.Refuse();

        Assert.Equal(1, disposals);
        Assert.Null(GetField<StrategicMap>(fixture.Dialog, name: "_attemptMap"));
        Assert.Same(running, EngineFixture.Engine.StrategicMap);
    }

    [Fact]
    public void DestroyReleasesThePreparedCampaignAndItsStartedMap()
    {
        UseLayers();
        using DialogFixture fixture = new();
        StrategicMap running = InstallMap(fixture);
        _ = SetPendingControl(running);
        NewCampaign();
        EngineFixture.Engine.Campaign!.ScenarioStarted = true;
        fixture.Ui.General.Manager = new WindowManager(fixture.Owner);
        ProgressDialog progress = fixture.Ui.Add(new ProgressDialog(fixture.Ui));
        SetProperty(progress, name: nameof(ProgressDialog.Window), value: new Window(fixture.Owner));
        string chosen = WriteCampaign("held.oacg");
        fixture.Dialog.Mode = 0;
        fixture.Dialog.SaveFileNameEdit.Text = DelphiPaths.ExtractFileName(chosen);
        fixture.Dialog.OpenbutClick();
        WorldMapCampaign? prepared = GetField<WorldMapCampaign>(fixture.Dialog, name: "_attemptCampaign");
        GameMap? started = GetField<GameMap>(fixture.Dialog, name: "_attemptStartedMap");
        Assert.NotNull(prepared);
        Assert.NotNull(started);
        MemoryStream stream = prepared.Stream;
        int disposals = 0;
        started.MapDestroying += (_, _) => disposals++;

        fixture.Destroy();

        Assert.Equal(1, disposals);
        _ = Assert.Throws<ObjectDisposedException>(() => stream.Position);
        Assert.Null(GetField<WorldMapCampaign>(fixture.Dialog, name: "_attemptCampaign"));
        Assert.Null(GetField<GameMap>(fixture.Dialog, name: "_attemptStartedMap"));
    }

    // deviations.md section 116.
    [Theory]
    [InlineData("v1.2", false, "v1.2")]
    [InlineData("v1.2", true, "v1")]
    [InlineData("Mountain Clash.hsgn", false, "Mountain Clash.hsgn")]
    [InlineData("Mountain Clash.hsgn", true, "Mountain Clash")]
    public void SaveNamesFollowTheOriginalBugSwitch(string typed, bool emulate, string expected)
    {
        UseLayers();
        using DialogFixture fixture = new();
        StrategicMap map = InstallMap(fixture);
        SaveGameEventLog save = new(null, holder: map);
        SetField(fixture.Dialog, name: "_saveEvent", value: save);
        fixture.Dialog.Mode = 1;
        fixture.Dialog.SaveFileNameEdit.Text = typed;
        using EmulatedOriginalBugs emulation = new(isOn: emulate);

        fixture.Dialog.OpenbutClick();

        Assert.Equal(FileBoundary.WriteName(expected + DocumentKind.Save.OriginalExtension), fixture.Dialog.LastFileName);
    }

    [Theory]
    [InlineData(false, "v1.2")]
    [InlineData(true, "v1")]
    public void ReopeningAfterASaveEventSuggestsTheWrittenName(bool emulate, string expectedBase)
    {
        UseLayers();
        using DialogFixture fixture = new();
        StrategicMap map = InstallMap(fixture);
        SaveGameEventLog save = new(null, holder: map);
        SetField(fixture.Dialog, name: "_saveEvent", value: save);
        fixture.Dialog.Mode = 1;
        fixture.Dialog.SaveFileNameEdit.Text = "v1.2";
        using EmulatedOriginalBugs emulation = new(isOn: emulate);
        fixture.Dialog.OpenbutClick();

        fixture.Dialog.FileDialogShow();

        Assert.Equal(FileBoundary.WriteName(expectedBase + DocumentKind.Save.OriginalExtension), fixture.Dialog.SaveFileNameEdit.Text);
    }

    [Theory]
    [InlineData("..asg")]
    [InlineData("../evil")]
    [InlineData(" ../evil ")]
    [InlineData(@"..\evil")]
    [InlineData(@"sub\..\evil")]
    [InlineData(@"sub\ .. \evil")]
    [InlineData(@"sub\\evil")]
    [InlineData(@"sub\")]
    [InlineData(@"C:\evil")]
    [InlineData("C:/evil")]
    [InlineData("C:evil")]
    [InlineData("/evil")]
    [InlineData(@"\evil")]
    public void AnUnsafeTypedSaveNameIsRefusedWithAnExplanation(string typed)
    {
        UseLayers();
        using DialogFixture fixture = new();
        StrategicMap map = InstallMap(fixture);
        SaveGameEventLog save = new(null, holder: map);
        SetField(fixture.Dialog, name: "_saveEvent", value: save);
        fixture.Dialog.Mode = 1;
        fixture.Dialog.LastFileName = "kept";
        fixture.Dialog.SaveFileNameEdit.Text = typed;
        fixture.Dialog.Window.Visible = true;
        List<string> messages = [];
        LegacyApplication.MessageHandler = messages.Add;

        fixture.Dialog.OpenbutClick();

        Assert.Equal("kept", fixture.Dialog.LastFileName);
        Assert.Equal(typed, fixture.Dialog.SaveFileNameEdit.Text);
        Assert.Equal("", save.FileName);
        Assert.True(fixture.Dialog.Window.Visible);
        string message = Assert.Single(messages);
        Assert.Contains("letter or digit", message, comparisonType: StringComparison.Ordinal);
        Assert.Contains("shown folder", message, comparisonType: StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(@"sub\name")]
    [InlineData("sub/name")]
    [InlineData("v1..2")]
    [InlineData("a..b")]
    public void AnOriginalSubfolderSaveNameKeepsItsForm(string typed)
    {
        UseLayers();
        using DialogFixture fixture = new();
        StrategicMap map = InstallMap(fixture);
        SaveGameEventLog save = new(null, holder: map);
        SetField(fixture.Dialog, name: "_saveEvent", value: save);
        fixture.Dialog.Mode = 1;
        fixture.Dialog.SaveFileNameEdit.Text = typed;

        fixture.Dialog.OpenbutClick();

        string expectedName = FileBoundary.WriteName(typed + DocumentKind.Save.OriginalExtension);
        Assert.Equal(expectedName, fixture.Dialog.LastFileName);
        Assert.Equal(expectedName, save.FileName);
    }

    [Fact]
    public void APastedRootedPathIsRefusedWithAnExplanation()
    {
        UseLayers();
        using DialogFixture fixture = new();
        StrategicMap map = InstallMap(fixture);
        SaveGameEventLog save = new(null!, holder: map);
        SetField(fixture.Dialog, name: "_saveEvent", value: save);
        fixture.Dialog.Mode = 1;
        fixture.Dialog.LastFileName = "kept";
        fixture.Dialog.Window.Visible = true;
        fixture.Dialog.SaveFileNameEdit.Editable = true;
        fixture.Dialog.SaveFileNameEdit.Valid = true;
        fixture.Dialog.SaveFileNameEdit.Redraw = true;
        fixture.Dialog.SaveFileNameEdit.Font = new ImageLibraryFont(null!);
        fixture.Dialog.SaveFileNameEdit.SetWinWidthWithoutInvalidate(309);
        fixture.Dialog.SaveFileNameEdit.SetWinHeightWithoutInvalidate(20);
        fixture.Dialog.SaveFileNameEdit.FirstChar = 1;
        fixture.Dialog.SaveFileNameEdit.Valid = true;
        SetField(fixture.Dialog.SaveFileNameEdit, name: "_cursorPosition", value: 0);
        IClipboardService previous = RtlHost.Clipboard;
        List<string> messages = [];
        LegacyApplication.MessageHandler = messages.Add;
        try
        {
            RtlHost.Clipboard = new MemoryClipboard { Text = @"C:\evil" };
            ushort key = 'V';
            fixture.Dialog.SaveFileNameEdit.CheckKeyDown(ref key, shift: ShiftStates.Ctrl);
            Assert.Equal(@"C:\evil", fixture.Dialog.SaveFileNameEdit.Text);
            fixture.Dialog.OpenbutClick();
        }
        finally
        {
            RtlHost.Clipboard = previous;
        }

        Assert.Equal("kept", fixture.Dialog.LastFileName);
        Assert.Equal("", save.FileName);
        Assert.True(fixture.Dialog.Window.Visible);
        Assert.Contains("shown folder", Assert.Single(messages), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void FileNamesLoseExactlyOneLastEnding()
    {
        UseLayers();
        using DialogFixture fixture = new();
        StrategicMap map = InstallMap(fixture);
        map.FileName = "Mountain Clash.hsgn";

        string? defaultName = ExitSaveDefaultName(map);

        Assert.Equal("Mountain Clash", defaultName);
    }

    [Fact]
    public void MapTitlesKeepTheirDots()
    {
        UseLayers();
        using DialogFixture fixture = new();
        StrategicMap map = InstallMap(fixture);
        map.FileName = "";
        map.MapName = "v1.2";

        string? defaultName = ExitSaveDefaultName(map);

        Assert.Equal("v1.2", defaultName);
    }

    private string? ExitSaveDefaultName(StrategicMap map)
    {
        NewCampaign();
        EngineFixture.Engine.Campaign!.FileName = "";
        PlayerControl control = new(null) { Holder = map };
        string? defaultName = null;
        map.ExecutingEventLog += (_, args) =>
        {
            if (args.Info.Log is SaveGameEventLog save)
            {
                defaultName = save.DefaultName;
            }
        };
        MessageEventLog yes = new(null!, holder: map);
        _ = yes.Yes();
        control.SaveGameOnExitCallback(yes);
        return defaultName;
    }

    [Fact]
    public void TwinExtensionsNameTheSameFileOnEveryPlatform()
    {
        UseLayers();
        using DialogFixture fixture = new();
        StrategicMap map = InstallMap(fixture);
        PendingPlayerControl control = SetPendingControl(map);
        EngineFixture.Engine.CloseCampaign();
        string chosen = WriteSave("twin.oasg");
        string original = DelphiPaths.ChangeFileExt(chosen, extension: DocumentKind.Save.OriginalExtension);
        File.WriteAllBytes(Path.Combine(_directory, "user", "Save", "twin.asg"), bytes: GameFiles.Write(SaveDocument()));
        map.FileName = original;
        fixture.Dialog.Mode = 0;
        fixture.Dialog.SaveFileNameEdit.Text = DelphiPaths.ExtractFileName(chosen);

        fixture.Dialog.OpenbutClick();

        Assert.Equal(ExitGameMode.Reload, control.Mode);
        _ = original;
    }

    [Fact]
    public void CaseTwinsFollowTheFileSystemAndKeepTheSaveQuestion()
    {
        UseLayers();
        using DialogFixture fixture = new();
        StrategicMap map = InstallMap(fixture);
        QuestionRecordingPlayerControl control = new() { Holder = map };
        typeof(StrategicMap).GetProperty(nameof(StrategicMap.PlayerControl))!.SetValue(map, value: control);
        EngineFixture.Engine.CloseCampaign();
        string chosen = WriteSave("case.oasg");
        string running = WriteSave("Case.oasg");
        map.FileName = running;
        map.SetModified();
        fixture.Dialog.Mode = 0;
        fixture.Dialog.SaveFileNameEdit.Text = DelphiPaths.ExtractFileName(chosen);
        int questions = 0;
        map.ExecutingEventLog += (_, args) =>
        {
            if (args.Info.Log is MessageEventLog)
            {
                questions++;
            }
        };

        fixture.Dialog.OpenbutClick();

        ExitGameMode expectedMode = OperatingSystem.IsWindows() ? ExitGameMode.Reload : ExitGameMode.Load;
        int expectedQuestions = OperatingSystem.IsWindows() ? 0 : 1;
        Assert.Equal(expectedMode, control.Mode);
        Assert.Equal(expectedQuestions, questions);
    }

    [Fact]
    public void FloppyDrivesSkipVolumeLabelQueries()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        MethodInfo? method = typeof(FileDialogWindow).GetMethod("VolumeLabel", bindingAttr: BindingFlags.Static | BindingFlags.NonPublic);
        Assert.NotNull(method);
        Assert.Equal("", method.Invoke(obj: null, parameters: [@"A:\"]));
        Assert.Equal("", method.Invoke(obj: null, parameters: [@"B:\"]));
    }

    [Fact]
    public void FindDrivesIgnoresAnInvalidVolumeRoot()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        UseLayers();
        using DialogFixture fixture = new();
        RtlHost.Files = new VirtualDriveFiles(RtlHost.Files, drive: @"\\");

        Exception? error = Record.Exception(fixture.Dialog.FindDrives);

        Assert.Null(error);
        Assert.Equal(1, fixture.Dialog.DriveComboBox.Items.Count);
    }

    [Fact]
    public void FindDrivesUsesTheVirtualDriveWithoutAVolumeLabelOffWindows()
    {
        UseLayers();
        using DialogFixture fixture = new();

        fixture.Dialog.FindDrives();

        string drive = $"{RtlHost.Files.VirtualDrive}\\";
        string expected = OperatingSystem.IsWindows() ? fixture.Dialog.DriveComboBox.Items[0] : $"({drive})";
        Assert.Equal(expected, fixture.Dialog.DriveComboBox.Items[0]);
        Assert.EndsWith($"({drive})", fixture.Dialog.DriveComboBox.Items[0], comparisonType: StringComparison.Ordinal);
    }

    // deviations.md section 159. The remembered folder still holds the running file. The folder on
    // screen has another file of the same name.
    [Fact]
    public void LoadingTheSameNameFromAnotherFolderAsksToSave()
    {
        UseLayers();
        using DialogFixture fixture = new();
        StrategicMap map = InstallMap(fixture);
        QuestionRecordingPlayerControl control = new() { Holder = map };
        typeof(StrategicMap).GetProperty(nameof(StrategicMap.PlayerControl))!.SetValue(map, value: control);
        EngineFixture.Engine.CloseCampaign();
        string saveDirectory = RtlHost.Files.CurrentDirectory;
        if (saveDirectory.Length == 0 || saveDirectory[^1] != '\\')
        {
            saveDirectory += "\\";
        }

        string running = WriteSave("A.oasg");
        map.FileName = running;
        map.SetModified();
        string oldDirectory = Path.Combine(_directory, "user", "Save", "Old");
        _ = Directory.CreateDirectory(oldDirectory);
        File.WriteAllBytes(Path.Combine(oldDirectory, "A.oasg"), bytes: GameFiles.Write(SaveDocument()));
        Assert.True(RtlHost.Files.SetCurrentDirectory("Old"));
        fixture.Dialog.Directory = saveDirectory;
        fixture.Dialog.Mode = 0;
        fixture.Dialog.SaveFileNameEdit.Text = "A.oasg";
        int questions = 0;
        map.ExecutingEventLog += (_, args) =>
        {
            if (args.Info.Log is MessageEventLog)
            {
                questions++;
            }
        };

        fixture.Dialog.OpenbutClick();

        Assert.Equal(ExitGameMode.Load, control.Mode);
        Assert.Equal(1, questions);
    }

    // deviations.md section 159. A save on exit stores the name the next Open can load.
    [Fact]
    public void ASaveOnExitRemembersANameTheNextOpenCanLoad()
    {
        UseLayers();
        using DialogFixture fixture = new();
        StrategicMap map = InstallMap(fixture);
        SaveGameEventLog save = new(null, holder: map);
        SetField(fixture.Dialog, name: "_saveEvent", value: save);
        fixture.Dialog.Mode = 1;
        fixture.Dialog.SaveFileNameEdit.Text = "exitmail";

        fixture.Dialog.OpenbutClick();

        string remembered = fixture.Dialog.LastFileName;
        string expected = FileBoundary.WriteName("exitmail" + DocumentKind.Save.OriginalExtension);
        Assert.Equal(expected, remembered);
        Assert.Equal(expected, save.FileName);
        Assert.False(string.IsNullOrEmpty(DelphiPaths.ExtractFileExt(remembered)));
        Assert.DoesNotContain("\\", remembered);
        Assert.DoesNotContain("/", remembered);
        File.WriteAllBytes(Path.Combine(_directory, "user", "Save", remembered), bytes: GameFiles.Write(SaveDocument()));
        string bare = DelphiPaths.ChangeFileExt(remembered, extension: "");
        fixture.Dialog.Mode = 0;

        fixture.Dialog.FileDialogShow();

        Assert.Equal(remembered, fixture.Dialog.SaveFileNameEdit.Text);
        Assert.True(RtlHost.Files.FileExists(fixture.Dialog.SaveFileNameEdit.Text));
        Assert.False(RtlHost.Files.FileExists(bare));
    }

    private void UseLayers()
    {
        RtlHost.Files = new LayeredFileSystem(Path.Combine(_directory, "root"), userDirectory: Path.Combine(_directory, "user"));
        Assert.True(RtlHost.Files.SetCurrentDirectory("Save"));
    }

    private void NewCampaign()
    {
        GameEngine engine = EngineFixture.Engine;
        EngineClass campaignClass = EngineClass.Of<WorldMapCampaign>();
        if (!engine.ClassTable.ContainsKey(campaignClass.ClassId))
        {
            engine.RegisterEngineClasses([campaignClass]);
            _registeredCampaign = true;
        }

        engine.NewCampaign(WorldMapCampaign.ClassId);
    }

    private StrategicMap InstallMap(DialogFixture fixture)
    {
        GameEngine engine = EngineFixture.Engine;
        string source = WriteSave("running.oasg");
        GameFileTree? tree = FileBoundary.Open(source, profile: GameProfile.WorldMap);
        Assert.NotNull(tree);
        StrategicMap map = (StrategicMap)engine.CreateEngineObject(tree.ClassId, owner: engine);
        engine.ReadTree(tree, objectValue: map, progress: null, preview: false);
        engine.HexSpriteMap = map;
        EngineFixture.SetMap(map);
        _ = fixture;
        return map;
    }

    private string WriteSave(string name)
    {
        File.WriteAllBytes(Path.Combine(_directory, "user", "Save", name), bytes: GameFiles.Write(SaveDocument()));
        return RtlHost.Files.CurrentDirectory.TrimEnd('\\') + "\\" + name;
    }

    private string WriteCampaign(string name)
    {
        EngineFixture.Engine.SaveCampaign(Path.Combine(_directory, "user", "Save", name));
        return RtlHost.Files.CurrentDirectory.TrimEnd('\\') + "\\" + name;
    }

    private static PendingPlayerControl SetPendingControl(StrategicMap map)
    {
        PendingPlayerControl control = new();
        typeof(StrategicMap).GetProperty(nameof(StrategicMap.PlayerControl))!.SetValue(map, value: control);
        return control;
    }

    private static T? GetField<T>(object target, string name) where T : class
    {
        FieldInfo field = target.GetType().GetField(name, bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"The field {name} is missing.");
        return (T?)field.GetValue(target);
    }

    private static void SetField(object target, string name, object? value)
    {
        FieldInfo field = target.GetType().GetField(name, bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"The field {name} is missing.");
        field.SetValue(target, value);
    }

    private static void SetProperty(object target, string name, object? value)
    {
        PropertyInfo property = target.GetType().GetProperty(name, bindingAttr: BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"The property {name} is missing.");
        property.SetValue(target, value);
    }

    private static JsonObject SaveDocument()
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

    private sealed class VirtualDriveFiles(IFileSystem inner, string drive) : DelegatingFileSystem(inner), IFileSystem
    {
        public new string VirtualDrive => drive;

        string IFileSystem.VirtualDrive => VirtualDrive;
    }

    private sealed class QuestionRecordingPlayerControl : PlayerControl
    {
        internal QuestionRecordingPlayerControl() : base(null)
        {
        }

        internal ExitGameMode? Mode { get; private set; }

        public override void ExitGame(ExitGameMode mode, ExitGameCallBack? done)
        {
            Mode = mode;
            base.ExitGame(mode, done);
        }
    }

    private sealed class PendingPlayerControl : PlayerControl
    {
        private ExitGameCallBack? _done;

        internal PendingPlayerControl() : base(null)
        {
        }

        internal ExitGameMode? Mode { get; private set; }

        public override void ExitGame(ExitGameMode mode, ExitGameCallBack? done)
        {
            Mode = mode;
            _done = done;
        }

        internal void Refuse() => _done?.Invoke(Mode ?? ExitGameMode.Load, Exited: false);
    }

    private sealed class DialogFixture : IDisposable
    {
        private bool _destroyed;

        internal DialogFixture()
        {
            Owner = new Component();
            Ui = new UIContext(EngineFixture.Engine);
            _ = Ui.Add(new General(Ui));
            Dialog = Ui.Add(new FileDialogWindow(Ui));
            DialogControls.Fill(Dialog, Owner);
            typeof(FileDialogWindow).GetProperty(nameof(FileDialogWindow.Window))!.SetValue(Dialog, value: new Window(Owner));
            SetProperty(Dialog, name: "Drives", value: new DelphiStringList());
            SetProperty(Dialog, name: "Directories", value: new DelphiStringList());
            SetProperty(Dialog, name: "Files", value: new DelphiStringList<FileTime>());
            Dialog.Directory = RtlHost.Files.CurrentDirectory;
        }

        internal Component Owner { get; }
        internal UIContext Ui { get; }
        internal FileDialogWindow Dialog { get; }

        internal void Destroy()
        {
            if (_destroyed)
            {
                return;
            }

            _destroyed = true;
            Dialog.FileDialogWindowDestroy();
        }

        public void Dispose()
        {
            Destroy();
            _ = typeof(FileDialogWindow).GetMethod("ReleaseAttempt", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(Dialog, parameters: null);
            Dialog.Dispose();
            Owner.Dispose();
            Ui.Dispose();
        }
    }
}
