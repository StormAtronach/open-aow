using Aow.Formats;
using Aow.Formats.Json;
using Aow.Formats.Tree;
using Aow.Game.Saves;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

/// <summary>
/// The move marks of a cell are not in a document (own-formats.md 2.3, levels). A load clears the
/// marks that it reads and sets them again from the objects of the map, so a file cannot change
/// them, and the marks that the format computes are those of the game.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class MoveMarkLoadTests
{
    [PlayedSaveFact]
    public void ALoadSetsTheMarksOfTheObjectsAndIgnoresTheOnesOfTheFile()
    {
        JsonObject document = GameFiles.Import(File.ReadAllBytes(InstalledSave.Save), GameProfile.WorldMap.Profile, kind: "save", fileName: InstalledSave.Save).Document;
        JsonObject container = (JsonObject)((JsonObject)document["root"]!)["Map"]!;
        JsonObject[] levels = [.. ((JsonObject)container["Levels"]!).Members.Select(static level => (JsonObject)level.Value)];
        int width = (int)((JsonInteger)container["Width"]!).Value;
        int height = (int)((JsonInteger)container["Height"]!).Value;
        foreach (JsonObject level in levels)
        {
            _ = level.Remove("$original");
        }

        // The marks that the format computes from the objects of the document.
        ObjectNode map = DocumentBackend.Read(container, classValue: GameFiles.Schema.Get("MapContainer"), GameFiles.Schema, engine: "game");
        int[][] computed = [.. ((ChildListNode)map.Find("Children")!).Children.Select(static level => ((GridNode)level.Find("Fields")!).Fields.Select(Marks).ToArray())];
        Assert.Contains(computed[0], static marks => marks != 0);

        // The file says that every cell has all three marks.
        foreach (JsonObject level in levels)
        {
            JsonArray rows = new();
            for (int y = 0; y < height; y++)
            {
                _ = rows.Add(new JsonString(new string('7', count: width)));
            }

            _ = level.Add("$original", new JsonObject().Add("Fields", new JsonObject().Add("MoveMarks", rows)));
        }

        using InvariantFlowTests.InstalledSession session = new();
        string saved = Path.Combine(InstalledSave.Root, "Save", $"marks{FileBoundary.WriteExtension(DocumentKind.Save)}");
        using (Stream stream = RtlHost.Files.Open(saved, mode: FileOpenMode.Create))
        {
            stream.Write(GameFiles.Write(document));
        }

        session.Engine.LoadHsm(saved, edit: false, progress: null!, profile: GameProfile.WorldMap);
        MapContainer.MapLevelsAccessor loaded = session.Engine.HexSpriteMap!.MapContainer!.MapLevels;
        for (int level = 0; level < levels.Length; level++)
        {
            MapLevel mapLevel = loaded[level];
            Assert.Equal(computed[level], Enumerable.Range(0, count: width * height).Select(i => mapLevel.GetField(i % width, i / width).FieldFlags & MapField.MoveFlags));
        }
    }

    private static int Marks(ObjectNode field) => (int)((field.Find("FieldFlags") as IntegerNode)?.Value ?? 0) & MapField.MoveFlags;
}
