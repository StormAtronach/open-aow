using Aow.Formats.Json;
using Aow.Formats.Original;
using Aow.Formats.Schema;
using Aow.Formats.Tree;

namespace Aow.Formats.Tests;

// Issue 343. Version 11 stores ten port-only members. A lossy export drops a member whose
// projection is drop. Strict export still refuses it. PrisonersArmy.Items has no projection, so
// a lossy export still refuses it.
public sealed class PortProjectionTests : FormatsTest
{
    private static FormatSchema Schema => FormatSchema.Current;

    [Fact]
    public void TheSchemaLeavesNoPortIdReserved()
    {
        using Stream stream = typeof(FormatSchema).Assembly.GetManifestResourceStream("Aow.Formats.schema.json")!;
        using MemoryStream memory = new();
        stream.CopyTo(memory);
        JsonObject root = (JsonObject)JsonReader.Parse(memory.ToArray());
        JsonArray reserved = (JsonArray)root["reservedPortIds"]!;
        Assert.Empty(reserved.Items);
    }

    [Fact]
    public void TheOrderMembersDropAndThePrisonersListDoesNot()
    {
        AssertDrop("AIGroup", member: "Status", id: 1_073_741_825);
        AssertDrop("AIGroup", member: "UnitOrder", id: 1_073_741_828, documentValue: EmptyOrder());
        AssertDrop("HeroControl", member: "HeroOrder", id: 1_073_741_826, documentValue: EmptyOrder());
        AssertDrop("Player", member: "StructureOrder", id: 1_073_741_827, documentValue: EmptyOrder());
        AssertDrop("Player", member: "HeroesOrder", id: 1_073_741_829, documentValue: EmptyOrder());
        AssertDrop("Player", member: "GroupOrder", id: 1_073_741_832, documentValue: EmptyOrder());
        AssertDrop("Player", member: "ArmyOrder", id: 1_073_741_833, documentValue: EmptyOrder());
        AssertDrop("PlayerMagicControl", member: "EnchantmentOrder", id: 1_073_741_830, documentValue: EmptyOrder());
        AssertDrop("UnitControl", member: "UnitOrder", id: 1_073_741_831, documentValue: EmptyOrder());
        JsonObject prisoners = new JsonObject().Add("Items", new JsonObject());
        List<string> losses = [];
        EncodeContext lossy = Lossy(losses);
        ConversionException error = Assert.Throws<ConversionException>(() => Export(lossy, document: prisoners, className: "PrisonersArmy"));
        Assert.Contains("PrisonersArmy.Items", error.Diagnostic.Message);
        Assert.Empty(losses);
    }

    [Fact]
    public void TheArmyRelationDrops()
        => AssertDrop("Army", member: "IndependentRelation", id: 1_073_741_834, documentValue: new JsonInteger(6), imageValue: new IntegerNode(width: 4, signed: true, value: 6));

    [Fact]
    public void TheTriggersOfAnArmyInfoLogDrop()
        => AssertDrop("ArmyInfoEventLog", member: "Triggers", id: 1_073_741_835, imageValue: new SetNode(typeName: "ExecuteTrigger", width: 1, mask: 2));

    private static void AssertDrop(string className, string member, int id, JsonValue? documentValue = null, TreeValue? imageValue = null)
    {
        SchemaProperty property = Schema.Get(className).PropertyByName(member)!;
        Assert.Equal(id, property.Id);
        Assert.Equal("drop", property.Projection);
        JsonObject document = new JsonObject().Add(member, documentValue ?? new JsonArray());
        ConversionException refused = Assert.Throws<ConversionException>(() => Export(Strict(), document, className));
        Assert.Contains($"{className}.{member}", refused.Diagnostic.Message);
        List<string> losses = [];
        Export(Lossy(losses), document, className);
        Assert.Contains($"{className}.{member}", collection: losses);
        ObjectNode node = new(null, slot: null);
        node.Add(member, imageValue ?? new SetNode(typeName: "AIGroupStatusElement", width: 1, mask: 0));
        ConversionException image = Assert.Throws<ConversionException>(() => OriginalBackend.Write(node, classValue: Schema.Get(className), schema: Schema, engine: "game"));
        Assert.Contains($"{className}.{member}", image.Diagnostic.Message);
        List<string> imageLosses = [];
        ByteBuffer output = new();
        ImageTree.WriteBody(node, classValue: Schema.Get(className), context: Lossy(imageLosses), data: output, path: DocumentNodePath.Root, allowIdentity: false);
        Assert.Contains($"{className}.{member}", collection: imageLosses);
    }

    // The document to the image, as an export does it.
    private static void Export(EncodeContext context, JsonObject document, string className)
    {
        SchemaClass classValue = Schema.Get(className);
        ObjectNode node = DocumentBackend.Read(document, classValue, Schema, engine: "game");
        ImageTree.WriteBody(node, classValue, context, data: new ByteBuffer(), path: DocumentNodePath.Root, allowIdentity: false);
    }

    private static JsonObject EmptyOrder() => new JsonObject().Add("default", new JsonInteger(0)).Add("items", new JsonArray());

    private static EncodeContext Strict()
        => new(Schema, engine: "game", profile: "game", file: null, limits: FormatLimits.Default);

    private static EncodeContext Lossy(List<string> losses)
        => new(Schema, engine: "game", profile: "game", file: null, limits: FormatLimits.Default, allowLossy: true, losses: losses);
}
