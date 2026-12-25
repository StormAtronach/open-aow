using System.Text;
using Aow.Formats.Json;
using Aow.Formats.Original;

using Aow.Formats.Schema;
using Aow.Formats.Tree;

namespace Aow.Formats.Tests;

/// <summary>
/// A list with a stored default that its member does not declare round-trips through the document and the canonical runs of the
/// original image at widths 1 and 4. A keyed dynamic member stores its created objects at their
/// slots. Each shape refuses a malformed value with its path.
/// </summary>
public sealed class ListAndSlotTests : FormatsTest
{
    private const string SampleSchema = """
        {"version": 3, "classes": [
          {"name": "TEObject", "id": 80, "properties": []},
          {"name": "TLists", "parent": "TEObject", "id": 7, "engines": ["game"], "properties": [
            {"name": "Numbers", "id": 1, "codec": "int-list"},
            {"name": "Small", "id": 2, "codec": "byte-list"}
          ]},
          {"name": "TSlotted", "parent": "TEObject", "id": 8, "engines": ["game"], "properties": [
            {"name": "Last", "id": 9, "codec": "i32"},
            {"name": "Parts", "dynamic": 10, "codec": "created", "family": "TPart", "slotBase": 10}
          ]},
          {"name": "TPart", "parent": "TEObject", "id": 9, "engines": ["game"], "properties": [
            {"name": "Value", "id": 1, "codec": "i32"}
          ]},
          {"name": "TSprites", "parent": "TEObject", "id": 10, "engines": ["game"], "properties": [
            {"name": "Sprites", "dynamic": 50, "codec": "created"}
          ]},
          {"name": "TFixedSlots", "parent": "TEObject", "id": 11, "engines": ["game"], "properties": [
            {"name": "Fixed", "dynamic": 10, "codec": "object", "class": "TPart", "slotBase": 10}
          ]}
        ]}
        """;

    private static FormatSchema Sample { get; } = FormatSchema.Load(Encoding.UTF8.GetBytes(SampleSchema), file: "lists.json");

    private static readonly PartFactory s_factory = new();

    [Fact]
    public void BothWidthsRoundTripThroughTheDocumentAndTheImage()
    {
        FormatSchema schema = Sample;
        SchemaClass classValue = schema.Get("TLists");
        Lists source = new() { NumbersDefault = -1, SmallDefault = 0 };
        source.Numbers.AddRange([int.MinValue, -1, -1, 5, int.MaxValue, -1]);
        source.Small.AddRange([.. Enumerable.Repeat((byte)0, count: 300), 255, .. Enumerable.Repeat((byte)0, count: 600)]);
        ObjectNode tree = TreeWriter.Write(source, s_factory);
        JsonObject document = DocumentBackend.Write(tree, classValue, schema, engine: "game");
        Assert.Equal("{\"Numbers\":{\"default\":-1}}", Compact(document["$original"]!));
        Assert.Equal(6, ((JsonArray)document["Numbers"]!).Items.Count);
        Assert.Equal(901, ((JsonArray)document["Small"]!).Items.Count);
        byte[] image = OriginalBackend.Write(tree, classValue, schema, engine: "game");
        byte[] numberImage =
        [
            0xFF, 0xFF, 0xFF, 0xFF, 6, 0, 0, 0,
            0, 0, 0, 0x80, 0xFF, 0xFF, 0xFF, 0xFF, 2, 0, 0, 0,
            5, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0x7F, 0xFF, 0xFF, 0xFF, 0xFF, 1, 0, 0, 0,
        ];
        Assert.True(image.AsSpan().IndexOf(numberImage) >= 0);
        // A byte run longer than 255 splits: 300 is 255 and 45, 600 is 255, 255 and 90.
        byte[] smallImage = [0, 0x85, 3, 0, 0, 0, 255, 0, 45, 255, 0, 255, 0, 255, 0, 90];
        Assert.True(image.AsSpan().IndexOf(smallImage) >= 0);
        foreach (ObjectNode? read in new[] { OriginalBackend.Read(image, classValue, schema, engine: "game"), DocumentBackend.Read(document, classValue, schema, engine: "game") })
        {
            Lists loaded = new();
            TreeReader.Read(read, objectValue: loaded, s_factory);
            Assert.Equal(-1, loaded.NumbersDefault);
            Assert.Equal(source.Numbers, loaded.Numbers);
            Assert.Equal(0, loaded.SmallDefault);
            Assert.Equal(source.Small, loaded.Small);
        }
    }

