using System.Text;
using Aow.Formats.Json;
using Aow.Formats.Original;
using Aow.Formats.Schema;
using Aow.Formats.Tree;

namespace Aow.Formats.Tests;

/// <summary>
/// Lists on the real schema: a bit list as set indices, enum names in a byte list, the groups of a
/// unit index list collection and the places of a move path, each with the residue of an unusual
/// default or count.
/// Each shape refuses a malformed value with its path.
/// </summary>
public sealed class ListShapeTests : FormatsTest
{
    // The count that the member declares, or the next multiple of 32, is no residue.
    [Theory]
    [InlineData("Player", "AIValidAttackPlayers", new byte[] { 0, 13, 0, 0, 0, 0x05, 0x10 }, "[0,2,12]", """{"count":13}""")]
    [InlineData("Player", "AIValidAttackPlayers", new byte[] { 1, 13, 0, 0, 0, 0x05, 0xF0 }, "[0,2,12]", """{"default":true,"count":13}""")]
    [InlineData("Player", "AIValidAttackPlayers", new byte[] { 0, 32, 0, 0, 0, 0x05, 0x10, 0, 0 }, "[0,2,12]", null)]
    [InlineData("Player", "AIValidAttackPlayers", new byte[] { 0, 32, 0, 0, 0, 0, 0, 0, 0 }, "[]", null)]
    [InlineData("Player", "AIValidAttackPlayers", new byte[] { 0, 0, 0, 0, 0 }, "[]", """{"count":0}""")]
    [InlineData("Sign", "TextSeen", new byte[] { 2, 0, 0, 0, 0 }, "[]", """{"default":2}""")]
    [InlineData("Sign", "TextSeen", new byte[] { 0, 2, 0, 0, 0, 0x02 }, "[1]", """{"count":2}""")]
    [InlineData("Sign", "TextSeen", new byte[] { 0, 32, 0, 0, 0, 0x02, 0, 0, 0 }, "[1]", null)]
    [InlineData("Sign", "TextSeen", new byte[] { 0, 0, 0, 0, 0 }, "[]", null)]
    public void ABitListIsItsSetIndices(string className, string property, byte[] bytes, string document, string? original)
        => RoundTrips(className, property, bytes, document, original);

    // A person adds or removes a bit. The stored count then no longer fits and the usual one holds.
    [Fact]
    public void AResidueCountThatNoLongerFitsIsLeft()
    {
        byte[] bytes = Encode("Sign", property: "TextSeen", value: JsonReader.Parse("[1,40]"), original: JsonReader.Parse("""{"count":2}"""));
        Assert.Equal([0, 64, 0, 0, 0, 0x02, 0, 0, 0, 0, 0x01, 0, 0], bytes);
        byte[] groups = Encode("StructureResource", property: "Defenders", value: JsonReader.Parse("[[1]]"), original: JsonReader.Parse("""{"count":19}"""));
        Assert.Equal(RunList(-1, items: [1, -1, -1, -1, -1, -1, -1, -1]), groups);
    }

