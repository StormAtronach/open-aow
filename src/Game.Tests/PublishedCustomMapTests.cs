using System.Globalization;
using System.Text;
using System.Text.Json;
using Aow.Formats;
using Aow.Formats.Tree;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Events;
using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Platform;
using Aow.Rtl.Localize;
using Microsoft.Extensions.Logging;

namespace Aow.Game.Tests;

/// <summary>
/// The sixteen published custom maps of issue 580. A missing repository file fails the test.
/// An engine load also gates on the shipped manifest, because the load opens the installed game.
/// </summary>
public sealed class PublishedCustomMapCatalogTests
{
    [Fact]
    public void TheSixteenMapsArePresentAndAreNotShipped()
    {
        Assert.Equal(16, TestData.PublishedMapNames.Count);
        HashSet<string> shipped = [with(StringComparer.OrdinalIgnoreCase)];
        foreach (string file in ShippedManifest.Files)
        {
            _ = shipped.Add(Path.GetFileName(file));
        }

        string? directory = TestData.MapsDirectory;
        Assert.True(directory is not null, userMessage: TestData.MissingRootMessage);
        string census = Path.Combine(directory, "census.md");
        Assert.True(File.Exists(census), userMessage: "testdata/maps/census.md is absent.");
        string text = File.ReadAllText(census);
        foreach (string name in TestData.PublishedMapNames)
        {
            string path = TestData.RequireMap(name);
            Assert.True(new FileInfo(path).Length > 0, userMessage: $"{name} is empty.");
            Assert.False(shipped.Contains(name), userMessage: $"{name} is a shipped map.");
            Assert.Contains(expectedSubstring: $"### {name}", actualString: text);
        }
    }
}

public sealed class PublishedMapInstallGuard : IDisposable
{
    private readonly InstalledGameGuard? _guard;

    public PublishedMapInstallGuard()
    {
        if (InstalledManifestGate.Missing(InstalledSave.ConfiguredRoot, playedSave: false) is null && InstalledSave.ConfiguredRoot is not null)
        {
            _guard = new InstalledGameGuard(InstalledSave.Root);
        }
    }

    public void Dispose() => _guard?.Verify();
}

/// <summary>
/// Each map loads, its own-format save round trip matches, and every stored level draws.
/// An Uneasy Silence fails both tests on unit resource 64 (issue 595). The failure text names the issue.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class PublishedCustomMapTests : IClassFixture<PublishedMapInstallGuard>
{
    public PublishedCustomMapTests(PublishedMapInstallGuard guard) => _ = guard;

    public static IEnumerable<object[]> Maps()
    {
        foreach (string name in TestData.PublishedMapNames)
        {
            yield return new object[] { name };
        }
    }

    [InstalledManifestTheory]
    [MemberData(nameof(Maps))]
    public void OwnFormatSaveRoundTrips(string mapName)
    {
        using PublishedMapSession session = new(mapName);
        session.RequireRoundTrip();
    }

    [InstalledManifestTheory]
    [MemberData(nameof(Maps))]
    public void StrategicViewDrawsOnEveryLevel(string mapName)
    {
        using ImageMissRecorder recorder = new(keepRepeats: false) { Context = mapName };
        using PublishedMapSession session = new(mapName, images: recorder);
        session.RequireDrawn();
    }
}

/// <summary>
/// One published map in an unattended engine. Writes stay in the temporary user directory.
/// The installed game tree is watched by <see cref="PublishedMapInstallGuard"/>.
/// </summary>
internal sealed class PublishedMapSession : IDisposable
{
    private const int ViewWidth = 480;

    private const int ViewHeight = 360;

    private readonly IFileSystem _savedFiles;

    private readonly string _savedCurrentDirectory;

    private readonly string _savedExeName;

    private readonly string _savedImagePath;

    private readonly string _savedSoundPath;

    private readonly string _savedLocalizationDirectory;

    private readonly StrategicMap? _savedGlobalMap;

    private readonly GamePack? _savedGlobalPack;

    private readonly CombatMap? _savedGlobalCombatMap;

    private readonly StrategicMap? _savedEngineMap;

    private readonly GamePack? _savedEnginePack;

    private readonly CombatMap? _savedEngineCombatMap;

    private readonly bool _wasRandomizeSuppressed;

    private readonly int _savedRandSeed;

    private readonly DirectoryInfo _userDirectory;

    private readonly ImageMissRecorder? _images;

    private readonly ILoggerFactory _surveyLogs;

    private readonly IDisposable _surveyScope;

    private bool _logAttached;

    private bool _disposed;

