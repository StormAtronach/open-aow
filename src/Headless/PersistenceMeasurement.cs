using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aow.Engine;
using Aow.Formats;
using Aow.Formats.Tree;
using Aow.Game;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.UI.Dialogs;
using Aow.Rtl;
using Microsoft.Extensions.Logging;

namespace Aow.Headless;

/// <summary>
/// The load and save measurement of the pacing layer (own-formats.md 9.3): one file per process,
/// through the game's own routines and the file boundary. The original load reads the file, the
/// save writes its own document to the run directory, and the own load reads that document back.
/// The peak is the process's peak working set. A world map or save loads with LoadHSM, a scenario
/// set with LoadHSS, and a campaign with LoadCampaign and its map with LoadHSM, which SaveCampaign
/// embeds.
/// </summary>
internal static class PersistenceMeasurement
{
    public static int Run(string root, string kind, string file, string? map, string output, ILoggerFactory? loggerFactory = null)
    {
        _ = Directory.CreateDirectory(output);
        HeadlessHost host = new(root, output, settings: null, input: Path.GetFullPath(file), loggerFactory: loggerFactory);
        RtlHost.InstallHost(host);
        Startup.InitializeAll();
        GameEngine engine = Startup.CreateEngine(PlayerInput.Unattended);
        NullSoundSystem.Install();
        CombatClasses.Register(engine);
        // The world map screen registers the campaign classes when it starts (WorldMap.RegisterWorldMapCampaign).
        if (kind == "campaign")
        {
            engine.RegisterEngineClasses([EngineClass.Of<CampaignScenarioPage>(), EngineClass.Of<WorldMapCampaignScenario>(), EngineClass.Of<WorldMapCampaign>()]);
        }

        string extension = kind switch
        {
            "map" => DocumentKind.Save.OwnExtension,
            "set" => DocumentKind.ScenarioSet.OwnExtension,
            "campaign" => DocumentKind.CampaignSave.OwnExtension,
            _ => throw new ArgumentException("--measure-persistence takes map, set or campaign"),
        };
        // A scenario set stores the game set files beside it, and its load reads the CRC of the
        // RELEASE.HSS beside it, so its own document is that name in the run's Release folder.
        string saved = kind == "set"
            ? Path.Combine(host.GameRoot, "Release", $"Release{extension}")
            : Path.Combine(host.GameRoot, "Save", $"measure{extension}");
        // Each load phase keeps its own dropped-child list. A scenario set load has no list,
        // so its record leaves the field out.
        List<DroppedObject> originalDropped = [];
        List<DroppedObject> ownDropped = [];
        Stopwatch watch = Stopwatch.StartNew();
        switch (kind)
        {
            case "map":
                engine.LoadHsm(Path.GetFullPath(file), edit: false, progress: null, profile: GameProfile.WorldMap, dropped: originalDropped);
                Require(engine.HexSpriteMap is not null, step: "original load");
                break;
            case "set":
                engine.LoadHss(Path.GetFullPath(file), edit: false, progress: null, profile: GameProfile.ScenarioSet);
                break;
            default:
                engine.LoadCampaign(Path.GetFullPath(file), dropped: originalDropped);
                Require(engine.Campaign is not null, step: "original campaign");
                engine.LoadHsm(Path.GetFullPath(map ?? throw new ArgumentException("a campaign needs --map")), edit: false, progress: null, profile: GameProfile.WorldMap, dropped: originalDropped);
                Require(engine.Campaign is not null && engine.HexSpriteMap is not null, step: "original load");
                break;
        }
        double originalLoad = watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        switch (kind)
        {
            case "map":
                engine.SaveHsm(saved, progress: null, profile: GameProfile.WorldMap);
                break;
            case "set":
                engine.SaveHss(saved, progress: null, profile: GameProfile.ScenarioSet);
                break;
            default:
                engine.SaveCampaign(saved);
                break;
        }
        double save = watch.Elapsed.TotalMilliseconds;
        engine.CloseHsm(null);
        watch.Restart();
        switch (kind)
        {
            case "map":
                engine.LoadHsm(saved, edit: false, progress: null, profile: GameProfile.WorldMap, dropped: ownDropped);
                Require(engine.HexSpriteMap is not null, step: "own load");
                break;
            case "set":
                engine.LoadHss(saved, edit: false, progress: null, profile: GameProfile.ScenarioSet);
                break;
            default:
                WorldMapCampaign? installedCampaign = engine.Campaign;
                engine.LoadCampaign(saved, dropped: ownDropped);
                Require(engine.Campaign is { } loadedCampaign && !ReferenceEquals(loadedCampaign, installedCampaign), step: "own campaign");
                engine.LoadCampaignMap(null, dropped: ownDropped);
                Require(engine.Campaign is not null && engine.HexSpriteMap is not null, step: "own load");
                break;
        }
        double ownLoad = watch.Elapsed.TotalMilliseconds;
        using Process process = Process.GetCurrentProcess();
        process.Refresh();
        double peak = process.PeakWorkingSet64 / 1048576.0;
        long original = new FileInfo(Path.GetFullPath(file)).Length;
        long own = host.Files.FileExists(saved) ? ReadLength(host, path: saved) : 0;
        string name = Path.GetFileName(file);
        JsonObject record = new()
        {
            ["file"] = name,
            ["kind"] = kind,
            ["original_bytes"] = original,
            ["own_bytes"] = own,
            ["original_load_ms"] = originalLoad,
            ["save_ms"] = save,
            ["own_load_ms"] = ownLoad,
            ["peak_mib"] = peak,
        };
        if (kind is "map" or "campaign")
        {
            record["dropped_objects"] = JsonSerializer.SerializeToNode(new
            {
                original = DroppedObjects.Record(originalDropped),
                own = DroppedObjects.Record(ownDropped),
            });
        }

        File.WriteAllText(Path.Combine(output, "persistence.json"), contents: record.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
        HostLog.Information(RtlHost.LoggerFactory.CreateLogger("OpenAoW.Headless.Persistence"), text: $"persistence {name}: original load {originalLoad:F0} ms, save {save:F0} ms, own load {ownLoad:F0} ms, peak {peak:F1} MiB, {original} original bytes, {own} own bytes");
        return 0;
    }

    private static long ReadLength(HeadlessHost host, string path)
    {
        using Stream stream = host.Files.Open(path, mode: FileOpenMode.Read | FileOpenMode.ShareDenyWrite);
        return stream.Length;
    }

    private static void Require(bool condition, string step)
    {
        if (!condition)
        {
            throw new InvalidDataException($"{step} failed{(FileBoundary.LastFailure is { } refused ? $": {refused}" : "")}");
        }
    }
}
