using System.Diagnostics.CodeAnalysis;
using Aow.Engine;
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Formats.Tree;
using Aow.Game.Combat;
using Aow.Game.Saves;
using Aow.Game.World.Map;
using Aow.Platform;

namespace Aow.Game.Tests;

// Issue 580. A failed load records the load error, then disposes the partial map. A throw from
// Dispose is logged and does not replace that record. The map slot and the loading flag are cleared.
[Collection("Engine")]
[EngineState]
public sealed class FailedMapLoadTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"open-aow-failed-load-{Guid.NewGuid():N}");
    private readonly IFileSystem _previous = RtlHost.Files;

    public FailedMapLoadTests()
    {
        _ = Directory.CreateDirectory(Path.Combine(_root, "root", "FailedLoad"));
        _ = Directory.CreateDirectory(Path.Combine(_root, "user"));
    }

    // EngineState installs the fixture host before each case. A case installs the layers when it starts.
    private void UseLayers() => RtlHost.Files = new LayeredFileSystem(Path.Combine(_root, "root"), userDirectory: Path.Combine(_root, "user"));

    // The first disposal throws. Later disposals of the same map, including engine cleanup, do not.
    private static void FailOnDispose(GameMap map)
    {
        [SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "MapDestroying passes sender and the event arguments, and this handler only throws.")]
        void Fail(object? sender, EventArgs args)
        {
            map.MapDestroying -= Fail;
            throw new InvalidOperationException("dispose failed");
        }

        map.MapDestroying += Fail;
    }

    public void Dispose()
    {
        Engine.FailMapActivation = null;
        Engine.FailPreviewRead = null;
        RtlHost.Files = _previous;
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void LoadHsmKeepsTheActivationErrorWhenDisposeThrows()
    {
        UseLayers();
        string source = WriteTactical("load.ohsm");
        GameMap? previous = Engine.HexSpriteMap;
        EngineClass[] combat = RegisterCombat();
        Engine.FailMapActivation = map =>
        {
            FailOnDispose(map);
            throw new IOException("activation failed");
        };
        try
        {
            Engine.LoadHsm(source, edit: true, progress: null, profile: GameProfile.TacticalMap);
            Assert.Null(Engine.HexSpriteMap);
            RequireActivationRecord();
        }
        finally
        {
            Engine.FailMapActivation = null;
            if (!ReferenceEquals(Engine.HexSpriteMap, previous))
            {
                Engine.HexSpriteMap?.Dispose();
            }

            Engine.SetHexSpriteMapWithoutCurrentMap(previous);
            Engine.UnregisterEngineClasses(combat);
        }
    }

    [Fact]
    public void LoadHsmMapKeepsTheActivationErrorWhenDisposeThrows()
    {
        UseLayers();
        string source = WriteTactical("combat.ohsm");
        GameMap? previous = Engine.HexSpriteMap;
        EngineClass[] combat = RegisterCombat();
        Engine.FailMapActivation = map =>
        {
            FailOnDispose(map);
            throw new IOException("activation failed");
        };
        try
        {
            GameMap? loaded = Engine.LoadHsmMap(source, edit: true, progress: null, profile: GameProfile.TacticalMap);
            Assert.Null(loaded);
            Assert.Same(previous, Engine.HexSpriteMap);
            RequireActivationRecord();
        }
        finally
        {
            Engine.FailMapActivation = null;
            Engine.UnregisterEngineClasses(combat);
        }
    }

    [Fact]
    public void CreatePreviewHsmKeepsTheReadErrorWhenDisposeThrows()
    {
        UseLayers();
        string source = WriteTactical("preview.ohsm");
        EngineClass[] combat = RegisterCombat();
        Engine.FailPreviewRead = map =>
        {
            FailOnDispose(map);
            throw new IOException("activation failed");
        };
        try
        {
            GameMap? preview = Engine.CreatePreviewHsm(source, profile: GameProfile.TacticalMap);
            Assert.Null(preview);
            RequireActivationRecord();
        }
        finally
        {
            Engine.FailPreviewRead = null;
            Engine.UnregisterEngineClasses(combat);
        }
    }

    [Fact]
    public void ReadDetachedMapKeepsTheActivationErrorWhenDisposeThrows()
    {
        GameEngine engine = Engine;
        GameMap? previous = engine.HexSpriteMap;
        CombatMap parked = new(owner: null, holder: engine);
        engine.SetHexSpriteMapWithoutCurrentMap(parked);
        engine.FailMapActivation = map =>
        {
            FailOnDispose(map);
            throw new IOException("activation failed");
        };
        try
        {
            byte[] bytes = GameFiles.Write(SaveDocument());
            using MemoryStream stream = new(bytes);
            List<DroppedObject> dropped = [];
            GameMap? read = engine.ReadDetachedMap(stream, dropped: dropped, fileName: "parked.oasg");
            Assert.Null(read);
            Assert.Same(parked, engine.HexSpriteMap);
            RequireActivationRecord();
        }
        finally
        {
            engine.FailMapActivation = null;
            engine.SetHexSpriteMapWithoutCurrentMap(previous);
            parked.Dispose();
        }
    }

    private static void RequireActivationRecord()
    {
        string text = FileBoundary.LastFailure?.ToString() ?? "";
        Assert.Contains("activation failed", text);
        Assert.DoesNotContain("dispose failed", text);
        Assert.Equal(HexSpriteEngineStatuses.None, Engine.Status & HexSpriteEngineStatuses.LoadingHsm);
    }

    private string WriteTactical(string leaf)
    {
        string source = Path.Combine(_root, "root", "FailedLoad", leaf);
        using Stream stream = RtlHost.Files.Open(source, mode: FileOpenMode.Create);
        byte[] bytes = GameFiles.Write(TacticalDocument());
        stream.Write(bytes);
        return source;
    }

    private static EngineClass[] RegisterCombat()
    {
        EngineClass[] combat = [.. new[] { EngineClass.Of<CombatMap>(), EngineClass.Of<CombatMapLevel>() }.Where(engineClass => !Engine.ClassTable.ContainsKey(engineClass.ClassId))];
        Engine.RegisterEngineClasses(combat);
        return combat;
    }

    private static GameEngine Engine => EngineFixture.Engine;

    private static JsonObject TacticalDocument()
    {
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
            .Add("$class", new JsonString("CombatMapLevel")).Add("$slot", new JsonInteger(0))
            .Add("Width", new JsonInteger(3)).Add("Height", new JsonInteger(2)).Add("Fields", rows).Add("Children", new JsonArray());
        JsonObject container = new JsonObject()
            .Add("$class", new JsonString("MapContainer")).Add("$slot", new JsonInteger(6))
            .Add("Width", new JsonInteger(3)).Add("Height", new JsonInteger(2)).Add("LevelCount", new JsonInteger(1))
            .Add("Children", new JsonArray().Add(level));
        JsonObject root = new JsonObject()
            .Add("$class", new JsonString("CombatMap")).Add("ViewPixelX", new JsonInteger(12)).Add("ViewPixelY", new JsonInteger(8))
            .Add("Children", new JsonArray().Add(container));
        return new JsonObject()
            .Add("$format", new JsonString(OwnFormat.FormatName)).Add("$version", new JsonInteger(OwnFormat.CurrentVersion)).Add("$kind", new JsonString("map"))
            .Add("$container", new JsonObject().Add("profile", new JsonString("tactical-hsm")).Add("compression", new JsonString("cfs")).Add("level", new JsonInteger(2)))
            .Add("root", root);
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
}
