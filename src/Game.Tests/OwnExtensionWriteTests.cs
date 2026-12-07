#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
using Aow.Formats;
using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

/// <summary>
/// The game's own writes through the live engine: the autosave and a save beside an original. The
/// engine holds a bare map, which the save's validation refuses after it names the target, so the
/// cases check the target the write takes and that nothing touches the original.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class OwnExtensionWriteTests
{
    private readonly List<FileLogRecord> _log = [];

    private static string Save(string name) => Path.Combine(EngineFixture.Root, "Save", name);

    private void Run(Action<GameEngine, StrategicMap> action)
    {
        _ = Directory.CreateDirectory(Path.Combine(EngineFixture.Root, "Save"));
        GameEngine engine = EngineFixture.Engine;
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        GameMap previousMap = engine.HexSpriteMap;
        Action<FileLogRecord>? previousLog = FileBoundary.Log;
        engine.SetHexSpriteMapWithoutCurrentMap(map);
        EngineFixture.SetMap(map);
        FileBoundary.Log = _log.Add;
        try
        {
            action(engine, map);
        }
        finally
        {
            FileBoundary.Log = previousLog;
            engine.SetHexSpriteMapWithoutCurrentMap(previousMap);
            EngineFixture.SetMap(null);
            foreach (string file in Directory.GetFiles(Path.Combine(EngineFixture.Root, "Save")))
            {
                File.Delete(file);
            }
        }
    }

    [Fact]
    public void TheAutosaveWritesTheOwnExtension() => Run((_, _) =>
    {
        new PlayerControl(null) { Holder = EngineFixture.Engine }.AutoSave();
        FileLogRecord write = Assert.Single(_log);
        Assert.Equal("write", write.Report.Operation);
        Assert.Equal(Save("autosave.oasg"), write.Path.Replace('\\', Path.DirectorySeparatorChar), ignoreCase: true);
        Assert.False(File.Exists(Save("autosave.asg")));
    });

    // A host that replays the original game's scripts (the frame fixtures) writes original names.
    [Fact]
    public void AHostThatWritesOriginalExtensionsKeepsTheOriginalNames() => Run((_, _) =>
    {
        RtlHost.InstallHost(new OriginalNamesHost(EngineFixture.Services));
        try
        {
            Assert.False(RtlHost.WritesOwnExtensions);
            new PlayerControl(null) { Holder = EngineFixture.Engine }.AutoSave();
            Assert.Equal(Save("autosave.asg"), Assert.Single(_log).Path.Replace('\\', Path.DirectorySeparatorChar), ignoreCase: true);
            Assert.Equal(Save("Foo.asg"), FileBoundary.WriteName(Save("Foo.asg")));
            Assert.Equal(".acg", FileBoundary.WriteExtension(DocumentKind.CampaignSave));
        }
        finally
        {
            EngineFixture.InstallServices();
        }
        Assert.True(RtlHost.WritesOwnExtensions);
    });

    private sealed class OriginalNamesHost(IRtlHost inner) : IRtlHost
    {
        public IFileSystem Files => inner.Files;
        public IDialogService Dialogs => inner.Dialogs;
        public IClock Clock => inner.Clock;
        public ISettingsStore Settings => inner.Settings;
        public string ExecutableName => inner.ExecutableName;
        public string GameRoot => inner.GameRoot;
        public Microsoft.Extensions.Logging.ILoggerFactory LoggerFactory => inner.LoggerFactory;
        public bool WritesOwnExtensions => false;
    }

    [Fact]
    public void ASaveBesideAnOriginalLeavesTheOriginalUntouched() => Run((engine, map) =>
    {
        byte[] original = [1, 2, 3];
        File.WriteAllBytes(Save("Foo.asg"), bytes: original);
        _ = Assert.Throws<GameFileErrorException>(() => engine.SaveHsm(FileBoundary.WriteName(Save("Foo.asg")), progress: null, profile: GameProfile.WorldMap));
        FileLogRecord write = Assert.Single(_log);
        Assert.Equal(Save("Foo.oasg"), write.Path, ignoreCase: true);
        Assert.Equal(original, File.ReadAllBytes(Save("Foo.asg")));
    });
}
