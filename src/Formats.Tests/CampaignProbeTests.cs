using Aow.Formats.Json;
using Aow.Formats.Schema;
using Aow.Formats.Tree;

namespace Aow.Formats.Tests;

public sealed class CampaignProbeTests
{
    [Fact]
    public void ANestedListRefusalKeepsOwnJsonWithoutThrowing()
    {
        JsonObject campaign = CampaignWithResourceAttack(300);
        ObjectNode tree = DocumentBackend.Read(campaign, classValue: Schema("Campaign"), schema: FormatSchema.Current, engine: "campaign");
        NestedDocumentNode map = (NestedDocumentNode)tree.Find("Map")!;
        Assert.True(GameFiles.IsJsonCandidate(map.Image));

        JsonObject document = DocumentBackend.Write(tree, classValue: Schema("Campaign"), schema: FormatSchema.Current, engine: "campaign");
        JsonObject nestedRoot = (JsonObject)((JsonObject)document["Map"]!)["root"]!;
        JsonObject pack = (JsonObject)((JsonArray)nestedRoot["Children"]!).Items[0];
        JsonObject resources = (JsonObject)pack["UnitResources"]!;
        JsonObject resource = (JsonObject)((JsonArray)resources["Children"]!).Items[0];
        Assert.Equal(300, ((JsonInteger)resource["Attack"]!).Value);

        ConversionException error = Assert.Throws<ConversionException>(() => OriginalBackend.Write(tree, classValue: Schema("Campaign"), schema: FormatSchema.Current, engine: "campaign"));
        Assert.Equal(Codes.Unrepresentable, error.Diagnostic.Code);
    }

    [Fact]
    public void ARepresentableNestedMapUsesTheProbedImage()
    {
        ObjectNode tree = DocumentBackend.Read(CampaignWithResourceAttack(127), classValue: Schema("Campaign"), schema: FormatSchema.Current, engine: "campaign");
        NestedDocumentNode map = (NestedDocumentNode)tree.Find("Map")!;
        Assert.False(GameFiles.IsJsonCandidate(map.Image));
        Assert.False(GameFiles.IsGzip(map.Image));

        JsonObject document = DocumentBackend.Write(tree, classValue: Schema("Campaign"), schema: FormatSchema.Current, engine: "campaign");
        JsonObject nestedRoot = (JsonObject)((JsonObject)document["Map"]!)["root"]!;
        JsonObject pack = (JsonObject)((JsonArray)nestedRoot["Children"]!).Items[0];
        JsonObject resources = (JsonObject)pack["UnitResources"]!;
        JsonObject resource = (JsonObject)((JsonArray)resources["Children"]!).Items[0];
        Assert.Equal(127, ((JsonInteger)resource["Attack"]!).Value);
    }

    private static JsonObject CampaignWithResourceAttack(int attack)
    {
        JsonObject resource = new JsonObject().Add("$class", new JsonString("UnitResource")).Add("$slot", new JsonInteger(0)).Add("Attack", new JsonInteger(attack));
        JsonObject resources = new JsonObject().Add("Children", new JsonArray().Add(resource));
        JsonObject pack = new JsonObject().Add("$class", new JsonString("GamePack")).Add("$slot", new JsonInteger(0)).Add("UnitResources", resources);
        JsonObject mapRoot = new JsonObject().Add("$class", new JsonString("StrategicMap")).Add("Children", new JsonArray().Add(pack));
        JsonObject container = new JsonObject().Add("profile", new JsonString("world-hsm")).Add("compression", new JsonString("none"));
        JsonObject map = new JsonObject().Add("$container", container).Add("root", mapRoot);
        return new JsonObject().Add("Map", map);
    }

    private static SchemaClass Schema(string name) => FormatSchema.Current.Get(name);
}
