using Aow.Formats;
using Aow.Formats.Json;
using Aow.Formats.Tree;

namespace Aow.Game.Tests;

/// <summary>Maps in the form that a campaign holds.</summary>
internal static class NestedMaps
{
    public static NestedDocumentNode FromDocument(JsonObject document)
    {
        GameFileResult prepared = GameBoundary.PrepareLoad(GameFiles.Write(document), fileName: null, use: GameProfile.WorldMap, validators: []);
        Assert.True(prepared.Succeeded, userMessage: prepared.Report.Error?.ToString());
        GameFileTree tree = GameBoundary.ReadTree(prepared, use: GameProfile.WorldMap);
        return GameBoundary.NestMap(tree.Root, className: tree.ClassName);
    }

    /// <summary>A map of a class that the schema does not name. No campaign file can hold it.</summary>
    public static NestedDocumentNode Unknown() => GameBoundary.NestMap(new ObjectNode(className: null, slot: null), className: "NoSuchMap");
}
