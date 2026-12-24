using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Formats.Schema;
using Aow.Formats.Tree;
using Aow.Game.Magic.Abilities;
using Aow.Game.Saves;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Terrain;
using Aow.Platform;

namespace Aow.Game.Tests;

[Collection("Engine")]
[EngineState]
public sealed class GamePackDocumentBackingTests
{
    [Fact]
    public void ARefusedResourceWriteKeepsTheOldFileAndLoadsTheInlineResource()
    {
        string root = Path.Combine(Path.GetTempPath(), $"open-aow-k593-{Guid.NewGuid():N}");
        string gameRoot = Path.Combine(root, "game");
        string userRoot = Path.Combine(root, "user");
        _ = Directory.CreateDirectory(gameRoot);
        _ = Directory.CreateDirectory(userRoot);
        IFileSystem previous = RtlHost.Files;
        Action<FileLogRecord>? previousLog = FileBoundary.Log;
        FileLogRecord? previousFailure = FileBoundary.LastFailure;
        List<FileLogRecord> records = [];
        GamePack? saved = null;
        GamePack? loaded = null;
        try
        {
            RtlHost.Files = new LayeredFileSystem(gameRoot, userDirectory: userRoot);
            FileBoundary.Log = records.Add;
            byte[] oldImage = [1, 2, 3, 4, 5, 6, 7, 8];
            using (Stream stream = RtlHost.Files.Open("UNITRES.PFS", mode: FileOpenMode.Create))
            {
                stream.Write(oldImage);
            }

            EnginePersistableFactory factory = new(EngineFixture.Engine);
            saved = GamePack.Create(null, holder: EngineFixture.Engine);
            _ = new UnitResource(saved.UnitResources) { Level = 1, ObtainValue = 17, Attack = 300 };
            FileBoundary.Save("RELEASE.OHSS", profile: GameProfile.ScenarioSet, root: saved, headerName: "TEST");
            Assert.Equal(oldImage, ReadAll("UNITRES.PFS"));
            JsonObject document = GameFiles.Read(ReadAll("RELEASE.OHSS"), fileName: "RELEASE.OHSS").Document;
            JsonObject inline = (JsonObject)((JsonObject)document["root"]!)["UnitResources"]!;
            _ = Assert.Single(((JsonArray)inline["Children"]!).Items);
            FileLogRecord refusal = Assert.Single(records, record => record.Path == "UNITRES.PFS");
            Assert.Equal("300", refusal.Report.Error?.Value);
            Assert.Contains("Attack", refusal.Report.Error?.Path, comparisonType: StringComparison.Ordinal);
            Assert.Same(previousFailure, FileBoundary.LastFailure);

            GameFileTree file = FileBoundary.OpenOrRaise("RELEASE.OHSS", profile: GameProfile.ScenarioSet);
            loaded = GamePack.Create(null, holder: EngineFixture.Engine);
            TreeReader.Read(file.Root, objectValue: loaded, factory);
            UnitResource resource = Assert.IsType<UnitResource>(loaded.UnitResources.GetChild(0));
            Assert.Equal(300, resource.Attack);
            Assert.Equal(17, resource.ObtainValue);
            string setDirectory = DelphiPaths.ExtractFilePath(EngineFixture.Engine.HssFileName);
            string setName = FileBoundary.ReadName($"{setDirectory}RELEASE.HSS");
            int documentCrc = FileBoundary.ImageCrc32(setName, profile: GameProfile.ScenarioSet);
            int expectedCrc = EngineServices.GetCrc32(Bytes.Of(ref documentCrc), size: 4);
            Assert.Equal(expectedCrc, loaded.RetrieveHssCrc());
        }
        finally
        {
            FileBoundary.Log = previousLog;
            loaded?.Dispose();
            saved?.Dispose();
            RtlHost.Files = previous;
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void ARefusedScenarioSetKeepsTheRunningPackAndName()
    {
        GamePack? replacement = null;
        string fileName = Path.Combine(EngineFixture.Root, "bad.ohss");
        try
        {
            replacement = GamePack.Create(null, holder: EngineFixture.Engine);
            GameFileResult saved = GameBoundary.PrepareSave(TreeWriter.Write(replacement, factory: new EnginePersistableFactory(EngineFixture.Engine)),
                className: "GamePack", fileName, use: GameProfile.ScenarioSet, validators: FormatMapping.Validators, headerName: "BAD");
            Assert.True(saved.Succeeded);
            byte[] goodBytes = saved.Bytes!;
            JsonObject document = GameFiles.Read(saved.Bytes!, fileName).Document;
            JsonObject system = (JsonObject)((JsonObject)document["root"]!)["HeroLibraries"]!;
            using HeroLibrary template = new(null) { Holder = EngineFixture.Engine, LibraryName = "BAD" };
            _ = new Hero(template) { Holder = EngineFixture.Engine };
            JsonObject library = DocumentBackend.Write(TreeWriter.Write(template, factory: new EnginePersistableFactory(EngineFixture.Engine)),
                classValue: FormatSchema.Current.Get("HeroLibrary"), schema: FormatSchema.Current, engine: "game");
            if (system.Find("SystemLibrary") is { } inline)
            {
                inline.Value = library;
            }
            else
            {
                _ = system.Add("SystemLibrary", library);
            }
            JsonObject hero = (JsonObject)((JsonArray)library["Children"]!).Items[0];
            if (hero.Find("Player") is { } player)
            {
                player.Value = new JsonInteger(300);
            }
            else
            {
                _ = hero.Add("Player", new JsonInteger(300));
            }
            File.WriteAllBytes(fileName, bytes: GameFiles.Write(document));

            GamePack running = EngineFixture.Engine.GamePack;
            GameFileErrorException error = Assert.Throws<GameFileErrorException>(() => EngineFixture.Engine.LoadHss(fileName, edit: false, progress: null, profile: GameProfile.ScenarioSet));
            Assert.Same(running, EngineFixture.Engine.GamePack);
            Assert.Equal("noname.hss", EngineFixture.Engine.HssFileName);
            Assert.Equal(fileName, error.Record.Path);
            Assert.Contains("Player", error.Record.Report.Error?.Path, comparisonType: StringComparison.Ordinal);
            Assert.Equal("300", error.Record.Report.Error?.Value);

            string goodFile = Path.Combine(EngineFixture.Root, "good.ohss");
            File.WriteAllBytes(goodFile, bytes: goodBytes);
            EngineFixture.Engine.LoadHss(goodFile, edit: false, progress: null, profile: GameProfile.ScenarioSet);
            // The game keeps its own form of the path, with backslashes on every system.
            Assert.Equal(goodFile, EngineFixture.Engine.HssFileName.Replace('\\', Path.DirectorySeparatorChar));
        }
        finally
        {
            replacement?.Dispose();
            if (File.Exists(fileName))
            {
                File.Delete(fileName);
            }
            string goodFile = Path.Combine(EngineFixture.Root, "good.ohss");
            if (File.Exists(goodFile))
            {
                File.Delete(goodFile);
            }
        }
    }

    [Fact]
    public void TwoGoodSetLoadsWriteNoFiles()
    {
        string root = Path.Combine(Path.GetTempPath(), $"open-aow-k665-{Guid.NewGuid():N}");
        string gameRoot = Path.Combine(root, "game");
        string userRoot = Path.Combine(root, "user");
        _ = Directory.CreateDirectory(gameRoot);
        _ = Directory.CreateDirectory(userRoot);
        IFileSystem previous = RtlHost.Files;
        try
        {
            string firstFile = Path.Combine(gameRoot, "first.ohss");
            string secondFile = Path.Combine(gameRoot, "second.ohss");
            File.WriteAllBytes(firstFile, bytes: GoodSet("FIRST"));
            File.WriteAllBytes(secondFile, bytes: GoodSet("SECOND"));
            RtlHost.Files = new LayeredFileSystem(gameRoot, userDirectory: userRoot);
            string[] beforeUser = Inventory(userRoot);
            string[] beforeRelease = Inventory(Path.Combine(gameRoot, "Release"));

            EngineFixture.Engine.LoadHss(firstFile, edit: false, progress: null, profile: GameProfile.ScenarioSet);
            EngineFixture.Engine.LoadHss(secondFile, edit: false, progress: null, profile: GameProfile.ScenarioSet);

            Assert.Equal(beforeUser, Inventory(userRoot));
            Assert.Equal(beforeRelease, Inventory(Path.Combine(gameRoot, "Release")));
        }
        finally
        {
            RtlHost.Files = previous;
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void InlineCombatResourcesLoadThroughTheTacticalClassTable()
    {
        GamePack? saved = null;
        GamePack? loaded = null;
        EngineClass[] enlisted = [.. EngineClass.All.Where(engineClass => engineClass.Type == typeof(CombatImageLibraryTerrainResource))];
        EngineFixture.Engine.RegisterEngineClasses(enlisted);
        try
        {
            EnginePersistableFactory factory = new(EngineFixture.Engine);
            saved = GamePack.Create(null, holder: EngineFixture.Engine);
            _ = new CombatImageLibraryTerrainResource(saved.CombatResources);
            ObjectNode tree = TreeWriter.Write(saved, factory: factory);
            tree.Add("CombatResources", TreeWriter.Write(saved.CombatResources, factory: factory));
            JsonObject document = DocumentBackend.Write(tree, classValue: FormatSchema.Current.Get("GamePack"), schema: FormatSchema.Current, engine: "game");
            JsonArray children = (JsonArray)((JsonObject)document["CombatResources"]!)["Children"]!;
            Assert.Equal("CombatImageLibraryTerrainResource", ((JsonString)((JsonObject)Assert.Single(children.Items))["$class"]!).Value);
            ObjectNode read = DocumentBackend.Read(document, classValue: FormatSchema.Current.Get("GamePack"), schema: FormatSchema.Current, engine: "game");

            loaded = GamePack.Create(null, holder: EngineFixture.Engine);
            TreeReader.Read(read, objectValue: loaded, factory, onError: static (_, out continueLoad) => continueLoad = false);
            _ = Assert.IsType<CombatImageLibraryTerrainResource>(loaded.CombatResources.GetChild(0));
        }
        finally
        {
            loaded?.Dispose();
            saved?.Dispose();
            EngineFixture.Engine.UnregisterEngineClasses(enlisted);
        }
    }

    private static byte[] GoodSet(string name)
    {
        using GamePack pack = GamePack.Create(null, holder: EngineFixture.Engine);
        GameFileResult result = GameBoundary.PrepareSave(TreeWriter.Write(pack, factory: new EnginePersistableFactory(EngineFixture.Engine)),
            className: "GamePack", fileName: $"{name}.ohss", use: GameProfile.ScenarioSet, validators: FormatMapping.Validators, headerName: name);
        Assert.True(result.Succeeded);
        return result.Bytes!;
    }

    private static string[] Inventory(string root)
        => Directory.Exists(root)
            ? [.. Directory.EnumerateFiles(root, searchPattern: "*", searchOption: SearchOption.AllDirectories).Select(file => Path.GetRelativePath(root, path: file).Replace('\\', '/')).Order(StringComparer.Ordinal)]
            : [];

    private static byte[] ReadAll(string name)
    {
        using Stream stream = RtlHost.Files.Open(name, mode: FileOpenMode.Read);
        using MemoryStream memory = new();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
