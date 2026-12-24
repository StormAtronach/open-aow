using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Aow.Formats.Json;

using Aow.Formats.Original;
using Aow.Formats.Schema;
using Aow.Formats.Tree;
using Aow.Rtl;

namespace Aow.Formats.Tests;

/// <summary>
/// Version 3 stores a record as named fields, a bit array as set-bit indices and a raw primitive
/// as an integer or a boolean. Declared record padding is ignored on read and written as 0.
/// The direct image path round-trips each shape.
/// </summary>
public sealed class RecordShapeTests : FormatsTest
{
    private const string SampleSchema = """
        {"version": 3, "classes": [
          {"name": "TEObject", "id": 80, "properties": []},
          {"name": "THolder", "parent": "TEObject", "id": 7, "engines": ["game"], "properties": [
            {"name": "Behavior", "id": 1, "codec": "record", "record": "TSampleBehavior", "size": 8},
            {"name": "Marks", "id": 2, "codec": "record", "record": "TSamplePacked", "size": 1},
            {"name": "AbCount", "id": 3, "codec": "i32"},
            {"name": "Bits", "id": 4, "codec": "bit-array", "count": "AbCount"},
            {"name": "Raw", "id": 5, "codec": "u8", "raw": true},
            {"name": "Signed", "id": 6, "codec": "i8", "raw": true},
            {"name": "Wide", "id": 7, "codec": "i32", "raw": true},
            {"name": "Flag", "id": 8, "codec": "raw-bool"}
          ]},
          {"name": "TPlain", "parent": "TEObject", "id": 8, "engines": ["game"], "properties": [
            {"name": "Pair", "id": 1, "codec": "record", "fields": [{"name": "A", "codec": "i32"}]}
          ]},
          {"name": "TWide", "parent": "TEObject", "id": 9, "engines": ["game"], "properties": [
            {"name": "Value", "id": 1, "codec": "record", "record": "TEveryWidth", "size": 14}
          ]}
        ]}
        """;

    private static FormatSchema Sample => FormatSchema.Load(Encoding.UTF8.GetBytes(SampleSchema), file: "records.json");

    [Fact]
    public void ARecordABitArrayAndRawValuesRoundTrip()
    {
        FormatSchema schema = Sample;
        SchemaClass classValue = schema.Get("THolder");
        Holder source = new()
        {
            Behavior = new SampleBehavior { PlayerType = 2, Flags = 9 },
            Marks = new SamplePacked { Value = (SampleRanks)0x81 },
            AbilityCount = 4,
            Bits = [0x81],
            Raw = 0,
            Signed = -1,
            Wide = 0,
            Flag = false,
        };
        SampleBehavior behavior2 = source.Behavior;
        Poke(ref behavior2, offset: 1, stored: 1);
        source.Behavior = behavior2;
        SampleBehavior behavior3 = source.Behavior;
        Poke(ref behavior3, offset: 3, stored: 2);
        source.Behavior = behavior3;
        ObjectNode node = TreeWriter.Write(source, s_factory);
        JsonObject document = DocumentBackend.Write(node, classValue, schema, engine: "game");
        JsonObject behavior = (JsonObject)document["Behavior"]!;
        Assert.Equal(["PlayerType", "Flags"], behavior.Members.Select(m => m.Name).ToList());
        Assert.Equal(2, ((JsonInteger)behavior["PlayerType"]!).Value);
        Assert.Equal(9, ((JsonInteger)behavior["Flags"]!).Value);
        Assert.Equal(["None", 7L], Items(document["Marks"]!));
        Assert.Equal(4, ((JsonInteger)document["AbCount"]!).Value);
        Assert.Equal([0L, 7L], Items(document["Bits"]!));
        Assert.Equal(0, ((JsonInteger)document["Raw"]!).Value);
        Assert.Equal(-1, ((JsonInteger)document["Signed"]!).Value);
        Assert.Equal(0, ((JsonInteger)document["Wide"]!).Value);
        Assert.False(((JsonBoolean)document["Flag"]!).Value);

        byte[] image = OriginalBackend.Write(node, classValue, schema, engine: "game");
        JsonObject back = DocumentBackend.Write(OriginalBackend.Read(image, classValue, schema, engine: "game"), classValue, schema, engine: "game");
        Assert.Equal(JsonWriter.ToUtf8(document), JsonWriter.ToUtf8(back));
        Holder loaded = new();
        TreeReader.Read(OriginalBackend.Read(image, classValue, schema, engine: "game"), objectValue: loaded, s_factory);
        Assert.Equal(2, loaded.Behavior.PlayerType);
        Assert.Equal(9, loaded.Behavior.Flags);
        Assert.Equal(0, At(loaded.Behavior, offset: 1));
        Assert.Equal(0, At(loaded.Behavior, offset: 2));
        Assert.Equal(0, At(loaded.Behavior, offset: 3));
        Assert.Equal(0x81, loaded.Marks.ValueImage);
        Assert.Equal(4, loaded.AbilityCount);
        Assert.Equal(0x81, loaded.Bits[0]);
        Assert.Equal(0, loaded.Raw);
        Assert.Equal(-1, loaded.Signed);
        Assert.Equal(0, loaded.Wide);
        Assert.False(loaded.Flag);
    }

