using Aow.Engine;
using Aow.Formats.Json;
using Aow.Formats.Schema;
using Aow.Formats.Tree;
using Aow.Game.Units;
using Aow.Game.World.Map;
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
        GamePack? saved = null;
        GamePack? loaded = null;
        try
        {
            RtlHost.Files = new LayeredFileSystem(gameRoot, userDirectory: userRoot);
            byte[] oldImage = [1, 2, 3, 4, 5, 6, 7, 8];
            using (Stream stream = RtlHost.Files.Open("UNITRES.PFS", mode: FileOpenMode.Create))
            {
                stream.Write(oldImage);
            }

            EnginePersistableFactory factory = new(EngineFixture.Engine);
            saved = GamePack.Create(null, holder: EngineFixture.Engine);
            _ = new UnitResource(saved.UnitResources) { Level = 1, ObtainValue = 17, Attack = 300 };
            ObjectNode tree = TreeWriter.Write(saved, factory: factory);
            Assert.NotNull(tree.Find("UnitResources"));
            Assert.Equal(oldImage, ReadAll("UNITRES.PFS"));
            JsonObject document = DocumentBackend.Write(tree, classValue: FormatSchema.Current.Get("GamePack"), schema: FormatSchema.Current, engine: "game");
            JsonObject inline = (JsonObject)document["UnitResources"]!;
            _ = Assert.Single(((JsonArray)inline["Children"]!).Items);

            loaded = GamePack.Create(null, holder: EngineFixture.Engine);
            TreeReader.Read(tree, objectValue: loaded, factory);
            UnitResource resource = Assert.IsType<UnitResource>(loaded.UnitResources.GetChild(0));
            Assert.Equal(300, resource.Attack);
            Assert.Equal(17, resource.ObtainValue);
        }
        finally
        {
            loaded?.Dispose();
            saved?.Dispose();
            RtlHost.Files = previous;
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private static byte[] ReadAll(string name)
    {
        using Stream stream = RtlHost.Files.Open(name, mode: FileOpenMode.Read);
        using MemoryStream memory = new();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
