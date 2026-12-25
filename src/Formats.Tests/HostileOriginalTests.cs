using System.Buffers.Binary;
using System.Text;
using Aow.Formats.Json;
using Aow.Formats.Original;
using Aow.Formats.Schema;
using Aow.Formats.Tree;

namespace Aow.Formats.Tests;

public sealed class HostileOriginalTests : FormatsTest
{
    [Fact]
    public void BitListChecksItemsBeforeExpansion()
    {
        const int count = 10_000;
        byte[] bytes = new byte[5 + ((count + 7) / 8)];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(1, length: 4), value: count);
        bytes.AsSpan(5).Fill(0xFF);
        ConversionException error = Assert.Throws<ConversionException>(() => Decode(
            "Sign", propertyName: "TextSeen", bytes, limits: new FormatLimits { CollectionItems = 1_000 }));
        Assert.Equal(Codes.Limit, error.Diagnostic.Code);
        Assert.Equal("root.TextSeen", error.Diagnostic.Path);
        Assert.Equal("10000", error.Diagnostic.Value);
    }

    [Fact]
    public void BitArrayChecksItemsBeforeExpansionInBothOriginalReaders()
    {
        ByteBuffer image = new();
        image.Byte(2);
        image.Byte(2);
        image.Byte(0);
        image.Byte(3);
        image.Byte(4);
        image.Int32(2_000);
        byte[] bytes = image.ToArray();
        byte[] withBits = [.. bytes, .. new byte[250]];
        withBits.AsSpan(bytes.Length).Fill(0xFF);
        FormatLimits limits = new() { CollectionItems = 1_000 };
        DecodeContext context = new(withBits, schema: FormatSchema.Current, engine: "game", profile: "world-hsm", file: "bits.hsm", limits);
        Assert.Equal(Codes.Limit, Assert.Throws<ConversionException>(() => ObjectImage.Decode(
            context, start: 0, end: withBits.Length, classValue: FormatSchema.Current.Get("CustomAbilityList"), path: DocumentNodePath.Root, target: new JsonObject())).Diagnostic.Code);
        DecodeContext treeContext = new(withBits, schema: FormatSchema.Current, engine: "game", profile: "world-hsm", file: "bits.hsm", limits);
        Assert.Equal(Codes.Limit, Assert.Throws<ConversionException>(() => ImageTree.Read(
            treeContext, start: 0, end: withBits.Length, classValue: FormatSchema.Current.Get("CustomAbilityList"))).Diagnostic.Code);
    }

    [Fact]
    public void TerrainGridChecksCellsBeforeExpansion()
    {
        byte[] bytes = new byte[20_000];
        JsonObject owner = new JsonObject().Add("Width", new JsonInteger(100)).Add("Height", new JsonInteger(100));
        ConversionException error = Assert.Throws<ConversionException>(() => Decode(
            "FloodControl", propertyName: "OriginalTerrain", bytes, limits: new FormatLimits { CollectionItems = 1_000 }, owner));
        Assert.Equal(Codes.Limit, error.Diagnostic.Code);
        Assert.Equal("root.OriginalTerrain", error.Diagnostic.Path);
    }

    [Fact]
    public void OneValueBudgetCoversTheWholeObject()
    {
        const string source = """
            {"version": 12, "classes": [
              {"name": "Holder", "id": 1, "engines": ["game"], "properties": [
                {"name": "First", "id": 1, "codec": "int-list"},
                {"name": "Second", "id": 2, "codec": "int-list"}
              ]}
            ]}
            """;
        FormatSchema schema = FormatSchema.Load(Encoding.UTF8.GetBytes(source), file: "values.json");
        ByteBuffer image = new();
        image.Byte(2);
        image.Byte(1);
        image.Byte(0);
        image.Byte(2);
        image.Byte(16);
        WriteRun(image, count: 600);
        WriteRun(image, count: 600);
        byte[] bytes = image.ToArray();
        DecodeContext context = new(bytes, schema, engine: "game", profile: "game", file: "values.hsm",
            limits: new FormatLimits { CollectionItems = 1_000, DecodedValues = 1_000 });
        ConversionException error = Assert.Throws<ConversionException>(() => ObjectImage.Decode(
            context, start: 0, end: bytes.Length, classValue: schema.Get("Holder"), path: DocumentNodePath.Root, target: new JsonObject()));
        Assert.Equal(Codes.Limit, error.Diagnostic.Code);
        Assert.Equal("root.Second", error.Diagnostic.Path);
    }

    [Fact]
    public void OneByteBudgetIsSharedByNestedContexts()
    {
        DecodeBudget budget = new();
        FormatLimits limits = new() { DecompressedBytes = 100 };
        _ = new DecodeContext(new byte[60], schema: FormatSchema.Current, engine: "game", profile: "world-hsm", file: "outer.hsm", limits, budget: budget);
        ConversionException error = Assert.Throws<ConversionException>(() => new DecodeContext(
            new byte[50], schema: FormatSchema.Current, engine: "game", profile: "world-hsm", file: "nested.hsm", limits, budget: budget));
        Assert.Equal(Codes.Limit, error.Diagnostic.Code);
        Assert.Equal("nested.hsm", error.Diagnostic.File);
    }

    [Theory]
    [InlineData(1_000)]
    [InlineData(100_000)]
    [InlineData(1_000_000)]
    public void LongTablesUseHashBasedDuplicateChecks(int entries)
    {
        byte[] bytes = DynamicTable(entries, duplicateLast: false);
        DecodeContext context = new(bytes, schema: FormatSchema.Current, engine: "game", profile: "world-hsm", file: "long.hsm", limits: FormatLimits.Default);
        ObjectNode node = ImageTree.ReadBody(context, start: 0, end: bytes.Length,
            classValue: FormatSchema.Current.Get("MapField"), path: DocumentNodePath.Root, className: null, slot: null);
        Assert.NotNull(node);
    }

    [Fact]
    public void LongTableStillRefusesADuplicate()
    {
        byte[] bytes = DynamicTable(32, duplicateLast: true);
        DecodeContext context = new(bytes, schema: FormatSchema.Current, engine: "game", profile: "world-hsm", file: "duplicate.hsm", limits: FormatLimits.Default);
        ConversionException error = Assert.Throws<ConversionException>(() => ImageTree.ReadBody(context, start: 0, end: bytes.Length,
            classValue: FormatSchema.Current.Get("MapField"), path: DocumentNodePath.Root, className: null, slot: null));
        Assert.Equal(Codes.Duplicate, error.Diagnostic.Code);
    }

    [Fact]
    public void ChildAtTheEndRefusesTheWholeFileAndTheTree()
    {
        byte[] root = MalformedChildRoot();
        ConversionException import = Assert.Throws<ConversionException>(() => GameFiles.Import(
            Hsm(root), profile: GameProfile.WorldMap.Profile, kind: "map", fileName: "child.hsm"));
        Assert.Equal(Codes.Corrupt, import.Diagnostic.Code);
        Assert.Contains("end of its data", import.Diagnostic.Message, comparisonType: StringComparison.Ordinal);
        ConversionException tree = Assert.Throws<ConversionException>(() => OriginalBackend.Read(
            root, classValue: FormatSchema.Current.Get("StrategicMap"), schema: FormatSchema.Current, engine: "game"));
        Assert.Equal(Codes.Corrupt, tree.Diagnostic.Code);
        GameFileResult prepared = GameBoundary.PrepareLoad(Hsm(root), fileName: "child.hsm", use: GameProfile.WorldMap, validators: []);
        Assert.False(prepared.Succeeded);
        Assert.Equal(Codes.Corrupt, prepared.Report.Error!.Code);
        Assert.Equal("child.hsm", prepared.Report.Error.File);
    }

    [Fact]
    public void AnOriginalChildSlotAboveTheCollectionLimitIsRefused()
    {
        ByteBuffer root = new();
        root.Byte(1);
        root.Byte(1);
        root.Byte(0);
        root.Byte(0x80);
        root.Int32(1);
        root.Int32(150_000_000);
        root.Int32(0);
        root.Int32(FormatSchema.Current.Get("ECustomNode").Id!.Value);
        root.Byte(0);
        ConversionException error = Assert.Throws<ConversionException>(() => OriginalBackend.Read(
            root.ToArray(), classValue: FormatSchema.Current.Get("ECustomNode"), schema: FormatSchema.Current, engine: "game"));
        Assert.Equal(Codes.Limit, error.Diagnostic.Code);
        Assert.Equal("root.Children[0].$slot", error.Diagnostic.Path);
        Assert.Equal("150000000", error.Diagnostic.Value);
    }

    [Fact]
    public void ComparisonGuardsBothChildBoundaryLookups()
    {
        FileProfile profile = GameProfile.WorldMap.Profile;
        byte[] malformed = WithExtension(Hsm(MalformedChildRoot()));
        byte[] malformedExport = Hsm(MalformedChildRoot());
        malformedExport[23] = 2;
        byte[] valid = Hsm(ValidChildRoot());
        OriginalComparisonResult original = GameFiles.CompareG1(malformed, exported: malformedExport,
            profile: profile, document: new JsonObject(), kind: "map");
        Assert.Equal(OriginalMatchKind.Mismatch, original.Kind);
        Assert.Contains("end of its data", original.Detail, comparisonType: StringComparison.Ordinal);
        OriginalComparisonResult exported = GameFiles.CompareG1(valid, exported: malformedExport,
            profile: profile, document: new JsonObject(), kind: "map");
        Assert.Equal(OriginalMatchKind.Mismatch, exported.Kind);
        Assert.Contains("end of its data", exported.Detail, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void UndeclaredEnumsAreRefusedOnlyOnOriginalLoad()
    {
        ConversionException member = Assert.Throws<ConversionException>(() => Decode("Player", propertyName: "Behavior", bytes: [9]));
        Assert.Equal(Codes.Range, member.Diagnostic.Code);
        Assert.Equal("root.Behavior", member.Diagnostic.Path);
        ConversionException list = Assert.Throws<ConversionException>(() => Decode(
            "PlayerDiplomaticRelations", propertyName: "Relations", bytes: [3, 4, 0, 0, 0, 1, 0, 2, 7]));
        Assert.Equal(Codes.Range, list.Diagnostic.Code);
        Assert.Equal("root.Relations.items[3]", list.Diagnostic.Path);
        ConversionException sequence = Assert.Throws<ConversionException>(() => Decode("Ability", propertyName: "ImageSequences", bytes: SequenceWithMode(9)));
        Assert.Equal(Codes.Range, sequence.Diagnostic.Code);
        Assert.Equal("root.ImageSequences[0][0].Mode", sequence.Diagnostic.Path);

        JsonObject document = new JsonObject().Add("Behavior", new JsonInteger(9));
        ObjectNode own = DocumentBackend.Read(document, classValue: FormatSchema.Current.Get("Player"), schema: FormatSchema.Current, engine: "game");
        Assert.Equal(9, ((EnumNode)own.Find("Behavior")!).Value);
    }

    [Fact]
    public void ImageSequenceLayersCountOnceEachAgainstTheValueBudget()
    {
        const int layers = 20;
        ByteBuffer data = new();
        data.Int32(1);
        data.Byte(0);
        for (int i = 0; i < layers; i++)
        {
            data.Int32(0);
            data.Byte(0);
            data.Byte(0);
            data.Byte(0);
            data.Int32(0);
            data.Int32(0);
            data.Int32(0);
            data.Byte(i + 1 < layers ? (byte)1 : (byte)0);
        }

        JsonValue decoded = Decode("Ability", propertyName: "ImageSequences", bytes: data.ToArray(), limits: new FormatLimits { DecodedValues = 100 });
        Assert.NotNull(decoded);
    }

    private static JsonValue Decode(string className, string propertyName, byte[] bytes, FormatLimits? limits = null, JsonObject? owner = null)
    {
        SchemaProperty property = FormatSchema.Current.Get(className).PropertyByName(propertyName)!;
        DecodeContext context = new(bytes, schema: FormatSchema.Current, engine: "game", profile: "world-hsm", file: "hostile.hsm", limits: limits ?? FormatLimits.Default);
        ValueSite site = new() { Property = property, Id = property.Id ?? 0, Path = DocumentNodePath.Root.Member(propertyName), Owner = owner ?? new JsonObject() };
        return property.Codec.Decode(context, start: 0, end: bytes.Length, site: site);
    }

    private static void WriteRun(ByteBuffer output, int count)
    {
        output.Int32(0);
        output.Int32(count);
        output.Int32(0);
        output.Int32(count);
    }

    private static byte[] DynamicTable(int entries, bool duplicateLast)
    {
        byte[] bytes = new byte[5 + (12 * entries)];
        bytes[0] = 0x80;
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(1, length: 4), value: entries);
        for (int i = 0; i < entries; i++)
        {
            int id = duplicateLast && i == entries - 1 ? 50 : 50 + i;
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(5 + (8 * i), length: 4), value: id);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(9 + (8 * i), length: 4), value: 4 * i);
        }
        return bytes;
    }

    private static byte[] MalformedChildRoot() => [1, 1, 0, 1, 0, 0];

    private static byte[] ValidChildRoot()
    {
        int playerId = FormatSchema.Current.Get("Player").Id!.Value;
        ByteBuffer root = new();
        root.Byte(1);
        root.Byte(1);
        root.Byte(0);
        root.Byte(1);
        root.Byte(0);
        root.Byte(0);
        root.Int32(playerId);
        root.Byte(0);
        return root.ToArray();
    }

    private static byte[] Hsm(byte[] root)
    {
        ByteBuffer file = new();
        file.Int32(16);
        file.Bytes(HsmProfile.Magic);
        file.Int32(0);
        file.Int32(FormatSchema.Current.Get("StrategicMap").Id!.Value);
        file.Bytes([1, 0, 0]);
        file.Bytes(root);
        return file.ToArray();
    }

    private static byte[] WithExtension(byte[] file)
    {
        byte[] extended = new byte[file.Length + 4];
        file.AsSpan(0, length: 16).CopyTo(extended);
        extended.AsSpan(16).Clear();
        file.AsSpan(16).CopyTo(extended.AsSpan(20));
        BinaryPrimitives.WriteInt32LittleEndian(extended, value: 20);
        extended[16] = 1;
        return extended;
    }

    private static byte[] SequenceWithMode(byte mode)
    {
        ByteBuffer data = new();
        data.Int32(1);
        data.Byte(0);
        data.Int32(0);
        data.Byte(0);
        data.Byte(0);
        data.Byte(mode);
        data.Int32(0);
        data.Int32(0);
        data.Int32(0);
        data.Byte(0);
        return data.ToArray();
    }
}