    [Fact]
    public void PaddingBytesAreIgnoredOnReadAndWrittenAsZero()
    {
        FormatSchema schema = Sample;
        SchemaClass classValue = schema.Get("THolder");
        SchemaProperty property = classValue.PropertyByName("Behavior")!;
        byte[] raw = [2, 0x11, 0x22, 0x33, 9, 0, 0, 0];
        DecodeContext decode = new(raw, schema, engine: "game", profile: "game", file: null, limits: FormatLimits.Default);
        ValueSite site = new() { Property = property, Id = property.Id ?? 0, Path = DocumentNodePath.Root.Member("Behavior"), Owner = new JsonObject() };
        JsonObject decoded = (JsonObject)property.Codec.Decode(decode, start: 0, end: raw.Length, site);
        Assert.Equal(["PlayerType", "Flags"], decoded.Members.Select(m => m.Name).ToList());
        EncodeContext encode = new(schema, engine: "game", profile: "game", file: null, limits: FormatLimits.Default);
        ByteBuffer written = new();
        property.Codec.Encode(encode, value: decoded, data: written, site);
        Assert.Equal([2, 0, 0, 0, 9, 0, 0, 0], written.ToArray());

        ImageFrame frame = new() { Property = property, Id = property.Id ?? 0, Path = site.Path };
        RecordNode tree = (RecordNode)property.Codec.ReadImage(decode, start: 0, end: raw.Length, frame);
        Assert.Equal(["PlayerType", "Flags"], tree.Members.Select(m => m.Name).ToList());
        ByteBuffer treeBytes = new();
        property.Codec.WriteImage(tree, context: encode, data: treeBytes, frame);
        Assert.Equal([2, 0, 0, 0, 9, 0, 0, 0], treeBytes.ToArray());

        _ = Assert.Throws<InvalidOperationException>(() => RecordTypeInfo.Describe(typeof(UndeclaredGapRecord)));
        _ = Assert.Throws<InvalidOperationException>(() => RecordTypeInfo.Describe(typeof(OverlappingPaddingRecord)));
        _ = Assert.Throws<InvalidOperationException>(() => RecordTypeInfo.Describe(typeof(OutOfBoundsPaddingRecord)));
        _ = Assert.Throws<InvalidOperationException>(() => RecordTypeInfo.Describe(typeof(ZeroLengthPaddingRecord)));
    }