    [Fact]
    public void AnEmptyListIsLeftOutAndAnAbsentOneIsNamed()
    {
        FormatSchema schema = Sample;
        SchemaClass classValue = schema.Get("TLists");
        Lists empty = new() { NumbersDefault = 7, SmallDefault = 3 };
        ObjectNode tree = TreeWriter.Write(empty, s_factory);
        JsonObject document = DocumentBackend.Write(tree, classValue, schema, engine: "game");
        Assert.Equal("{\"$original\":{\"Numbers\":{\"default\":7},\"Small\":{\"default\":3}}}", Compact(document));
        byte[] image = OriginalBackend.Write(tree, classValue, schema, engine: "game");
        Lists loaded = new() { NumbersDefault = 1, SmallDefault = 1 };
        loaded.Numbers.Add(9);
        TreeReader.Read(OriginalBackend.Read(image, classValue, schema, engine: "game"), objectValue: loaded, s_factory);
        Assert.Equal(7, loaded.NumbersDefault);
        Assert.Empty(loaded.Numbers);
        Assert.Equal(3, loaded.SmallDefault);
        Lists untouched = new() { NumbersDefault = 1, SmallDefault = 2 };
        untouched.Numbers.Add(9);
        untouched.Small.Add(4);
        JsonObject absent = DocumentBackend.Write(new ObjectNode(null, slot: null), classValue, schema, engine: "game");
        Assert.Equal("{\"$original\":{\"$absent\":[\"Numbers\",\"Small\"]}}", Compact(absent));
        TreeReader.Read(DocumentBackend.Read(absent, classValue, schema, engine: "game"), objectValue: untouched, s_factory);
        Assert.Equal(1, untouched.NumbersDefault);
        Assert.Equal([9], untouched.Numbers);
        Assert.Equal(2, untouched.SmallDefault);
        Assert.Equal<byte>([4], untouched.Small);
        TreeReader.Read(DocumentBackend.Read(new JsonObject(), classValue, schema, engine: "game"), objectValue: untouched, s_factory);
        Assert.Empty(untouched.Numbers);
        Assert.Equal(0, untouched.NumbersDefault);
    }

    [Theory]
    [InlineData("{\"Small\":[256]}", Codes.Range, "root.Small[0]")]
    [InlineData("{\"Numbers\":[\"1\"]}", Codes.Type, "root.Numbers[0]")]
    [InlineData("{\"Numbers\":[2147483648]}", Codes.Range, "root.Numbers[0]")]
    [InlineData("{\"Numbers\":{\"default\":0,\"items\":[]}}", Codes.Type, "root.Numbers")]
    [InlineData("{\"Numbers\":3}", Codes.Type, "root.Numbers")]
    public void AMalformedListIsRefusedWithItsPath(string text, string code, string path)
    {
        JsonObject document = (JsonObject)JsonReader.Parse(Encoding.UTF8.GetBytes(text), file: "lists.json");
        ConversionException error = Assert.Throws<ConversionException>(() => DocumentBackend.Read(document, classValue: Sample.Get("TLists"), schema: Sample, engine: "game"));
        Assert.Equal(code, error.Diagnostic.Code);
        Assert.Equal(path, error.Diagnostic.Path);
    }

    [Fact]
    public void ARunPastTheCountIsRefusedOnTheImage()
    {
        FormatSchema schema = Sample;
        SchemaClass classValue = schema.Get("TLists");
        byte[] image = OriginalBackend.Write(TreeWriter.Write(new Lists { Numbers = { 0 } }, s_factory), classValue, schema, engine: "game");
        // The single item 0 is the default, stored as the run (0, 1). A run of 2 passes the count.
        int run = image.Length - 5 - 4;
        Assert.Equal(1, image[run]);
        image[run] = 2;
        ConversionException error = Assert.Throws<ConversionException>(() => OriginalBackend.Read(image, classValue, schema, engine: "game"));
        Assert.Equal(Codes.Corrupt, error.Diagnostic.Code);
    }