    // Issue 396: TBitList.LoadFromStream reads the bit bytes of the count raised to its capacity,
    // so a read from an image puts the bytes stored after a short list on the node, here the
    // production priority after a count of 13, and the end of the image stops the read. The
    // document stores that count and those bits. The game's load keeps this stored count. The
    // raised count is the emulated path (PersistEquivalenceTests, deviations.md). The read past
    // is no stored state.
    [Fact]
    public void AShortBitListReadsThePastBytesOfItsImage()
    {
        FormatSchema schema = FormatSchema.Current;
        SchemaClass classValue = schema.Get("PlayerStructure");
        byte[] image = [2, 6, 0, 7, 7, 0, 13, 0, 0, 0, 0x05, 0x10, 0x09];
        ObjectNode tree = OriginalBackend.Read(image, classValue, schema, engine: "game");
        BitListNode node = (BitListNode)tree.Find("VictoryLocations")!;
        Assert.Equal([0x09], node.ReadPast!.Value.ToArray());
        JsonObject document = DocumentBackend.Write(tree, classValue, schema, engine: "game");
        Assert.Equal("""{"VictoryLocations":[0,2,12],"ProductionPriority":9,"$original":{"VictoryLocations":{"count":13}}}""", Compact(document));
        Assert.Equal(image, OriginalBackend.Write(tree, classValue, schema, engine: "game"));
        Assert.Null(((BitListNode)DocumentBackend.Read(document, classValue, schema, engine: "game").Find("VictoryLocations")!).ReadPast);
        byte[] longer = [.. image, 0xAA, 0xBB, 0xCC];
        Assert.Equal([0x09, 0xAA, 0xBB], ReadPast(longer, count: 2, end: 12));
        Assert.Equal([0x09, 0xAA], ReadPast(longer, count: 13, end: 12));
        Assert.Empty(ReadPast(longer, count: 32, end: 12));
        Assert.Empty(ReadPast(longer, count: 0, end: 12));
        // Count 33 reads the 8 bytes of capacity 64, count 64 fills them, and count 65 reads the
        // 12 bytes of capacity 96, 3 past its 9 stored ones.
        Assert.Equal([0x09, 0xAA, 0xBB], ReadPast(longer, count: 33, end: 12));
        Assert.Empty(ReadPast(longer, count: 64, end: 12));
        Assert.Equal([0x09, 0xAA, 0xBB], ReadPast(longer, count: 65, end: 12));
        // A list that ends the image reads no byte.
        Assert.Empty(ReadPast(longer, count: 2, end: longer.Length));
    }

    // The bytes BitListCodec.ReadPast returns, as an array.
    private static byte[] ReadPast(byte[] data, int count, int end) => BitListCodec.ReadPast(data, count, end).ToArray();

    // The image of a bit list compares the stored state, so an image load and a document load
    // of one list give equal images, whatever each read past the stored bits.
    [Fact]
    public void BitListImageEqualityIgnoresTheReadPast()
    {
        BitListImage fromImage = new(Default: 0, Count: 2, Bits: [0x02], ReadPast: new byte[] { 0x03, 0x00, 0x1F });
        BitListImage fromDocument = new(Default: 0, Count: 2, Bits: [0x02]);
        Assert.Equal(fromImage, fromDocument);
        Assert.Equal(fromImage.GetHashCode(), fromDocument.GetHashCode());
        Assert.NotEqual(fromImage, new BitListImage(Default: 0, Count: 2, Bits: [0x03]));
        Assert.NotEqual(fromImage, new BitListImage(Default: 0, Count: 3, Bits: [0x02]));
    }

    [Fact]
    public void ABitListWithWrongTailBitsIsRefused()
    {
        byte[] falseBadTail = [0, 13, 0, 0, 0, 0x05, 0x90];
        ConversionException falseError = Assert.Throws<ConversionException>(() => Decode("Player", property: "AIValidAttackPlayers", bytes: falseBadTail));
        Assert.Equal(Codes.Range, falseError.Diagnostic.Code);
        Assert.Equal("root.AIValidAttackPlayers.bits", falseError.Diagnostic.Path);

        byte[] trueBadTail = [1, 13, 0, 0, 0, 0x05, 0x10];
        ConversionException trueError = Assert.Throws<ConversionException>(() => Decode("Player", property: "AIValidAttackPlayers", bytes: trueBadTail));
        Assert.Equal(Codes.Range, trueError.Diagnostic.Code);
        Assert.Equal("root.AIValidAttackPlayers.bits", trueError.Diagnostic.Path);
    }