    [Fact]
    public void ZeroPaddingAndAZeroBitArrayStayExact()
    {
        FormatSchema schema = Sample;
        SchemaClass classValue = schema.Get("THolder");
        Holder source = new() { AbilityCount = 8, Bits = new byte[1], Marks = new SamplePacked { Value = SampleRanks.None } };
        JsonObject document = DocumentBackend.Write(TreeWriter.Write(source, s_factory), classValue, schema, engine: "game");
        Assert.Empty(((JsonObject)document["Behavior"]!).Members);
        Assert.Empty(((JsonArray)document["Marks"]!).Items);
        Assert.Empty(((JsonArray)document["Bits"]!).Items);
        Assert.False(document["Bits"] is JsonObject);
        byte[] image = OriginalBackend.Write(TreeWriter.Write(source, s_factory), classValue, schema, engine: "game");
        Holder loaded = new();
        TreeReader.Read(OriginalBackend.Read(image, classValue, schema, engine: "game"), objectValue: loaded, s_factory);
        Assert.Equal(0, loaded.Behavior.PlayerType);
        Assert.Equal(0, loaded.Behavior.Flags);
        Assert.Equal(8, loaded.AbilityCount);
        Assert.Equal(0, loaded.Bits[0]);
        Assert.Equal(0, loaded.Raw);
        Assert.False(loaded.Flag);
    }

    [Fact]
    public void AMissingRecordFieldReadsAsZero()
    {
        FormatSchema schema = Sample;
        JsonObject document = new JsonObject().Add("Behavior", new JsonObject().Add("PlayerType", new JsonInteger(2)));
        Holder loaded = new() { Behavior = new SampleBehavior { PlayerType = 9, Flags = 9 } };
        SampleBehavior behavior = loaded.Behavior;
        Poke(ref behavior, offset: 1, stored: 7);
        loaded.Behavior = behavior;
        TreeReader.Read(DocumentBackend.Read(document, classValue: schema.Get("THolder"), schema, engine: "game"), objectValue: loaded, s_factory);
        Assert.Equal(2, loaded.Behavior.PlayerType);
        Assert.Equal(0, loaded.Behavior.Flags);
        Assert.Equal(0, At(loaded.Behavior, offset: 1));
    }

    [Fact]
    public void ARecordFieldOfTheWrongTypeIsRefused()
    {
        ConversionException error = Refuse(new JsonObject().Add("Behavior", new JsonObject().Add("PlayerType", new JsonString("no"))));
        Assert.Equal(Codes.Type, error.Diagnostic.Code);
        Assert.Equal("root.Behavior.PlayerType", error.Diagnostic.Path);
    }

    [Fact]
    public void AnUnknownRecordFieldIsRefused()
    {
        ConversionException error = Refuse(new JsonObject().Add("Behavior", new JsonObject().Add("Extra", new JsonInteger(1))));
        Assert.Equal(Codes.UnknownMember, error.Diagnostic.Code);
        Assert.Equal("root.Behavior.Extra", error.Diagnostic.Path);
        Assert.Equal("Extra", error.Diagnostic.Value);
    }

    [Fact]
    public void ReservedMemberOnARecordOrBitArrayIsRefused()
    {
        ConversionException doc = Refuse(new JsonObject().Add("Behavior", new JsonObject().Add("$reserved", new JsonString("010002"))));
        Assert.Equal(Codes.ReservedMember, doc.Diagnostic.Code);
        Assert.Equal("root.Behavior.$reserved", doc.Diagnostic.Path);
        ConversionException conv = Converter(new JsonObject().Add("Behavior", new JsonObject().Add("$reserved", new JsonString("010002"))));
        Assert.Equal(Codes.ReservedMember, conv.Diagnostic.Code);
        Assert.Equal("root.Behavior.$reserved", conv.Diagnostic.Path);

        JsonObject bitObject = new JsonObject().Add("AbCount", new JsonInteger(4)).Add("Bits", new JsonObject().Add("values", new JsonArray()).Add("$reserved", new JsonString("80")));
        ConversionException bitDoc = Refuse(bitObject);
        Assert.Equal(Codes.Type, bitDoc.Diagnostic.Code);
        Assert.Equal("root.Bits", bitDoc.Diagnostic.Path);
        ConversionException bitConv = Converter(bitObject);
        Assert.Equal(Codes.Type, bitConv.Diagnostic.Code);
        Assert.Equal("root.Bits", bitConv.Diagnostic.Path);

        FormatSchema schema = Sample;
        ObjectNode node = new(null, slot: null);
        RecordNode behavior = new();
        behavior.Add("$reserved", new BytesNode([1, 0, 2]));
        node.Add("Behavior", behavior);
        ConversionException image = Assert.Throws<ConversionException>(() => OriginalBackend.Write(node, classValue: schema.Get("THolder"), schema, engine: "game"));
        Assert.Equal(Codes.UnknownMember, image.Diagnostic.Code);
        Assert.Equal("root.Behavior.$reserved", image.Diagnostic.Path);
        ConversionException document = Assert.Throws<ConversionException>(() => DocumentBackend.Write(node, classValue: schema.Get("THolder"), schema, engine: "game"));
        Assert.Equal(Codes.UnknownMember, document.Diagnostic.Code);
        Assert.Equal("root.Behavior.$reserved", document.Diagnostic.Path);
    }