    [Fact]
    public void KeyedSlotsRoundTripInStoredOrder()
    {
        FormatSchema schema = Sample;
        SchemaClass classValue = schema.Get("TSlotted");
        Slotted source = new() { Last = 4 };
        source.Stored.Add((3, new Part { Value = 30 }));
        source.Stored.Add((0, null));
        source.Stored.Add((1, new Part { Value = 10 }));
        ObjectNode tree = TreeWriter.Write(source, s_factory);
        JsonObject document = DocumentBackend.Write(tree, classValue, schema, engine: "game");
        JsonArray parts = (JsonArray)document["Parts"]!;
        Assert.Equal(3, parts.Items.Count);
        Assert.Equal("{\"$class\":\"TPart\",\"Value\":30,\"$original\":{\"$slot\":3}}", Compact(parts.Items[0]));
        Assert.Equal("{\"$class\":null,\"$original\":{\"$slot\":0}}", Compact(parts.Items[1]));
        byte[] image = OriginalBackend.Write(tree, classValue, schema, engine: "game");
        foreach (ObjectNode? read in new[] { OriginalBackend.Read(image, classValue, schema, engine: "game"), DocumentBackend.Read(document, classValue, schema, engine: "game") })
        {
            Assert.Equal(Compact(document), Compact(DocumentBackend.Write(read, classValue, schema, engine: "game")));
            Slotted loaded = new() { Asked = [1, 3, 0, 7, 1] };
            TreeReader.Read(read, objectValue: loaded, s_factory);
            Assert.Equal(4, loaded.Last);
            Assert.Equal([10, 30, -1, -1, 10], loaded.Loaded.Select(part => part?.Value ?? -1));
            Assert.NotSame(loaded.Loaded[0], loaded.Loaded[4]);
        }
    }

    [Fact]
    public void ASlotTheLoadDoesNotAskForStaysUnread()
    {
        FormatSchema schema = Sample;
        SchemaClass classValue = schema.Get("TSlotted");
        Slotted source = new();
        source.Stored.Add((2, new Part { Value = 1 }));
        ObjectNode tree = TreeWriter.Write(source, s_factory);
        Slotted loaded = new() { Asked = [], SkipParts = true };
        TreeReader.Read(tree, objectValue: loaded, s_factory);
        Assert.Empty(loaded.Loaded);
        Slotted strict = new() { Asked = [] };
        ConversionException error = Assert.Throws<ConversionException>(() => TreeReader.Read(tree, objectValue: strict, s_factory));
        Assert.Equal(Codes.Required, error.Diagnostic.Code);
        Assert.Equal("root.Parts", error.Diagnostic.Path);
    }

    [Fact]
    public void ASlotStoredTwiceOrBelowZeroIsRefused()
    {
        Slotted twice = new();
        twice.Stored.Add((1, new Part()));
        twice.Stored.Add((1, new Part()));
        ConversionException error = Assert.Throws<ConversionException>(() => TreeWriter.Write(twice, s_factory));
        Assert.Equal(Codes.Slot, error.Diagnostic.Code);
        Assert.Equal("root.Parts[1]", error.Diagnostic.Path);
        Slotted negative = new();
        negative.Stored.Add((-1, new Part()));
        error = Assert.Throws<ConversionException>(() => TreeWriter.Write(negative, s_factory));
        Assert.Equal(Codes.Range, error.Diagnostic.Code);
    }

