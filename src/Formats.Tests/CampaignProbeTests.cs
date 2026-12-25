using Aow.Formats.Json;
using Aow.Formats.Schema;
using Aow.Formats.Tree;

namespace Aow.Formats.Tests;

public sealed class CampaignProbeTests
{
    [Theory]
    [InlineData(127, true)]
    [InlineData(300, false)]
    public void ACampaignMapStaysATreeAndOnlyItsImageCanBeRefused(int attack, bool hasImage)
    {
        ObjectNode tree = DocumentBackend.Read(CampaignWithResourceAttack(attack), classValue: Schema("Campaign"), schema: FormatSchema.Current, engine: "campaign");
        NestedDocumentNode map = (NestedDocumentNode)tree.Find("Map")!;
        Assert.Equal(("world-hsm", "StrategicMap", null, true), actual: (map.Profile, map.ClassName, map.CompressionLevel, map.Own));

        JsonObject document = DocumentBackend.Write(tree, classValue: Schema("Campaign"), schema: FormatSchema.Current, engine: "campaign");
        JsonObject nestedRoot = (JsonObject)((JsonObject)document["Map"]!)["root"]!;
        JsonObject pack = (JsonObject)nestedRoot["Map"]!;
        JsonObject resource = (JsonObject)((JsonArray)pack["UnitResources"]!).Items[0];
        Assert.Equal(attack, ((JsonInteger)resource["Attack"]!).Value);

        ConversionException? error = Record.Exception(() => OriginalBackend.Write(tree, classValue: Schema("Campaign"), schema: FormatSchema.Current, engine: "campaign")) as ConversionException;
        Assert.Equal(hasImage ? null : Codes.Unrepresentable, error?.Diagnostic.Code);
        ImageProbe probe = OriginalBackend.WriteProbe(tree, classValue: Schema("Campaign"), schema: FormatSchema.Current, engine: "campaign");
        Assert.Equal(error?.Diagnostic.Path, actual: probe.Refusal?.Path);
        Assert.Equal(hasImage, actual: probe.Bytes.Length != 0);
    }

    private static JsonObject CampaignWithResourceAttack(int attack)
    {
        JsonObject resource = new JsonObject().Add("$class", new JsonString("UnitResource")).Add("Attack", new JsonInteger(attack));
        JsonArray resources = new JsonArray().Add(resource);
        JsonObject pack = new JsonObject().Add("$class", new JsonString("GamePack")).Add("UnitResources", resources);
        JsonObject mapRoot = new JsonObject().Add("$class", new JsonString("StrategicMap")).Add("Map", pack);
        JsonObject container = new JsonObject().Add("profile", new JsonString("world-hsm")).Add("compression", new JsonString("none"));
        JsonObject map = new JsonObject().Add("$container", container).Add("root", mapRoot);
        return new JsonObject().Add("Map", map);
    }

    private static SchemaClass Schema(string name) => FormatSchema.Current.Get(name);
}