    internal PublishedMapSession(string mapName, ImageMissRecorder? images = null)
    {
        MapName = mapName;
        _images = images;
        _savedFiles = RtlHost.Files;
        _savedCurrentDirectory = Directory.GetCurrentDirectory();
        _savedExeName = LegacyApplication.Application.ExeName;
        _savedImagePath = ImageLibraries.BaseImageLibraryPath;
        _savedSoundPath = AudioHost.BaseSoundEnginePath;
        _savedLocalizationDirectory = LocalizationRuntime.StartupDirectory;
        _savedGlobalMap = EngineFixture.GlobalMap;
        _savedGlobalPack = EngineFixture.GlobalPack;
        _savedGlobalCombatMap = EngineFixture.GlobalCombatMap;
        _savedEngineMap = EngineFixture.Engine.StrategicMap;
        _savedEnginePack = EngineFixture.Engine.GamePack;
        _savedEngineCombatMap = EngineFixture.Engine.CombatMap;
        _wasRandomizeSuppressed = DelphiRandom.SuppressRandomize;
        _savedRandSeed = DelphiRandom.RandSeed;
        _userDirectory = Directory.CreateTempSubdirectory("openaow-published-");
        _surveyLogs = LoggerFactory.Create(builder => builder.AddProvider(new ContentSurveyWarnings(mapName)));
        _surveyScope = RtlHost.IsolateLoggerFactory(_surveyLogs);
        try
        {
            Open(mapName);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal string MapName { get; }

    internal GameEngine Engine { get; private set; } = null!;

    internal StrategicMap Map { get; private set; } = null!;

    internal void RequireRoundTrip()
    {
        try
        {
            // A map file is day 0. Attach records the opening relations on that day, and a second
            // load of a day-0 save records them again. The round trip is the started game. The
            // reload starts too, so the stored group order is applied before the second save.
            Map.Activate();
            byte[] first = SaveRound(leaf: "round-a.hsm");
            Reload(leaf: "round-a.hsm");
            Map.Activate();
            byte[] second = SaveRound(leaf: "round-b.hsm");
            if (!first.AsSpan().SequenceEqual(second))
            {
                RequireSame(first, second);
            }
        }
        catch (Exception error) when (!NamesMap(error))
        {
            throw new InvalidOperationException($"{MapName} round trip failed: {error.GetType().Name}: {error.Message}", innerException: error);
        }
    }

    // The game that plays on after a save and a load.
    internal void SaveAndReload()
    {
        const string leaf = "resumed.hsm";
        _ = SaveRound(leaf);
        Reload(leaf);
        Map.Activate();
    }

    internal void RequireDrawn()
    {
        MapContainer container = Map.MapContainer ?? throw new InvalidOperationException($"{MapName} has no map container.");
        int levels = container.LevelCount;
        if (levels < 1)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, handler: $"{MapName} has {levels} levels."));
        }

        int maxX = Map.MaxPixelX;
        int maxY = Map.MaxPixelY;
        using DataSurface surface = new(ViewWidth, ViewHeight, pixelFormatId: PixelFormat.Rgb555, palette: null);
        for (int level = 0; level < levels; level++)
        {
            for (int originY = 0; ; originY += ViewHeight)
            {
                for (int originX = 0; ; originX += ViewWidth)
                {
                    DrawTile(surface, level: level, originX: originX, originY: originY);
                    if (originX >= maxX)
                    {
                        break;
                    }
                }

                if (originY >= maxY)
                {
                    break;
                }
            }
        }

        _images?.RequireNone(MapName);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _surveyScope.Dispose();
        _surveyLogs.Dispose();
        if (_logAttached)
        {
            Map.ExecutingEventLog -= OnEvent;
        }