    [Theory]
    [InlineData("{\"Parts\":[{\"$class\":\"TPart\",\"$original\":{\"$slot\":-1}}]}", Codes.Range, "root.Parts[0].$original.$slot")]
    [InlineData("{\"Parts\":[{\"$class\":\"TPart\",\"$original\":{\"$slot\":150000000}}]}", Codes.Limit, "root.Parts[0]")]
    [InlineData("{\"Parts\":[{\"$class\":\"TPart\",\"$slot\":0}]}", Codes.ReservedMember, "root.Parts[0].$slot")]
    [InlineData("{\"Parts\":[{}]}", Codes.MissingMember, "root.Parts[0]")]
    [InlineData("{\"Parts\":[{\"$class\":null,\"Value\":1}]}", Codes.UnknownMember, "root.Parts[0].Value")]
    [InlineData("{\"Parts\":[{\"$class\":\"TSlotted\"}]}", Codes.ClassFamily, "root.Parts[0]")]
    [InlineData("{\"Parts\":{\"$class\":\"TPart\"}}", Codes.Type, "root.Parts")]
    public void AMalformedSlotIsRefusedWithItsPath(string text, string code, string path)
    {
        JsonObject document = (JsonObject)JsonReader.Parse(Encoding.UTF8.GetBytes(text), file: "slots.json");
        ConversionException error = Assert.Throws<ConversionException>(() => DocumentBackend.Read(document, classValue: Sample.Get("TSlotted"), schema: Sample, engine: "game"));
        Assert.Equal(code, error.Diagnostic.Code);
        Assert.Equal(path, error.Diagnostic.Path);
    }

    // A person deletes the first of three items. The slot of another item then no longer describes the list.
    [Fact]
    public void AResidueSlotThatIsTakenTwiceIsLeft()
    {
        JsonObject document = (JsonObject)JsonReader.Parse("""{"Parts":[{"$class":"TPart","$original":{"$slot":1}},{"$class":"TPart"}]}""", file: "slots.json");
        SlotListNode parts = (SlotListNode)DocumentBackend.Read(document, classValue: Sample.Get("TSlotted"), schema: Sample, engine: "game").Find("Parts")!;
        Assert.Equal([0, 1], parts.Entries.Select(static entry => entry.Slot));
    }

    [Theory]
    [InlineData("TSlotted", true)]
    [InlineData("TFixedSlots", false)]
    public void AnOriginalImageSlotAboveTheCollectionLimitIsRefused(string className, bool storedNull)
    {
        ByteBuffer image = new();
        image.Byte(0x80);
        image.Int32(1);
        image.Int32(150_000_010);
        image.Int32(0);
        if (storedNull)
        {
            image.Int32(0);
        }
        else
        {
            image.Byte(0);
        }

        ConversionException error = Assert.Throws<ConversionException>(() => OriginalBackend.Read(
            image.ToArray(), classValue: Sample.Get(className), schema: Sample, engine: "game"));
        Assert.Equal(Codes.Limit, error.Diagnostic.Code);
        Assert.EndsWith("[0]", error.Diagnostic.Path, comparisonType: StringComparison.Ordinal);
        Assert.Equal("150000000", error.Diagnostic.Value);
    }

    [Fact]
    public void KeyedSlotsOnASequenceAreRefused()
    {
        FormatSchema schema = Sample;
        ObjectNode tree = TreeWriter.Write(new SpriteHolder(), s_factory);
        SchemaClass classValue = schema.Get("TSprites");
        ConversionException document = Assert.Throws<ConversionException>(() => DocumentBackend.Write(tree, classValue, schema, engine: "game"));
        Assert.Equal(Codes.Type, document.Diagnostic.Code);
        Assert.Equal("root.Sprites", document.Diagnostic.Path);
        ConversionException image = Assert.Throws<ConversionException>(() => OriginalBackend.Write(tree, classValue, schema, engine: "game"));
        Assert.Equal(Codes.Type, image.Diagnostic.Code);
        Assert.Equal("root.Sprites", image.Diagnostic.Path);
    }