    [Fact]
    public void BitIndicesOutOfOrderPastTheStoredBytesOrRepeatedAreRefused()
    {
        ConversionException duplicate = Refuse(Bits(4, 1, 1));
        Assert.Equal(Codes.Duplicate, duplicate.Diagnostic.Code);
        Assert.Equal("root.Bits[1]", duplicate.Diagnostic.Path);
        ConversionException unsorted = Refuse(Bits(4, 1, 0));
        Assert.Equal(Codes.Range, unsorted.Diagnostic.Code);
        Assert.Equal("root.Bits[1]", unsorted.Diagnostic.Path);
        ConversionException atByteEnd = Refuse(Bits(4, 8));
        Assert.Equal(Codes.Range, atByteEnd.Diagnostic.Code);
        Assert.Equal("root.Bits[0]", atByteEnd.Diagnostic.Path);
        ConversionException beyond = Refuse(Bits(4, 9));
        Assert.Equal(Codes.Range, beyond.Diagnostic.Code);
        Assert.Equal("root.Bits[0]", beyond.Diagnostic.Path);
    }

    [Fact]
    public void AnOutOfRangePrimitiveIsRefused()
    {
        ConversionException raw = Refuse(new JsonObject().Add("Raw", new JsonInteger(256)));
        Assert.Equal(Codes.Unrepresentable, raw.Diagnostic.Code);
        Assert.Equal("root.Raw", raw.Diagnostic.Path);
        ConversionException signed = Refuse(new JsonObject().Add("Signed", new JsonInteger(-129)));
        Assert.Equal(Codes.Unrepresentable, signed.Diagnostic.Code);
        Assert.Equal("root.Signed", signed.Diagnostic.Path);
        ConversionException wide = Refuse(new JsonObject().Add("Wide", new JsonInteger((long)int.MaxValue + 1)));
        Assert.Equal(Codes.Range, wide.Diagnostic.Code);
        Assert.Equal("root.Wide", wide.Diagnostic.Path);
        ConversionException flag = Refuse(new JsonObject().Add("Flag", new JsonInteger(256)));
        Assert.Equal(Codes.Range, flag.Diagnostic.Code);
        Assert.Equal("root.Flag", flag.Diagnostic.Path);
    }