        try
        {
            Engine?.Dispose();
        }
        finally
        {
            try
            {
                Directory.Delete(_userDirectory.FullName, recursive: true);
            }
            finally
            {
                DelphiRandom.SuppressRandomize = _wasRandomizeSuppressed;
                DelphiRandom.RandSeed = _savedRandSeed;
                Directory.SetCurrentDirectory(_savedCurrentDirectory);
                RtlHost.Files = _savedFiles;
                LegacyApplication.Application.ExeName = _savedExeName;
                ImageLibraries.BaseImageLibraryPath = _savedImagePath;
                AudioHost.BaseSoundEnginePath = _savedSoundPath;
                LocalizationRuntime.StartupDirectory = _savedLocalizationDirectory;
                EngineFixture.Engine.StrategicMap = _savedEngineMap;
                StrategicMap.Current = _savedGlobalMap;
                EngineFixture.Engine.GamePack = _savedEnginePack;
                GamePack.Current = _savedGlobalPack;
                EngineFixture.Engine.CombatMap = _savedEngineCombatMap;
                CombatMap.Current = _savedGlobalCombatMap;
            }
        }
    }

    private void Open(string mapName)
    {
        LayeredFileSystem layered = new(InstalledSave.Root, userDirectory: _userDirectory.FullName);
        _ = layered.SetCurrentDirectory(InstalledSave.Root);
        RtlHost.Files = layered;
        LegacyApplication.Application.ExeName = Path.Combine(InstalledSave.Root, "AoW.exe");
        Startup.InitializeAll();
        Engine = Startup.CreateEngine(PlayerInput.Unattended);
        NullSoundSystem.Install();
        CombatClasses.Register(Engine);
        Engine.Registry.SetAutoSave(false);
        Engine.InitializeHexSpriteSet($"{Engine.StartupDirectory}RELEASE\\RELEASE.HSS", progress: null);
        string staged = Stage(mapName);
        List<DroppedObject> dropped = [];
        Engine.LoadHsm(staged, edit: false, progress: null, profile: GameProfile.WorldMap, dropped: dropped);
        RequireLoaded(dropped, loadedPath: staged, firstLoad: true);
        Map = (StrategicMap)Engine.HexSpriteMap!;
        Map.ExecutingEventLog += OnEvent;
        _logAttached = true;
    }

    private string Stage(string mapName)
    {
        string destinationDirectory = Path.Combine(_userDirectory.FullName, "Save");
        _ = Directory.CreateDirectory(destinationDirectory);
        string destination = Path.Combine(destinationDirectory, mapName);
        File.Copy(TestData.RequireMap(mapName), destFileName: destination, overwrite: true);
        return destination;
    }

    private void RequireLoaded(List<DroppedObject> dropped, string loadedPath, bool firstLoad)
    {
        if (PublishedMapUnitGap.IsMap(MapName) && firstLoad)
        {
            PublishedMapUnitGap.RequireOneUnit(dropped);
        }
        else if (dropped.Count > 0)
        {
            DroppedObject drop = dropped[0];
            throw new InvalidOperationException($"{MapName} dropped {drop.ClassName} at {drop.Path}: {drop.Message}");
        }

        if (FileBoundary.LastFailure is { } failure && NamesLoad(failure, loadedPath: loadedPath))
        {
            throw new InvalidOperationException($"{MapName} load failed: {failure}");
        }

        if ((Engine.Status & HexSpriteEngineStatuses.LoadingHsm) != 0)
        {
            throw new InvalidOperationException($"{MapName} is still loading.");
        }

        if (Engine.HexSpriteMap is not StrategicMap map)
        {
            throw new InvalidOperationException($"{MapName} did not load a strategic map: {FileBoundary.LastFailure}");
        }

        // The edge of every level is closed (deviations.md section 148).
        MapValidationReport edges = new(new DelphiStringList());
        for (int level = 0; level < map.MapContainer.LevelCount; level++)
        {
            _ = map.MapContainer.GetMapLevel(level).ValidateMapBeforeChildren(edges);
        }

        if (edges.HasFailed)
        {
            throw new InvalidOperationException($"{MapName} has an open edge: {edges.Messages.Text}");
        }
    }

    private static bool NamesLoad(FileLogRecord failure, string loadedPath)
    {
        string recorded = failure.Path.Replace(oldChar: '\\', newChar: '/');
        string loaded = loadedPath.Replace(oldChar: '\\', newChar: '/');
        return string.Equals(recorded, loaded, comparisonType: StringComparison.OrdinalIgnoreCase);
    }

    private byte[] SaveRound(string leaf)
    {
        string request = Path.Combine(_userDirectory.FullName, leaf);
        string written = FileBoundary.WriteName(request);
        Engine.SaveHsm(written, progress: null, profile: GameProfile.WorldMap);
        return ReadBack(written);
    }

    private void Reload(string leaf)
    {
        if (_logAttached)
        {
            Map.ExecutingEventLog -= OnEvent;
        }

        string request = Path.Combine(_userDirectory.FullName, leaf);
        string written = FileBoundary.WriteName(request);
        Engine.CloseHsm(progress: null);
        List<DroppedObject> dropped = [];
        Engine.LoadHsm(written, edit: false, progress: null, profile: GameProfile.WorldMap, dropped: dropped);
        RequireLoaded(dropped, loadedPath: written, firstLoad: false);
        Map = (StrategicMap)Engine.HexSpriteMap!;
        Map.ExecutingEventLog += OnEvent;
        _logAttached = true;
    }

    private void RequireSame(byte[] first, byte[] second)
    {
        int count = Math.Min(first.Length, val2: second.Length);
        for (int index = 0; index < count; index++)
        {
            if (first[index] != second[index])
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, handler: $"{MapName} own-format saves differ at offset {index}. Lengths are {first.Length} and {second.Length}. FIRST {Slice(first, index: index)} SECOND {Slice(second, index: index)}"));
            }
        }

        throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, handler: $"{MapName} own-format saves differ at offset {count}. Lengths are {first.Length} and {second.Length}."));
    }

    private void DrawTile(DataSurface surface, int level, int originX, int originY)
    {
        _images?.Context = string.Create(CultureInfo.InvariantCulture, handler: $"{MapName} level {level} view {originX},{originY}");
        try
        {
            _ = Map.SetViewPort(originX, pixelY: originY, mapLevel: level, width: ViewWidth, height: ViewHeight);
            Map.UpdateStaticScene();
            Map.UpdateDynamicScene();
            LockedSurface locked = default;
            GraphicsResult result = surface.Lock(ref locked);
            if (result != GraphicsResult.Ok)
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, handler: $"Lock returned {result}."));
            }

            try
            {
                Map.DrawStaticScene(in locked);
                Map.DrawDynamicScene(ref locked);
            }
            finally
            {
                _ = surface.Unlock();
            }
        }
        catch (Exception error) when (!NamesMap(error))
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, handler: $"{MapName} level {level} view {originX},{originY}: {error.GetType().Name}: {error.Message}"), innerException: error);
        }
    }

    private void OnEvent(object? sender, ExecuteEventLogEventArgs e)
    {
        if (e.Info.Log is MessageEventLog message)
        {
            _ = message.Ok();
        }

        e.Info.Done?.Invoke(e.Info.Log);
    }

    private bool NamesMap(Exception error)
        => error is InvalidOperationException && error.Message.StartsWith(MapName, comparisonType: StringComparison.Ordinal);

    private static string Slice(byte[] document, int index)
    {
        int start = Math.Max(0, val2: index - 90);
        int end = Math.Min(document.Length, val2: index + 140);
        string text = Encoding.UTF8.GetString(document, index: start, count: end - start);
        return text.Replace(oldValue: "\r", newValue: "", comparisonType: StringComparison.Ordinal).Replace(oldValue: "\n", newValue: " ", comparisonType: StringComparison.Ordinal);
    }

    private static byte[] ReadBack(string file)
    {
        using Stream stream = RtlHost.Files.Open(file, mode: FileOpenMode.Read | FileOpenMode.ShareDenyWrite);
        using MemoryStream memory = new();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}