    // A fixed dynamic member stores fixed objects, so a created object at its slot is refused.
    [Fact]
    public void ACreatedObjectInAFixedSlotIsRefused()
    {
        FormatSchema schema = Sample;
        ObjectNode tree = TreeWriter.Write(new FixedSlots(), s_factory);
        SchemaClass classValue = schema.Get("TFixedSlots");
        ConversionException document = Assert.Throws<ConversionException>(() => DocumentBackend.Write(tree, classValue, schema, engine: "game"));
        Assert.Equal("An item of Fixed is a fixed object at its slot.", document.Diagnostic.Message);
        ConversionException image = Assert.Throws<ConversionException>(() => OriginalBackend.Write(tree, classValue, schema, engine: "game"));
        Assert.Equal("An item of Fixed is a fixed object at its slot.", image.Diagnostic.Message);
        Assert.Equal("root.Fixed[0]", image.Diagnostic.Path);
    }

    [Theory]
    [InlineData(1_000)]
    [InlineData(100_000)]
    [InlineData(200_000)]
    public void LongSlotListsUseHashBasedLookups(int slots)
    {
        SlotListNode list = new();
        for (int i = 0; i < slots; i++)
        {
            list.Add(i, value: NullNode.Instance);
        }
        for (int i = 0; i < slots; i++)
        {
            Assert.Same(NullNode.Instance, list.Find(i));
        }
        Assert.Null(list.Find(slots));
    }

    [Fact]
    public void ALongSlotListKeepsTheFirstEntryOfADuplicateSlot()
    {
        SlotListNode list = new();
        IntegerNode first = new(4, signed: true, value: 1);
        for (int i = 0; i < 32; i++)
        {
            list.Add(i, value: i == 5 ? first : NullNode.Instance);
        }
        Assert.Same(first, list.Find(5));
        list.Add(5, value: new IntegerNode(4, signed: true, value: 2));
        Assert.Same(first, list.Find(5));
    }

    private static string Compact(JsonValue value) => Encoding.UTF8.GetString(JsonWriter.ToUtf8(value)).Replace(" ", "").Replace("\n", "");

    private sealed class Lists : IPersistable
    {
        public List<int> Numbers { get; } = [];
        public int NumbersDefault { get; set; }
        public List<byte> Small { get; } = [];
        public byte SmallDefault { get; set; }

        public void Persist(IPersister persister)
        {
            NumbersDefault = persister.Int32List("Numbers", items: Numbers, defaultValue: NumbersDefault);
            SmallDefault = persister.ByteList("Small", items: Small, defaultValue: SmallDefault);
        }
    }

    private sealed class Part : IPersistable
    {
        public int Value { get; set; }

        public void Persist(IPersister persister) => Value = persister.Int32("Value", Value);
    }

    // Save stores Stored in its order. Load asks for the slots in Asked, in that order.
    private sealed class Slotted : IPersistable
    {
        public int Last { get; set; }
        public List<(int Slot, Part? Part)> Stored { get; } = [];
        public int[] Asked { get; init; } = [];
        public bool SkipParts { get; init; }
        public List<Part?> Loaded { get; } = [];

        public void Persist(IPersister persister)
        {
            Last = persister.Int32("Last", Last);
            if (persister.Loading)
            {
                foreach (int slot in Asked)
                {
                    Loaded.Add(persister.CreatedSlot<Part>("Parts", slot: slot, objectValue: null));
                }

                if (SkipParts)
                {
                    persister.Skip("Parts");
                }

                return;
            }
            foreach ((int slot, Part? part) in Stored)
            {
                _ = persister.CreatedSlot("Parts", slot: slot, objectValue: part);
            }
        }
    }

    private sealed class SpriteHolder : IPersistable
    {
        public void Persist(IPersister persister) => persister.CreatedSlot("Sprites", slot: 0, objectValue: new Part());
    }

    private sealed class FixedSlots : IPersistable
    {
        public void Persist(IPersister persister) => persister.CreatedSlot("Fixed", slot: 0, objectValue: new Part());
    }

    private sealed class PartFactory : IPersistableFactory
    {
        public string ClassName(IPersistable objectValue) => objectValue is Part ? "TPart" : "TSlotted";

        public IPersistable Create(string className) => className switch
        {
            "TPart" => new Part(),
            "TSlotted" => new Slotted(),
            _ => throw new InvalidOperationException($"The test factory has no class {className}."),
        };
    }
}
