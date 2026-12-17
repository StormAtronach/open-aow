using System.Text;
using Aow.Formats.Json;
using Aow.Formats.Original;
using Aow.Formats.Schema;
using Aow.Formats.Tree;

namespace Aow.Formats.Tests;

/// <summary>
/// Lists on the real schema: a bit list as set indices with default-filled tail bits, enum names in a
/// byte list, the groups of a unit index list collection and the map coordinates of a move path.
/// Each shape refuses a malformed value with its path.
/// </summary>
public sealed class ListShapeTests : FormatsTest
{
    // Count 13, default false: bits 0, 2 and 12 set, tail bits 13..15 equal 0.
    private static readonly byte[] s_bits = [0, 13, 0, 0, 0, 0x05, 0x10];

    // Count 13, default true: bits 0, 2 and 12 set, tail bits 13..15 equal 1 (0xE0 | 0x10).
    private static readonly byte[] s_trueBits = [1, 13, 0, 0, 0, 0x05, 0xF0];

    [Fact]
    public void ABitListStoresItsSetIndicesAndDefaultTail()
    {
        JsonValue value = Decode("Player", property: "AIValidAttackPlayers", bytes: s_bits);
        Assert.Equal("""{"default":false,"count":13,"bits":[0,2,12]}""", Compact(value));
        Assert.Equal(s_bits, Encode("Player", property: "AIValidAttackPlayers", value));
        JsonValue trueValue = Decode("Player", property: "AIValidAttackPlayers", bytes: s_trueBits);
        Assert.Equal("""{"default":true,"count":13,"bits":[0,2,12]}""", Compact(trueValue));
        Assert.Equal(s_trueBits, Encode("Player", property: "AIValidAttackPlayers", value: trueValue));
        byte[] odd = [2, 0, 0, 0, 0];
        JsonValue other = Decode("Sign", property: "TextSeen", bytes: odd);
        Assert.Equal("""{"default":2,"count":0,"bits":[]}""", Compact(other));
        Assert.Equal(odd, Encode("Sign", property: "TextSeen", value: other));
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
        Assert.Equal("""{"default":false,"count":13,"bits":[0,2,12]}""", Compact(DocumentBackend.Write(tree, classValue, schema, engine: "game")["VictoryLocations"]!));
        Assert.Equal(image, OriginalBackend.Write(tree, classValue, schema, engine: "game"));
        Assert.Null(((BitListNode)DocumentBackend.Read(DocumentBackend.Write(tree, classValue, schema, engine: "game"), classValue, schema, engine: "game").Find("VictoryLocations")!).ReadPast);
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
    [InlineData("""{"default":false,"count":13,"bits":[0,13]}""", Codes.Range, "root.VictoryLocations.bits[1]")]
    [InlineData("""{"default":false,"count":13,"bits":[2,0]}""", Codes.Range, "root.VictoryLocations.bits[1]")]
    [InlineData("""{"default":false,"count":13,"bits":[2,2]}""", Codes.Duplicate, "root.VictoryLocations.bits[1]")]
    [InlineData("""{"default":false,"count":16,"bits":[],"$reserved":"80"}""", Codes.ReservedMember, "root.VictoryLocations.$reserved")]
    [InlineData("""{"default":false,"count":13,"bits":[],"$reserved":"01"}""", Codes.ReservedMember, "root.VictoryLocations.$reserved")]
    [InlineData("""{"default":false,"count":13,"bits":"0590"}""", Codes.Type, "root.VictoryLocations.bits")]
    [InlineData("""{"default":false,"count":13,"bits":[],"extra":1}""", Codes.UnknownMember, "root.VictoryLocations.extra")]
    public void AMalformedBitListIsRefused(string json, string code, string path)
        => Refused("PlayerStructure", property: "VictoryLocations", json, code, path);

    [Fact]
    public void EnumListsStoreNames()
    {
        byte[] relations = [3, 4, 0, 0, 0, 1, 0, 2, 7];
        JsonValue value = Decode("PlayerDiplomaticRelations", property: "Relations", bytes: relations);
        Assert.Equal("""{"default":"Unknown","items":["War","Peace","Alliance",7]}""", Compact(value));
        Assert.Equal(relations, Encode("PlayerDiplomaticRelations", property: "Relations", value));
        byte[] spheres = [0, 3, 0, 0, 0, 3, 7, 0, 1];
        JsonValue picks = Decode("Leader", property: "Spheres", bytes: spheres);
        Assert.Equal("""{"default":"Cosmos","items":["Earth","Secret","Cosmos"]}""", Compact(picks));
        Assert.Equal(spheres, Encode("Leader", property: "Spheres", value: picks));
    }

    [Fact]
    public void AnUnknownEnumNameIsRefused()
    {
        Refused("PlayerDiplomaticRelations", property: "Relations", json: """{"default":"Unknown","items":["Friendly"]}""", code: Codes.Type, path: "root.Relations.items[0]");
        Refused("Race", property: "DefaultRelations", json: """{"default":"Nobody","items":[]}""", code: Codes.Type, path: "root.DefaultRelations.default");
    }

    [Fact]
    public void ACollectionStoresTrimmedGroups()
    {
        long[] flat = [198, 201, 199, -1, -1, -1, -1, -1, 203, 200, 200, -1, -1, -1, -1, -1, -1, -1, -1];
        byte[] bytes = RunList(-1, items: flat);
        JsonValue value = Decode("StructureResource", property: "Defenders", bytes);
        Assert.Equal("""{"groups":[[198,201,199],[203,200,200],[]],"count":19}""", Compact(value));
        Assert.Equal(bytes, Encode("StructureResource", property: "Defenders", value));
        long[] full = [1, -1, 2, -1, -1, -1, -1, -1, 4, 4, 4, 4, 4, 4, 4, 4];
        JsonValue other = Decode("ExplorationSiteResource", property: "DefenderCollections", bytes: RunList(5, items: full));
        Assert.Equal("""{"default":5,"groups":[[1,-1,2],[4,4,4,4,4,4,4,4]]}""", Compact(other));
        Assert.Equal(RunList(5, items: full), Encode("ExplorationSiteResource", property: "DefenderCollections", value: other));
        Assert.Equal("""{"groups":[]}""", Compact(Decode("StructureResource", property: "Defenders", bytes: RunList(-1, items: []))));
    }

    [Theory]
    [InlineData("""{"groups":[[1,2,3,4,5,6,7,8,9]]}""", Codes.Range, "root.Defenders.groups[0]")]
    [InlineData("""{"groups":[[1],[2]],"count":17}""", Codes.Range, "root.Defenders.count")]
    [InlineData("""{"groups":[[1],[2]],"count":8}""", Codes.Range, "root.Defenders.count")]
    [InlineData("""{"groups":[[1],[1,2,3]],"count":10}""", Codes.Range, "root.Defenders.groups[1]")]
    [InlineData("""{"groups":[["a"]]}""", Codes.Type, "root.Defenders.groups[0][0]")]
    [InlineData("""{"groups":[3]}""", Codes.Type, "root.Defenders.groups[0]")]
    [InlineData("""{"count":0}""", Codes.MissingMember, "root.Defenders")]
    [InlineData("""{"groups":[],"$slot":1}""", Codes.ReservedMember, "root.Defenders.$slot")]
    public void AMalformedCollectionIsRefused(string json, string code, string path)
        => Refused("StructureResource", property: "Defenders", json, code, path);

    [Fact]
    public void AMovePathStoresMapCoordinates()
    {
        byte[] bytes = RunList(0, items: [0x03000201, 0, 0, unchecked((int)0xFF0001FE)]);
        JsonValue value = Decode("MoveTokenEvent", property: "Path", bytes);
        Assert.Equal("""{"default":{},"items":[{"X":1,"Y":2,"Tag":3},{},{},{"X":-2,"Y":1,"Tag":-1}]}""", Compact(value));
        Assert.Equal(bytes, Encode("MoveTokenEvent", property: "Path", value));
        Refused("MoveTokenEvent", property: "Path", json: """{"default":{},"items":[{"Z":1}]}""", code: Codes.UnknownMember, path: "root.Path.items[0].Z");
    }

    [Fact]
    public void AUnitIndexListIsAListWithADefault()
    {
        byte[] bytes = RunList(-1, items: [12, -1, -1, 40]);
        JsonValue value = Decode("RaceResource", property: "UnitIndexes", bytes);
        Assert.Equal("""{"default":-1,"items":[12,-1,-1,40]}""", Compact(value));
        Assert.Equal(bytes, Encode("RaceResource", property: "UnitIndexes", value));
        Assert.Equal("""{"default":"Unknown","items":["Alliance","Unknown"]}""", Compact(Decode("Player", property: "LegacyNewRelations", bytes: [3, 2, 0, 0, 0, 2, 3, 1])));
    }

    private static SchemaProperty Property(string className, string property)
        => FormatSchema.Current.Get(className).PropertyByName(property) ?? throw new InvalidOperationException($"{className} has no {property}.");

    private static JsonValue Decode(string className, string property, byte[] bytes)
    {
        SchemaProperty prop = Property(className, property);
        DecodeContext context = new(bytes, schema: FormatSchema.Current, engine: "game", profile: "world-hsm", file: "lists.json", limits: FormatLimits.Default);
        ValueSite site = new() { Property = prop, Id = prop.Id ?? 0, Path = DocumentNodePath.Root.Member(property), Owner = new JsonObject() };
        return prop.Codec.Decode(context, start: 0, end: bytes.Length, site);
    }

    private static byte[] Encode(string className, string property, JsonValue value)
    {
        SchemaProperty prop = Property(className, property);
        EncodeContext context = new(FormatSchema.Current, engine: "game", profile: "world-hsm", file: "lists.json", limits: FormatLimits.Default);
        ByteBuffer data = new();
        prop.Codec.Encode(context, value, data, site: new ValueSite { Property = prop, Id = prop.Id ?? 0, Path = DocumentNodePath.Root.Member(property), Owner = new JsonObject() });
        return data.ToArray();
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