    [Fact]
    public void TheConverterRefusesTheSameShapes()
    {
        ConversionException wrong = Converter(new JsonObject().Add("Behavior", new JsonObject().Add("PlayerType", new JsonString("no"))));
        Assert.Equal(Codes.Type, wrong.Diagnostic.Code);
        Assert.Equal("root.Behavior.PlayerType", wrong.Diagnostic.Path);
        ConversionException extra = Converter(new JsonObject().Add("Behavior", new JsonObject().Add("Extra", new JsonInteger(1))));
        Assert.Equal(Codes.UnknownMember, extra.Diagnostic.Code);
        Assert.Equal("root.Behavior.Extra", extra.Diagnostic.Path);
        ConversionException unsorted = Converter(Bits(4, 1, 0));
        Assert.Equal(Codes.Range, unsorted.Diagnostic.Code);
        Assert.Equal("root.Bits[1]", unsorted.Diagnostic.Path);
        ConversionException duplicate = Converter(Bits(4, 1, 1));
        Assert.Equal(Codes.Duplicate, duplicate.Diagnostic.Code);
        Assert.Equal("root.Bits[1]", duplicate.Diagnostic.Path);
        ConversionException atByteEnd = Converter(Bits(4, 8));
        Assert.Equal(Codes.Range, atByteEnd.Diagnostic.Code);
        ConversionException beyond = Converter(Bits(4, 9));
        Assert.Equal(Codes.Range, beyond.Diagnostic.Code);
        ConversionException raw = Converter(new JsonObject().Add("Raw", new JsonInteger(256)));
        Assert.Equal(Codes.Unrepresentable, raw.Diagnostic.Code);
        Assert.Equal("root.Raw", raw.Diagnostic.Path);

        FormatSchema schema = Sample;
        SchemaClass classValue = schema.Get("THolder");
        SchemaProperty behavior = classValue.PropertyByName("Behavior")!;
        DecodeContext shortRecord = new(new byte[7], schema, engine: "game", profile: "game", file: null, limits: FormatLimits.Default);
        ValueSite recordSite = new() { Property = behavior, Id = behavior.Id ?? 0, Path = DocumentNodePath.Root.Member("Behavior"), Owner = new JsonObject() };
        ConversionException size = Assert.Throws<ConversionException>(() => behavior.Codec.Decode(shortRecord, start: 0, end: 7, site: recordSite));
        Assert.Equal(Codes.Corrupt, size.Diagnostic.Code);
        SchemaProperty bits = classValue.PropertyByName("Bits")!;
        JsonObject owner = new JsonObject().Add("AbCount", new JsonInteger(8));
        DecodeContext shortBits = new(new byte[2], schema, engine: "game", profile: "game", file: null, limits: FormatLimits.Default);
        ValueSite bitSite = new() { Property = bits, Id = bits.Id ?? 0, Path = DocumentNodePath.Root.Member("Bits"), Owner = owner };
        ConversionException length = Assert.Throws<ConversionException>(() => bits.Codec.Decode(shortBits, start: 0, end: 2, site: bitSite));
        Assert.Equal(Codes.Range, length.Diagnostic.Code);
    }

    [Fact]
    public void ARawBooleanKeepsAByteOtherThanZeroOrOne()
    {
        FormatSchema schema = Sample;
        SchemaClass classValue = schema.Get("THolder");
        ObjectNode node = new(null, slot: null);
        node.Add("Flag", new IntegerNode(1, signed: false, value: 2));
        JsonObject document = DocumentBackend.Write(node, classValue, schema, engine: "game");
        Assert.Equal(2, ((JsonInteger)document["Flag"]!).Value);
        ObjectNode back = OriginalBackend.Read(OriginalBackend.Write(node, classValue, schema, engine: "game"), classValue: classValue, schema: schema, engine: "game");
        Assert.Equal(2, ((IntegerNode)back.Find("Flag")!).Value);

        Holder source = new();
        bool flag = source.Flag;
        Unsafe.As<bool, byte>(ref flag) = 2;
        source.Flag = flag;
        ObjectNode stored = TreeWriter.Write(source, s_factory);
        Assert.Equal(2, ((IntegerNode)stored.Find("Flag")!).Value);
        Holder loaded = new();
        TreeReader.Read(stored, objectValue: loaded, s_factory);
        bool flag2 = loaded.Flag;
        Assert.Equal(2, Unsafe.As<bool, byte>(ref flag2));
        loaded.Flag = flag2;
        ObjectNode round = OriginalBackend.Read(OriginalBackend.Write(stored, classValue, schema, engine: "game"), classValue, schema, engine: "game");
        Holder again = new();
        TreeReader.Read(round, objectValue: again, s_factory);
        bool flag3 = again.Flag;
        Assert.Equal(2, Unsafe.As<bool, byte>(ref flag3));
        again.Flag = flag3;
    }