    [Theory]
    [InlineData("[0,-1]", Codes.Range, "root.VictoryLocations[1]")]
    [InlineData("[2,0]", Codes.Range, "root.VictoryLocations[1]")]
    [InlineData("[2,2]", Codes.Duplicate, "root.VictoryLocations[1]")]
    [InlineData("""["0590"]""", Codes.Type, "root.VictoryLocations[0]")]
    [InlineData("""{"default":false,"count":13,"bits":[]}""", Codes.Type, "root.VictoryLocations")]
    public void AMalformedBitListIsRefused(string json, string code, string path)
        => Refused("PlayerStructure", property: "VictoryLocations", json, code, path);

    [Theory]
    [InlineData("PlayerDiplomaticRelations", "Relations", new byte[] { 3, 3, 0, 0, 0, 1, 0, 2 }, """["War","Peace","Alliance"]""", null)]
    [InlineData("PlayerDiplomaticRelations", "Relations", new byte[] { 0, 1, 0, 0, 0, 1 }, """["War"]""", """{"default":"Peace"}""")]
    [InlineData("Leader", "Spheres", new byte[] { 0, 3, 0, 0, 0, 3, 7, 0, 1 }, """["Earth","Secret","Cosmos"]""", null)]
    [InlineData("Player", "LegacyNewRelations", new byte[] { 3, 2, 0, 0, 0, 2, 3, 1 }, """["Alliance","Unknown"]""", null)]
    public void EnumListsStoreNames(string className, string property, byte[] bytes, string document, string? original)
        => RoundTrips(className, property, bytes, document, original);

    [Fact]
    public void AnUnknownEnumNameIsRefused()
        => Refused("PlayerDiplomaticRelations", property: "Relations", json: """["Friendly"]""", code: Codes.Type, path: "root.Relations[0]");

    [Theory]
    [InlineData("StructureResource", "Defenders", -1, new long[] { 198, 201, 199, -1, -1, -1, -1, -1, 203, 200, 200, -1, -1, -1, -1, -1, -1, -1, -1 }, "[[198,201,199],[203,200,200],[]]", """{"count":19}""")]
    [InlineData("ExplorationSiteResource", "DefenderCollections", 5, new long[] { 1, -1, 2, -1, -1, -1, -1, -1, 4, 4, 4, 4, 4, 4, 4, 4 }, "[[1,-1,2],[4,4,4,4,4,4,4,4]]", """{"default":5}""")]
    [InlineData("StructureResource", "Defenders", -1, new long[0], "[]", null)]
    public void ACollectionStoresTrimmedGroups(string className, string property, int defaultValue, long[] items, string document, string? original)
        => RoundTrips(className, property, bytes: RunList(defaultValue, items), document, original);

    [Theory]
    [InlineData("[[1,2,3,4,5,6,7,8,9]]", Codes.Range, "root.Defenders[0]")]
    [InlineData("""[["a"]]""", Codes.Type, "root.Defenders[0][0]")]
    [InlineData("[3]", Codes.Type, "root.Defenders[0]")]
    [InlineData("""{"groups":[]}""", Codes.Type, "root.Defenders")]
    public void AMalformedCollectionIsRefused(string json, string code, string path)
        => Refused("StructureResource", property: "Defenders", json, code, path);

    // The move cost of a step is in the high byte, and a step has its level because no holder gives one.
    [Fact]
    public void AMovePathStoresPlaces()
    {
        RoundTrips("MoveTokenEvent", property: "Path", bytes: RunList(0, items: [0x03000201, 0, unchecked((int)0xFF010102), 0xFF_FFFF]),
            document: """[[1,2,"Surface",3],[0,0,"Surface"],[2,1,"Underground",-1],16777215]""", original: null);
        Refused("MoveTokenEvent", property: "Path", json: """[{"X":1}]""", code: Codes.Type, path: "root.Path[0]");
        Refused("MoveTokenEvent", property: "Path", json: """[[1,2,"Heaven"]]""", code: Codes.Type, path: "root.Path[0][2]");
        Refused("MoveTokenEvent", property: "Path", json: """[[1,256,"Surface"]]""", code: Codes.Range, path: "root.Path[0]");
        Refused("MoveTokenEvent", property: "Path", json: """[[1,2,"Surface",128]]""", code: Codes.Range, path: "root.Path[0]");
    }

