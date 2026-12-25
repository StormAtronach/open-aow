#nullable disable warnings
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Formats.Schema;
using Aow.Formats.Tree;
using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;
using Aow.Game.Saves;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Platform;

namespace Aow.Game.Tests;

/// <summary>
/// The profiles the gate's runs do not save (issue 185, PE-3-g): a tactical map, a scenario set,
/// a hero list and an item list go through the game's own save and load routines, which write
/// and read the tree through the file boundary (own-formats.md 4.2, persistence-tree.md 6). The
/// loaded object writes the image the saved object writes, and a second save writes the same
/// document.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class GamePathRoundTripTests : IDisposable
{
    // The game's saves replace their files through the layered file service, as on a host: the
    // root holds what the test puts there and the user layer what the game writes.
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"open-aow-round-trip-{Guid.NewGuid():N}");
    private readonly IFileSystem _previous = RtlHost.Files;

    public GamePathRoundTripTests()
    {
        _ = Directory.CreateDirectory(Path.Combine(_root, "root", "RoundTrip"));
        _ = Directory.CreateDirectory(Path.Combine(_root, "user"));
    }

    // The engine state of each case installs the fixture's services first, so a case installs the
    // layers when it starts.
    private void UseLayers() => RtlHost.Files = new LayeredFileSystem(Path.Combine(_root, "root"), userDirectory: Path.Combine(_root, "user"));

    public void Dispose()
    {
        RtlHost.Files = _previous;
        Directory.Delete(_root, recursive: true);
    }

    private string Folder => Path.Combine(_root, "root", "RoundTrip");

    private static byte[] ReadBack(string file)
    {
        using Stream stream = RtlHost.Files.Open(file, mode: FileOpenMode.Read | FileOpenMode.ShareDenyWrite);
        using MemoryStream memory = new();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static GameEngine Engine => EngineFixture.Engine;

    [Fact]
    public void AHeroListRoundTripsThroughTheGame()
    {
        UseLayers();
        using HeroLibrary saved = new(null) { Holder = Engine, LibraryName = "Heroes of the test" };
        string file = Path.Combine(Folder, "test.oahl");
        Engine.WriteToFile(file, objectValue: saved, progress: null, profile: GameProfile.HeroList);
        using HeroLibrary loaded = new(null) { Holder = Engine };
        Engine.ReadFromFile(file, objectValue: loaded, progress: null, profile: GameProfile.HeroList);
        Assert.Equal("Heroes of the test", loaded.LibraryName);
        Assert.Equal(Image(saved), Image(loaded));
        SavesTheSameDocumentAgain(file, () => Engine.WriteToFile(file, objectValue: loaded, progress: null, profile: GameProfile.HeroList));
    }

    [Fact]
    public void AnItemListRoundTripsThroughTheGame()
    {
        UseLayers();
        using ItemLibrary saved = new(null) { Holder = Engine, Name = "Items of the test" };
        new Item(null) { Holder = Engine, ItemId = 1, Name = "Sword", Attack = -2, LibraryId = 3 }.SetOwner(saved);
        new Item(null) { Holder = Engine, ItemId = 2, Name = "Shield", LibraryId = 4 }.SetOwner(saved);
        string file = Path.Combine(Folder, "test.oail");
        Engine.WriteToFile(file, objectValue: saved, progress: null, profile: GameProfile.ItemList);
        using ItemLibrary loaded = new(null) { Holder = Engine };
        Engine.ReadFromFile(file, objectValue: loaded, progress: null, profile: GameProfile.ItemList);
        Assert.Equal(2, loaded.Items.Count);
        Assert.Equal(Image(saved), Image(loaded));
        SavesTheSameDocumentAgain(file, () => Engine.WriteToFile(file, objectValue: loaded, progress: null, profile: GameProfile.ItemList));
    }

    // SaveHSS writes the set and the nine game set files beside it, and LoadHSS reads them back
    // through GamePack's tree method. The set is the fixture's, so its state goes back to it.
    [Fact]
    public void AScenarioSetRoundTripsThroughTheGame()
    {
        UseLayers();
        GamePack set = Engine.GamePack;
        byte[] before = Image(set);
        string file = Path.Combine(Folder, "Release.ohss");
        Engine.SaveHss(file, progress: null, profile: GameProfile.ScenarioSet);
        JsonObject document = GameFiles.Read(ReadBack(file)).Document;
        Assert.Equal("scenario-set", ((JsonString)((JsonObject)document["$container"])["profile"]).Value);
        Engine.LoadHss(file, edit: false, progress: null, profile: GameProfile.ScenarioSet);
        Assert.Same(set, Engine.GamePack);
        Assert.Equal(before, Image(set));
        SavesTheSameDocumentAgain(file, () => Engine.SaveHss(file, progress: null, profile: GameProfile.ScenarioSet));
    }

    // The set is written under its new name, and a write that fails keeps the name of the set
    // that is loaded.
    [Fact]
    public void AScenarioSetThatIsNotWrittenKeepsItsName()
    {
        UseLayers();
        string file = Path.Combine(Folder, "Release.ohss");
        Engine.SaveHss(file, progress: null, profile: GameProfile.ScenarioSet);
        string stored = Engine.HssFileName;
        string refused = Path.Combine(Folder, "Refused.ohss");
        RtlHost.Files = new RefusingFiles(RtlHost.Files, refusedName: "Refused.ohss");
        _ = Assert.Throws<GameFileErrorException>(() => Engine.SaveHss(refused, progress: null, profile: GameProfile.ScenarioSet));
        Assert.Equal(stored, Engine.HssFileName);
    }

    private sealed class RefusingFiles(IFileSystem inner, string refusedName) : DelegatingFileSystem(inner)
    {
        public override bool ReplaceFile(string source, string target) => !target.EndsWith(refusedName, comparisonType: StringComparison.OrdinalIgnoreCase) && base.ReplaceFile(source, target: target);

        public override bool RenameFile(string source, string target) => !target.EndsWith(refusedName, comparisonType: StringComparison.OrdinalIgnoreCase) && base.RenameFile(source, target: target);
    }

    // The set a map names takes the candidate in the form of the host root, while the
    // stored set name holds the expanded form of the file system in use. On a layered
    // host on a non-Windows platform the expanded form names the virtual drive, and
    // the raw candidate then missed the stored name, so a tactical map load loaded
    // the whole set again. Since issue 457 the image sequence draws of a reload
    // come from PresentationRandom and move the picture sequence and the frames,
    // and only under the original-bugs emulation do they touch the battle seed.
    // This test counts the file opens of the set, so it pins the reload itself.
    // The candidate takes the stored form, so the set that is loaded stays loaded.
    // This test fails before that fix on Linux.
    [Fact]
    public void InitializeHexSpriteSetWithAHostRootNameLeavesTheLoadedSetAlone()
    {
        UseLayers();
        GamePack set = Engine.GamePack;
        string file = Path.Combine(Folder, "Release.ohss");
        Engine.SaveHss(file, progress: null, profile: GameProfile.ScenarioSet);
        Engine.LoadHss(file, edit: false, progress: null, profile: GameProfile.ScenarioSet);
        string stored = Engine.HssFileName;
        int opens = 0;
        Action<FileLogRecord>? previousLog = FileBoundary.Log;
        FileBoundary.Log = record =>
        {
            if (record.Report.Operation == "open" && record.Path.EndsWith(value: "Release.ohss", comparisonType: StringComparison.OrdinalIgnoreCase))
            {
                opens++;
            }
        };
        try
        {
            Engine.InitializeHexSpriteSet(file, progress: null);
        }
        finally
        {
            FileBoundary.Log = previousLog;
        }

        Assert.Equal(0, opens);
        Assert.Equal(stored, Engine.HssFileName);
        Assert.Same(set, Engine.GamePack);
    }

    // A tactical map of one level, three fields wide and two high, with no hexagon sprite: the
    // fixture links no sprite to a resource. The map editor loads and saves tactical maps, so
    // the map loads for editing, and a map outside a battle activates only there.
    [Fact]
    public void ATacticalMapRoundTripsThroughTheGame()
    {
        UseLayers();
        JsonArray rows = new();
        for (int y = 0; y < 2; y++)
        {
            JsonArray row = new();
            for (int x = 0; x < 3; x++)
            {
                _ = row.Add(new JsonObject().Add("FieldFlags", new JsonInteger((x * 10) + y + 1)));
            }

            _ = rows.Add(row);
        }
        JsonObject level = new JsonObject()
            .Add("$class", new JsonString("CombatMapLevel"))
            .Add("Width", new JsonInteger(3)).Add("Height", new JsonInteger(2)).Add("Fields", rows);
        JsonObject container = new JsonObject()
            .Add("$class", new JsonString("MapContainer"))
            .Add("Width", new JsonInteger(3)).Add("Height", new JsonInteger(2)).Add("LevelCount", new JsonInteger(1))
            .Add("Levels", new JsonArray().Add(level));
        JsonObject root = new JsonObject()
            .Add("$class", new JsonString("CombatMap")).Add("ViewPixelX", new JsonInteger(12)).Add("ViewPixelY", new JsonInteger(8))
            .Add("Map", container);
        byte[] constructed = GameFiles.Write(new JsonObject()
            .Add("$format", new JsonString(OwnFormat.FormatName)).Add("$version", new JsonInteger(OwnFormat.CurrentVersion)).Add("$kind", new JsonString("map"))
            .Add("$container", new JsonObject().Add("profile", new JsonString("tactical-hsm")).Add("compression", new JsonString("cfs")).Add("level", new JsonInteger(2)))
            .Add("root", root));
        string source = Path.Combine(Folder, "constructed.ohsm");
        string file = Path.Combine(Folder, "saved.ohsm");
        using (Stream stream = RtlHost.Files.Open(source, mode: FileOpenMode.Create))
        {
            stream.Write(constructed);
        }
        // The game registers the combat classes when combat starts (CombatClasses.Register).
        EngineClass[] combat = [.. new[] { EngineClass.Of<CombatMap>(), EngineClass.Of<CombatMapLevel>() }.Where(c => !Engine.ClassTable.ContainsKey(c.ClassId))];
        Engine.RegisterEngineClasses(combat);
        GameMap? previous = Engine.HexSpriteMap;
        try
        {
            Engine.LoadHsm(source, edit: true, progress: null, profile: GameProfile.TacticalMap);
            CombatMap loaded = Assert.IsType<CombatMap>(Engine.HexSpriteMap);
            Assert.Same(loaded, Engine.CombatMap);
            Assert.Same(loaded, EngineFixture.Engine.CombatMap);
            Engine.SaveHsm(file, progress: null, profile: GameProfile.TacticalMap);
            Assert.Equal(constructed, ReadBack(file));
            Engine.LoadHsm(file, edit: true, progress: null, profile: GameProfile.TacticalMap);
            SavesTheSameDocumentAgain(file, () => Engine.SaveHsm(file, progress: null, profile: GameProfile.TacticalMap));
        }
        finally
        {
            if (Engine.HexSpriteMap != previous)
            {
                Engine.HexSpriteMap?.Dispose();
            }

            Engine.SetHexSpriteMapWithoutCurrentMap(previous);
            Engine.UnregisterEngineClasses(combat);
        }
    }

    private static void SavesTheSameDocumentAgain(string file, Action save)
    {
        byte[] first = ReadBack(file);
        save();
        Assert.Equal(first, ReadBack(file));
    }

    // The image the storage stream writes, the state the old game path saved.
    private static byte[] Image(EngineObject objectValue)
    {
        EnginePersistableFactory factory = new(Engine);
        ObjectNode root = TreeWriter.Write(objectValue, factory: factory);
        FormatSchema schema = FormatSchema.Current;
        SchemaClass classValue = schema.Get(factory.ClassName(objectValue));
        return OriginalBackend.Write(root, classValue: classValue, schema: schema, engine: GameBoundary.PacketClassTable(classValue));
    }
}