    [Fact]
    public void AnUnsigned32BitRecordFieldRoundTripsAboveTheSignedRange()
    {
        FormatSchema schema = Sample;
        SchemaClass classValue = schema.Get("TWide");
        SchemaProperty property = classValue.PropertyByName("Value")!;
        IntegerCodec codec = new(4, signed: false);
        foreach (uint number in new uint[] { 0x80000000, 0xFFFFFFFF })
        {
            byte[] bytes = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value: number);
            ValueSite site = new() { Property = property, Id = property.Id ?? 0, Path = DocumentNodePath.Root.Member("Value").Member("U32"), Owner = new JsonObject() };
            JsonValue decoded = codec.Decode(new DecodeContext(bytes, schema, engine: "game", profile: "game", file: null, limits: FormatLimits.Default), start: 0, end: 4, site);
            Assert.Equal(number, ((JsonInteger)decoded).Value);
            EncodeContext encode = new(schema, engine: "game", profile: "game", file: null, limits: FormatLimits.Default);
            ByteBuffer buffer = new();
            codec.Encode(encode, value: decoded, data: buffer, site);
            Assert.Equal(bytes, buffer.ToArray());
            ImageFrame frame = new() { Property = property, Id = property.Id ?? 0, Path = site.Path };
            IntegerNode read = (IntegerNode)codec.ReadImage(new DecodeContext(bytes, schema, engine: "game", profile: "game", file: null, limits: FormatLimits.Default), start: 0, end: 4, frame);
            Assert.Equal(4, read.Width);
            Assert.False(read.Signed);
            Assert.Equal(number, read.Value);
            ByteBuffer written = new();
            codec.WriteImage(read, context: encode, data: written, frame);
            Assert.Equal(bytes, written.ToArray());

            RecordNode record = new();
            record.Add("U32", new IntegerNode(4, signed: false, value: number));
            ObjectNode node = new(null, slot: null);
            node.Add("Value", record);
            byte[] image = OriginalBackend.Write(node, classValue, schema, engine: "game");
            ObjectNode back = OriginalBackend.Read(image, classValue, schema, engine: "game");
            Assert.Equal(number, ((IntegerNode)((RecordNode)back.Find("Value")!).Find("U32")!).Value);
            JsonObject document = DocumentBackend.Write(back, classValue, schema, engine: "game");
            Assert.Equal(number, ((JsonInteger)((JsonObject)document["Value"]!)["U32"]!).Value);
            Assert.Equal(image, OriginalBackend.Write(DocumentBackend.Read(document, classValue, schema, engine: "game"), classValue: classValue, schema: schema, engine: "game"));
        }
    }

    [Fact]
    public void EveryIntegerWidthTransfers()
    {
        WidthHolder source = new()
        {
            Value = new EveryWidth { U8 = 255, I8 = sbyte.MinValue, U16 = ushort.MaxValue, I16 = short.MinValue, U32 = uint.MaxValue, I32 = int.MinValue },
        };
        ObjectNode node = TreeWriter.Write(source, s_factory);
        RecordNode record = (RecordNode)node.Find("Value")!;
        Assert.Equal(255, ((IntegerNode)record.Find("U8")!).Value);
        Assert.Equal(sbyte.MinValue, ((IntegerNode)record.Find("I8")!).Value);
        Assert.Equal(ushort.MaxValue, ((IntegerNode)record.Find("U16")!).Value);
        Assert.Equal(short.MinValue, ((IntegerNode)record.Find("I16")!).Value);
        Assert.Equal(uint.MaxValue, ((IntegerNode)record.Find("U32")!).Value);
        Assert.Equal(int.MinValue, ((IntegerNode)record.Find("I32")!).Value);
        WidthHolder loaded = new();
        TreeReader.Read(node, objectValue: loaded, s_factory);
        Assert.Equal(source.Value.U8, loaded.Value.U8);
        Assert.Equal(source.Value.I8, loaded.Value.I8);
        Assert.Equal(source.Value.U16, loaded.Value.U16);
        Assert.Equal(source.Value.I16, loaded.Value.I16);
        Assert.Equal(source.Value.U32, loaded.Value.U32);
        Assert.Equal(source.Value.I32, loaded.Value.I32);
    }

    [Fact]
    public void AnExplicitRecordHasNoImage()
    {
        FormatSchema schema = Sample;
        ObjectNode node = new(null, slot: null);
        RecordNode pair = new();
        pair.Add("A", new IntegerNode(4, signed: true, value: 1));
        node.Add("Pair", pair);
        ConversionException error = Assert.Throws<ConversionException>(() => OriginalBackend.Write(node, classValue: schema.Get("TPlain"), schema, engine: "game"));
        Assert.Equal(Codes.Type, error.Diagnostic.Code);
        Assert.Equal("root.Pair", error.Diagnostic.Path);
        Assert.Contains("A record has no image.", error.Diagnostic.Message);
    }

    [Fact]
    public void ProductRecordsAndTheAbilityBitsRoundTrip()
    {
        FormatSchema schema = FormatSchema.Current;
        RecordNode rectangle = new();
        rectangle.Add("Left", new IntegerNode(4, signed: true, value: int.MinValue));
        rectangle.Add("Bottom", new IntegerNode(4, signed: true, value: 4));
        ObjectNode animation = new(null, slot: null);
        animation.Add("Dimensions", rectangle);
        JsonObject animationDocument = RoundTrip(schema.Get("TAnimation"), schema, node: animation);
        JsonObject dimensions = (JsonObject)animationDocument["Dimensions"]!;
        Assert.Equal(["Left", "Bottom"], dimensions.Members.Select(m => m.Name).ToList());
        Assert.Equal(int.MinValue, ((JsonInteger)dimensions["Left"]!).Value);

        SetNode effects = new("DamageType", width: 2, mask: (1UL << 9) | (1UL << 15));
        ObjectNode damage = new(null, slot: null);
        damage.Add("Effects", effects);
        JsonObject damageDocument = RoundTrip(schema.Get("TDamageCA"), schema, node: damage);
        Assert.Equal(["NonSpecific", 15L], Items(damageDocument["Effects"]!));

        RecordNode behavior = new();
        behavior.Add("PlayerType", new IntegerNode(1, signed: false, value: 2));
        behavior.Add("Flags", new IntegerNode(4, signed: true, value: 9));
        ObjectNode player = new(null, slot: null);
        player.Add("Behavior", behavior);
        JsonObject playerDocument = RoundTrip(schema.Get("TPlayerSetupSettings"), schema, node: player);
        JsonObject stored = (JsonObject)playerDocument["Behavior"]!;
        Assert.Equal(["PlayerType", "Flags"], stored.Members.Select(m => m.Name).ToList());

        ObjectNode list = new(null, slot: null);
        list.Add("AbilityCount", new IntegerNode(4, signed: true, value: 1));
        list.Add("AbilityBits", new BitArrayNode(1, indices: [7]));
        JsonObject listDocument = RoundTrip(schema.Get("TCustomAbilityList"), schema, node: list);
        Assert.Equal([7L], Items(listDocument["AbilityBits"]!));

        ObjectNode champion = new(null, slot: null);
        champion.Add("Champion", new IntegerNode(1, signed: false, value: 2));
        JsonObject championDocument = RoundTrip(schema.Get("TUnitResource"), schema, node: champion);
        Assert.Equal(2, ((JsonInteger)championDocument["Champion"]!).Value);
    }

    private static JsonObject RoundTrip(SchemaClass classValue, FormatSchema schema, ObjectNode node)
    {
        JsonObject document = DocumentBackend.Write(node, classValue, schema, engine: "game");
        JsonObject back = DocumentBackend.Write(OriginalBackend.Read(OriginalBackend.Write(node, classValue, schema, engine: "game"), classValue: classValue, schema: schema, engine: "game"), classValue, schema, engine: "game");
        Assert.Equal(JsonWriter.ToUtf8(document), JsonWriter.ToUtf8(back));
        return document;
    }

    private static ConversionException Converter(JsonObject document)
    {
        FormatSchema schema = Sample;
        EncodeContext context = new(schema, engine: "game", profile: "game", file: null, limits: FormatLimits.Default);
        return Assert.Throws<ConversionException>(() => ObjectImage.Encode(context, objectValue: document, classValue: schema.Get("THolder"), output: new ByteBuffer(), path: DocumentNodePath.Root));
    }

    private static ConversionException Refuse(JsonObject document)
    {
        FormatSchema schema = Sample;
        return Assert.Throws<ConversionException>(() => OriginalBackend.Write(
            DocumentBackend.Read(document, classValue: schema.Get("THolder"), schema, engine: "game"), classValue: schema.Get("THolder"), schema, engine: "game"));
    }

    private static JsonObject Bits(int count, params int[] indices)
    {
        JsonArray array = new();
        foreach (int index in indices)
        {
            _ = array.Add(new JsonInteger(index));
        }

        return new JsonObject().Add("AbCount", new JsonInteger(count)).Add("Bits", array);
    }

    private static void Poke(ref SampleBehavior value, int offset, byte stored)
        => MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref value, length: 1))[offset] = stored;

    private static byte At(SampleBehavior value, int offset)
        => MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref value, length: 1))[offset];

    private static List<object> Items(JsonValue value)
    {
        JsonArray array = (JsonArray)value;
        List<object> items = [with(array.Items.Count)];
        foreach (JsonValue item in array.Items)
        {
            if (item is JsonString text)
            {
                items.Add(text.Value);
            }
            else if (item is JsonInteger number)
            {
                items.Add(number.Value);
            }
            else
            {
                items.Add(item.KindName);
            }
        }
        return items;
    }

    private static readonly NamedFactory s_factory = new();

    private sealed class NamedFactory : IPersistableFactory
    {
        public string ClassName(IPersistable objectValue) => NameTable.Stored(objectValue.GetType());
        public IPersistable Create(string className) => throw new InvalidOperationException(className);
    }

    private sealed class Holder : IPersistable
    {
        public SampleBehavior Behavior { get; internal set; }

        public SamplePacked Marks { get; set; }
        public int AbilityCount { get; set; }
        public byte[] Bits { get; set; } = [];
        public byte Raw { get; set; }
        public sbyte Signed { get; set; }
        public int Wide { get; set; }

        public bool Flag { get; internal set; }

        public void Persist(IPersister persister)
        {
            Behavior = RecordValues.Transfer(persister, "Behavior", Behavior);
            Marks = RecordValues.Transfer(persister, "Marks", Marks);
            AbilityCount = persister.Int32("AbCount", AbilityCount);
            int length = AbilityCount < 0 ? 0 : (AbilityCount + 7) >> 3;
            if (persister.Loading)
            {
                byte[] bits = Bits;
                Array.Resize(ref bits, newSize: length);
                Bits = bits;
            }
            persister.BitArray("Bits", count: AbilityCount, bits: Bits.AsSpan(0, length: Math.Max(length, 0)));
            Raw = checked((byte)persister.RawByte("Raw", Raw));
            Signed = (sbyte)persister.RawSByte("Signed", Signed);
            Wide = persister.RawInt32("Wide", Wide);
            Flag = persister.RawBool("Flag", value: Flag);
        }
    }

    private sealed class WidthHolder : IPersistable
    {
        public EveryWidth Value { get; set; }

        public void Persist(IPersister persister) => Value = RecordValues.Transfer(persister, "Value", Value);
    }

    [StructLayout(LayoutKind.Explicit, Size = 8)]
    private struct UndeclaredGapRecord
    {
        [FieldOffset(0)] public byte PlayerType;
        [FieldOffset(4)] public int Flags;
    }

    [StoredPadding(offset: 0, length: 2)]
    [StructLayout(LayoutKind.Explicit, Size = 8)]
    private struct OverlappingPaddingRecord
    {
        [FieldOffset(0)] public byte PlayerType;
        [FieldOffset(4)] public int Flags;
    }

    [StoredPadding(offset: 1, length: 3), StoredPadding(offset: 8, length: 1)]
    [StructLayout(LayoutKind.Explicit, Size = 8)]
    private struct OutOfBoundsPaddingRecord
    {
        [FieldOffset(0)] public byte PlayerType;
        [FieldOffset(4)] public int Flags;
    }

    [StoredPadding(offset: 1, length: 0)]
    [StructLayout(LayoutKind.Explicit, Size = 8)]
    private struct ZeroLengthPaddingRecord
    {
        [FieldOffset(0)] public byte PlayerType;
        [FieldOffset(4)] public int Flags;
    }
}