/// <summary>
/// An Uneasy Silence stores unit resource 64. The shipped unit set has no such resource,
/// so the first load drops that one unit and the tests go on (issue 595). A reload of the
/// saved document has no such unit. Any other drop still fails.
/// </summary>
internal static class PublishedMapUnitGap
{
    internal const string MapFile = "An Uneasy Silence.hsm";

    internal const string UnitPath = "root.Children[6].Children[0].Fields[71][44].HexSpriteList[3].Army.Children[3]";

    internal static bool IsMap(string mapName) => string.Equals(mapName, MapFile, comparisonType: StringComparison.Ordinal);

    internal static void RequireOneUnit(IReadOnlyList<DroppedObject> dropped)
    {
        if (dropped.Count != 1 || !IsTheUnit(dropped[0]))
        {
            string found = dropped.Count == 0
                ? "nothing"
                : string.Join(separator: " | ", values: dropped.Select(drop => $"{drop.ClassName} at {drop.Path}: {drop.Message}"));
            throw new InvalidOperationException($"An Uneasy Silence dropped {found}. The load accepts exactly one unit resource 64 (issue 595).");
        }
    }

    internal static void RequirePlayRecord(List<string> problems, string mapName, JsonElement dropped)
    {
        if (dropped.ValueKind != JsonValueKind.Array || dropped.GetArrayLength() != 1)
        {
            problems.Add($"{mapName} dropped_objects must hold exactly one unit (issue 595).");
            return;
        }

        JsonElement row = dropped[0];
        string className = Text(row, property: "class");
        string path = Text(row, property: "path");
        string message = Text(row, property: "message");
        if (!string.Equals(className, "Unit", comparisonType: StringComparison.Ordinal)
            || !string.Equals(path, UnitPath, comparisonType: StringComparison.Ordinal)
            || !message.Contains("unit resource missing (64)", comparisonType: StringComparison.Ordinal))
        {
            problems.Add($"{mapName} dropped_objects holds {className} at {path}: {message}. The play accepts exactly one unit resource 64 (issue 595).");
        }
    }

    private static bool IsTheUnit(DroppedObject drop)
        => string.Equals(drop.ClassName, "Unit", comparisonType: StringComparison.Ordinal)
        && string.Equals(drop.Path, UnitPath, comparisonType: StringComparison.Ordinal)
        && drop.Message.Contains("unit resource missing (64)", comparisonType: StringComparison.Ordinal);

    private static string Text(JsonElement row, string property)
        => row.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
}