    [Theory]
    [InlineData("RaceResource", "UnitIndexes", -1, new long[] { 12, -1, -1, 40 }, "[12,-1,-1,40]", null)]
    [InlineData("RaceResource", "UnitIndexes", 0, new long[] { 12, 0 }, "[12,0]", """{"default":0}""")]
    [InlineData("WorldMapCampaignScenario", "Paths", 0, new long[] { 12, -1, -1, 34 }, "[12,-1,-1,34]", null)]
    [InlineData("WorldMapCampaignScenario", "Paths", -1, new long[] { 12, -1, -1, 34 }, "[12,-1,-1,34]", """{"default":-1}""")]
    [InlineData("WorldMapCampaignScenario", "Paths", -1, new long[0], "[]", null)]
    public void AnUnusualDefaultOfAListIsResidue(string className, string property, int defaultValue, long[] items, string document, string? original)
        => RoundTrips(className, property, bytes: RunList(defaultValue, items), document, original);

    private static void RoundTrips(string className, string property, byte[] bytes, string document, string? original)
    {
        DecodeContext context = new(bytes, schema: FormatSchema.Current, engine: "game", profile: "world-hsm", file: "lists.json", limits: FormatLimits.Default);
        (JsonValue value, JsonValue? stored) = OneValue.DecodeWithResidue(context, property: Property(className, property));
        Assert.Equal(document, Compact(value));
        Assert.Equal(original, stored is null ? null : Compact(stored));
        Assert.Equal(bytes, Encode(className, property, value, original: stored));
    }

    private static SchemaProperty Property(string className, string property)
        => FormatSchema.Current.Get(className).PropertyByName(property) ?? throw new InvalidOperationException($"{className} has no {property}.");

    private static JsonValue Decode(string className, string property, byte[] bytes)
    {
        SchemaProperty prop = Property(className, property);
        DecodeContext context = new(bytes, schema: FormatSchema.Current, engine: "game", profile: "world-hsm", file: "lists.json", limits: FormatLimits.Default);
        return OneValue.Decode(context, property: prop);
    }

    private static byte[] Encode(string className, string property, JsonValue value, JsonValue? original = null)
    {
        SchemaProperty prop = Property(className, property);
        EncodeContext context = new(FormatSchema.Current, engine: "game", profile: "world-hsm", file: "lists.json", limits: FormatLimits.Default);
        return OneValue.Encode(context, property: prop, value, original: original);
    }

    private static void Refused(string className, string property, string json, string code, string path)
    {
        ConversionException error = Assert.Throws<ConversionException>(() => Encode(className, property, value: JsonReader.Parse(json)));
        Assert.Equal(code, error.Diagnostic.Code);
        Assert.Equal(path, error.Diagnostic.Path);
    }

    // The compact writer separates members with a space. None of these values holds text with one.
    private static string Compact(JsonValue value)
    {
        StringBuilder text = new();
        JsonWriter.WriteCompact(text, value);
        return text.ToString().Replace(": ", ":", comparisonType: StringComparison.Ordinal).Replace(", ", ",", comparisonType: StringComparison.Ordinal);
    }

    private static byte[] RunList(int defaultValue, long[] items)
    {
        ByteBuffer data = new();
        data.Int32(defaultValue);
        data.Int32(items.Length);
        int i = 0;
        while (i < items.Length)
        {
            if (items[i] != defaultValue)
            {
                data.Int32((int)items[i++]);
                continue;
            }
            int run = 0;
            while (i < items.Length && items[i] == defaultValue)
            {
                run++;
                i++;
            }
            data.Int32(defaultValue);
            data.Int32(run);
        }
        return data.ToArray();
    }
}
