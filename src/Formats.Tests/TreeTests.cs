using Aow.Formats.Json;

using Aow.Formats.Schema;
using Aow.Formats.Tree;
using Aow.Rtl;

namespace Aow.Formats.Tests;

/// <summary>
/// The persistence tree against a version 3 test schema. Version 1 of the game schema has no
/// list and no record, so those shapes are proven here. Version 2 stores a fixed integer array
/// and still refuses a record. Version 3 stores a record, so an unknown record member is an
/// unknown member.
/// </summary>
public sealed class TreeTests : FormatsTest
{
    private static FormatSchema Schema { get; } = FormatSchema.Load(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TreeSchema.json")), file: "TreeSchema.json");

    private static FormatSchema Version1 { get; } = FormatSchema.Load(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TreeSchemaV1.json")), file: "TreeSchemaV1.json");

    private static SchemaClass SampleClass => Schema.Get(NameTable.Stored(typeof(Sample)));

    [Fact]
    public void EveryValueRoundTripsInSchemaOrder()
    {
        Sample source = Full();
        JsonObject document = Write(source);
        Assert.Equal(SampleClass.Properties.Select(p => p.Name).Where(name => document.Find(name) is not null), document.Members.Select(m => m.Name));
        Assert.Equal("0a0b0c0d", ((JsonString)document["Blob"]!).Value);
        Assert.Equal("Jörg", ((JsonString)document["Title"]!).Value);
        Assert.Equal(4, ((JsonInteger)document["Player"]!).Value);
        ObjectNode readNode = DocumentBackend.Read(document, classValue: SampleClass, Schema, engine: "game");
        Assert.Equal([("Player", 4)], readNode.References("player-slot").ToList());
        Sample loaded = new();
        TreeReader.Read(readNode, objectValue: loaded, factory: new TestFactory());
        AssertSame(source, loaded);
    }

    [Fact]
    public void FallbacksAndEmptyValuesAreAbsent()
    {
        JsonObject document = Write(new Sample());
        Assert.Equal(["Blob", "Fixed", "Made", "Children", "Pair"], document.Members.Select(m => m.Name).ToList());
        Assert.Equal("00000000", ((JsonString)document["Blob"]!).Value);
        _ = Assert.IsType<JsonNull>(document["Made"]);
        Assert.Empty(((JsonObject)document["Fixed"]!).Members);
        Assert.Empty(((JsonArray)document["Children"]!).Items);
        Assert.Empty(((JsonObject)document["Pair"]!).Members);
        Sample loaded = new()
        {
            Number = 1,
            NumberFallback = 1,
            Small = 1,
            SmallFallback = 1,
            SignedByte = 1,
            Word = 1,
            WordFallback = 1,
            Flag = true,
            Title = "x",
            Note = "x",
            Player = 3,
            Blob = [9, 9, 9, 9],
        };
        loaded.Message.Add("x");
        loaded.EditorLines.Add("x");
        loaded.EditorObjects.Add(1);
        loaded.Scores.Add(1);
        loaded.Flags.Add(true);
        loaded.Kids.Add(new Inner { Number = 1 });
        loaded.Made = new Inner { Number = 1 };
        loaded.Fixed.Number = 5;
        TreeReader.Read(DocumentBackend.Read(document, classValue: SampleClass, Schema, engine: "game"), objectValue: loaded, factory: new TestFactory());
        AssertSame(new Sample(), loaded);
    }

    [Fact]
    public void NonZeroFallbacksAndBoundariesRoundTrip()
    {
        Sample loaded = RoundTrip(new Sample
        {
            Number = int.MinValue,
            NumberFallback = 0,
            Small = 255,
            SmallFallback = 0,
            SignedByte = -128,
            Word = 65535,
            WordFallback = 0,
            Flag = true,
        });
        Assert.Equal(int.MinValue, loaded.Number);
        Assert.Equal(0, loaded.NumberFallback);
        Assert.Equal(255, loaded.Small);
        Assert.Equal(0, loaded.SmallFallback);
        Assert.Equal(-128, loaded.SignedByte);
        Assert.Equal(65535, loaded.Word);
        Assert.Equal(0, loaded.WordFallback);
        Assert.True(loaded.Flag);
        Sample other = RoundTrip(new Sample { Number = int.MaxValue, NumberFallback = 8, SmallFallback = 255, SignedByte = 127, WordFallback = 65535 });
        Assert.Equal(int.MaxValue, other.Number);
        Assert.Equal(8, other.NumberFallback);
        Assert.Equal(255, other.SmallFallback);
        Assert.Equal(127, other.SignedByte);
        Assert.Equal(65535, other.WordFallback);
    }

    [Fact]
    public void AnEmptyByteSpanIsOmittedAndAnAbsentValueLeavesTheSpan()
    {
        BytesProbe empty = new();
        ObjectNode node = TreeWriter.Write(empty, factory: new TestFactory());
        Assert.Null(node.Find("Blob"));
        BytesProbe kept = new() { Data = [9, 9] };
        TreeReader.Read(node, objectValue: kept, factory: new TestFactory());
        Assert.Equal([9, 9], kept.Data);
        BytesProbe wrong = new() { Data = [1, 2] };
        ConversionException mismatch = Assert.Throws<ConversionException>(() => TreeReader.Read(TreeWriter.Write(new BytesProbe { Data = [1, 2, 3, 4] }, factory: new TestFactory()), objectValue: wrong, factory: new TestFactory()));
        Assert.Equal(Codes.Range, mismatch.Diagnostic.Code);
        Assert.Equal("root.Blob", mismatch.Diagnostic.Path);
        ObjectNode shortNode = new(null, slot: null);
        shortNode.Add("Blob", new BytesNode([1, 2]));
        ConversionException size = Assert.Throws<ConversionException>(() => DocumentBackend.Write(shortNode, classValue: SampleClass, Schema, engine: "game"));
        Assert.Equal(Codes.Range, size.Diagnostic.Code);
        Assert.Equal("root.Blob", size.Diagnostic.Path);
    }

    [Fact]
    public void ALineThatHoldsCrIsStoredAsText()
    {
        Sample source = new();
        source.Message.Add("a\rb");
        JsonObject document = Write(source);
        Assert.Equal("a\rb\r\n", ((JsonString)((JsonObject)document["Message"]!)["$text"]!).Value);
    }

    [Fact]
    public void ALineWithObjectsThatHoldsCrIsRefusedAsTheConverterRefusesIt()
    {
        Sample source = new();
        source.EditorLines.Add("a\rb");
        source.EditorObjects.Add(1);
        ObjectNode node = TreeWriter.Write(source, factory: new TestFactory());
        ConversionException error = Assert.Throws<ConversionException>(() => DocumentBackend.Write(node, classValue: SampleClass, Schema, engine: "game"));
        Assert.Equal(Codes.Corrupt, error.Diagnostic.Code);
        Assert.Equal("root.Editors", error.Diagnostic.Path);
    }

    [Fact]
    public void AnUnconsumedMemberIsAnErrorWithItsPath()
    {
        Sample source = new() { SkipNote = true, Note = "kept" };
        ObjectNode node = TreeWriter.Write(new Sample { Note = "kept" }, factory: new TestFactory());
        ConversionException error = Assert.Throws<ConversionException>(() => TreeReader.Read(node, objectValue: source, factory: new TestFactory()));
        Assert.Equal(Codes.Required, error.Diagnostic.Code);
        Assert.Equal("root.Note", error.Diagnostic.Path);
        Assert.Contains("was not read", error.Diagnostic.Message, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void HasDoesNotConsumeAMember()
    {
        ObjectNode node = TreeWriter.Write(new Sample { Note = "kept" }, factory: new TestFactory());
        Sample target = new() { SkipNote = true };
        ConversionException error = Assert.Throws<ConversionException>(() => TreeReader.Read(node, objectValue: target, factory: new TestFactory()));
        Assert.Equal("root.Note", error.Diagnostic.Path);
        Assert.True(target.HadNote);
    }

    [Fact]
    public void ANestedRefusalIsSwallowedUnlessTheHandlerStops()
    {
        ObjectNode made = new(nameof(Inner), slot: null);
        made.Add("N", new IntegerNode(4, signed: true, value: 2));
        made.Add("Extra", new IntegerNode(4, signed: true, value: 1));
        ObjectNode created = new(null, slot: null);
        created.Add("Made", made);
        created.Add("Number", new IntegerNode(4, signed: true, value: 6));
        Sample continued = new() { Number = 1 };
        TreeReader.Read(created, objectValue: continued, factory: new TestFactory());
        Assert.Null(continued.Made);
        Assert.Equal(6, continued.Number);
        Sample stopped = new() { Number = 1 };
        ConversionException createdError = Assert.Throws<ConversionException>(() =>
            TreeReader.Read(created, objectValue: stopped, factory: new TestFactory(), static (_, out cont) => cont = false));
        Assert.Equal(Codes.Required, createdError.Diagnostic.Code);
        Assert.Equal("root.Made.Extra", createdError.Diagnostic.Path);
        Assert.Equal(1, stopped.Number);

        ObjectNode nested = new(null, slot: null);
        nested.Add("N", new BooleanNode(true));
        ObjectNode parent = new(null, slot: null);
        parent.Add("Fixed", nested);
        parent.Add("Number", new IntegerNode(4, signed: true, value: 6));
        Sample kept = new() { Number = 1 };
        kept.Fixed.Number = 4;
        Inner instance = kept.Fixed;
        TreeReader.Read(parent, objectValue: kept, factory: new TestFactory());
        Assert.Same(instance, kept.Fixed);
        Assert.Equal(4, kept.Fixed.Number);
        Assert.Equal(6, kept.Number);
        Sample refused = new() { Number = 1 };
        refused.Fixed.Number = 4;
        Inner refusedFixed = refused.Fixed;
        ConversionException fixedError = Assert.Throws<ConversionException>(() =>
            TreeReader.Read(parent, objectValue: refused, factory: new TestFactory(), static (_, out cont) => cont = false));
        Assert.Equal(Codes.Type, fixedError.Diagnostic.Code);
        Assert.Equal("root.Fixed.N", fixedError.Diagnostic.Path);
        Assert.Same(refusedFixed, refused.Fixed);
        Assert.Equal(4, refused.Fixed.Number);
        Assert.Equal(1, refused.Number);
    }

    // Issue 384: a load with a dropped list names each object it goes on without, by class, path
    // and message, and still goes on exactly as a load without the list.
    [Fact]
    public void ADroppedListNamesEachObjectTheLoadGoesOnWithout()
    {
        ObjectNode made = new(nameof(Inner), slot: null);
        made.Add("N", new IntegerNode(4, signed: true, value: 2));
        made.Add("Extra", new IntegerNode(4, signed: true, value: 1));
        ObjectNode fixedNode = new(null, slot: null);
        fixedNode.Add("N", new BooleanNode(true));
        ObjectNode keptKid = new(nameof(Inner), slot: 0);
        keptKid.Add("N", new IntegerNode(4, signed: true, value: 5));
        ObjectNode failedKid = new(nameof(Inner), slot: 1);
        failedKid.Add("N", new BooleanNode(false));
        ObjectNode root = new(null, slot: null);
        root.Add("Made", made);
        root.Add("Fixed", fixedNode);
        root.Add("Children", new ChildListNode([keptKid, failedKid]));
        root.Add("Number", new IntegerNode(4, signed: true, value: 6));

        List<DroppedObject> dropped = [];
        Sample recorded = new() { Number = 1 };
        Inner recordedFixed = recorded.Fixed;
        TreeReader.Read(root, objectValue: recorded, factory: new TestFactory(), dropped: dropped);
        Sample unrecorded = new() { Number = 1 };
        TreeReader.Read(root, objectValue: unrecorded, factory: new TestFactory());

        // The sample reads its children, then the created object, then the fixed one.
        Assert.Equal(["root.Children[1]", "root.Made", "root.Fixed"], dropped.Select(static item => item.Path));
        Assert.Equal([nameof(Inner), nameof(Inner), NameTable.Stored(typeof(Inner))], dropped.Select(static item => item.ClassName));
        Assert.All(dropped, static item => Assert.Equal(item.Error.Message, item.Message));
        Assert.Contains("Extra", dropped[1].Message, comparisonType: StringComparison.Ordinal);
        Assert.Equal(Codes.Type, Assert.IsType<ConversionException>(dropped[2].Error).Diagnostic.Code);
        foreach (Sample loaded in (Sample[])[recorded, unrecorded])
        {
            Assert.Null(loaded.Made);
            Assert.Equal([5], loaded.Kids.Select(static kid => kid.Number));
            Assert.Equal(6, loaded.Number);
            // The failed fixed read leaves the instance and the number it had.
            Assert.Equal(0, loaded.Fixed.Number);
        }

        Assert.Same(recordedFixed, recorded.Fixed);
        AssertSame(unrecorded, recorded);

        List<DroppedObject> stoppedList = [];
        _ = Assert.Throws<ConversionException>(() =>
            TreeReader.Read(root, objectValue: new Sample(), factory: new TestFactory(), onError: static (_, out cont) => cont = false, dropped: stoppedList));
        Assert.Empty(stoppedList);

        List<DroppedObject> clean = [];
        TreeReader.Read(TreeWriter.Write(new Sample { Number = 3 }, factory: new TestFactory()), objectValue: new Sample(), factory: new TestFactory(), dropped: clean);
        Assert.Empty(clean);

        // A created root that fails is named at the root, by the class the tree stores.
        List<DroppedObject> createdList = [];
        Assert.Null(TreeReader.ReadCreated(made, className: nameof(Inner), factory: new TestFactory(), dropped: createdList));
        DroppedObject createdRoot = Assert.Single(createdList);
        Assert.Equal("root", createdRoot.Path);
        Assert.Equal(nameof(Inner), createdRoot.ClassName);
    }

    [Fact]
    public void AnUnknownMemberIsAnErrorWithItsPath()
    {
        JsonObject document = Write(new Sample());
        _ = document.Add("Nope", new JsonInteger(1));
        ConversionException error = Assert.Throws<ConversionException>(() => DocumentBackend.Read(document, classValue: SampleClass, Schema, engine: "game"));
        Assert.Equal(Codes.UnknownMember, error.Diagnostic.Code);
        Assert.Equal("root.Nope", error.Diagnostic.Path);
        JsonObject nested = Write(new Sample());
        _ = ((JsonObject)nested["Fixed"]!).Add("Nope", new JsonInteger(1));
        ConversionException nestedError = Assert.Throws<ConversionException>(() => DocumentBackend.Read(nested, classValue: SampleClass, Schema, engine: "game"));
        Assert.Equal("root.Fixed.Nope", nestedError.Diagnostic.Path);
    }

    [Fact]
    public void ADuplicateMemberIsRefused()
    {
        JsonObject document = Write(new Sample());
        _ = document.Add("Fixed", new JsonObject());
        ConversionException error = Assert.Throws<ConversionException>(() => DocumentBackend.Read(document, classValue: SampleClass, Schema, engine: "game"));
        Assert.Equal(Codes.Duplicate, error.Diagnostic.Code);
        Assert.Equal("root.Fixed", error.Diagnostic.Path);
        ConversionException twice = Assert.Throws<ConversionException>(() => TreeWriter.Write(new Twice { Number = 1 }, factory: new TestFactory()));
        Assert.Equal(Codes.Duplicate, twice.Diagnostic.Code);
        Assert.Equal("root.Number", twice.Diagnostic.Path);
    }

    [Fact]
    public void AListLongerThanAFixedArrayRoundTrips()
    {
        Sample source = new();
        for (int i = 0; i < 300; i++)
        {
            source.Scores.Add(i - 10);
        }

        source.Scores[0] = 0;
        source.Scores[1] = int.MinValue;
        source.Scores[2] = int.MaxValue;
        source.Flags.Add(false);
        source.Flags.Add(true);
        JsonObject document = Write(source);
        Assert.Equal(300, ((JsonArray)document["Scores"]!).Items.Count);
        Assert.Equal(0, ((JsonInteger)((JsonArray)document["Scores"]!).Items[0]).Value);
        Assert.False(((JsonBoolean)((JsonArray)document["Flags"]!).Items[0]).Value);
        Assert.True(((JsonBoolean)((JsonArray)document["Flags"]!).Items[1]).Value);
        AssertSame(source, RoundTrip(source));
    }

    [Fact]
    public void ARecordThatGainsAFieldReadsTheOlderDocumentWithTheFallback()
    {
        JsonObject older = (JsonObject)JsonReader.Parse("""{"Pair":{"A":2}}""", file: "older.json");
        Sample loaded = new();
        TreeReader.Read(DocumentBackend.Read(older, classValue: SampleClass, Schema, engine: "game"), objectValue: loaded, factory: new TestFactory());
        Assert.Equal(2, loaded.PairA);
        Assert.Equal(4, loaded.PairB);
        Sample absent = new() { PairA = 9, PairB = 9 };
        TreeReader.Read(DocumentBackend.Read(new JsonObject(), classValue: SampleClass, Schema, engine: "game"), objectValue: absent, factory: new TestFactory());
        Assert.Equal(0, absent.PairA);
        Assert.Equal(4, absent.PairB);
        JsonObject written = Write(new Sample { PairA = 2, PairB = 4 });
        Assert.Equal(["A"], ((JsonObject)written["Pair"]!).Members.Select(m => m.Name).ToList());
    }

    [Fact]
    public void Version1RefusesAListAndARecordWithThePath()
    {
        FormatSchema current = FormatSchema.Current;
        SchemaClass enchantment = current.Get("TEnchantment");
        ObjectNode unknown = new(null, slot: null);
        unknown.Add("Extra", new ListNode());
        ConversionException unknownError = Assert.Throws<ConversionException>(() => DocumentBackend.Write(unknown, classValue: enchantment, schema: current, engine: "game"));
        Assert.Equal(Codes.UnknownMember, unknownError.Diagnostic.Code);
        Assert.Equal("root.Extra", unknownError.Diagnostic.Path);
        ObjectNode upkeep = new(null, slot: null);
        upkeep.Add("Upkeep", new ListNode());
        ConversionException upkeepError = Assert.Throws<ConversionException>(() => DocumentBackend.Write(upkeep, classValue: enchantment, schema: current, engine: "game"));
        Assert.Equal(Codes.Type, upkeepError.Diagnostic.Code);
        Assert.Equal("root.Upkeep", upkeepError.Diagnostic.Path);
        Assert.Equal($"Version {OwnFormat.CurrentVersion} stores a list only for a fixed integer array.", upkeepError.Diagnostic.Message);
        ObjectNode record = new(null, slot: null);
        record.Add("Extra", new RecordNode());
        ConversionException recordError = Assert.Throws<ConversionException>(() => DocumentBackend.Write(record, classValue: enchantment, schema: current, engine: "game"));
        Assert.Equal("root.Extra", recordError.Diagnostic.Path);
        Assert.Equal(Codes.UnknownMember, recordError.Diagnostic.Code);
        Assert.Equal($"Class {enchantment.Name} has no member \"Extra\".", recordError.Diagnostic.Message);
        ConversionException upkeepDocument = Assert.Throws<ConversionException>(() => DocumentBackend.Read(
            (JsonObject)JsonReader.Parse("""{"Upkeep":[1,2]}""", file: "upkeep.json"), classValue: enchantment, schema: current, engine: "game"));
        Assert.Equal("root.Upkeep", upkeepDocument.Diagnostic.Path);
        Assert.Equal($"Version {OwnFormat.CurrentVersion} stores a list only for a fixed integer array.", upkeepDocument.Diagnostic.Message);

        FormatSchema schema = Version1;
        SchemaClass classValue = schema.Get("TRefuse");
        ConversionException scores = Assert.Throws<ConversionException>(() => DocumentBackend.Read((JsonObject)JsonReader.Parse("""{"Scores":[1,2]}""", file: "list.json"), classValue, schema, engine: "game"));
        Assert.Equal("root.Scores", scores.Diagnostic.Path);
        Assert.Equal("Version 1 does not store a list.", scores.Diagnostic.Message);
        ConversionException pair = Assert.Throws<ConversionException>(() => DocumentBackend.Read((JsonObject)JsonReader.Parse("""{"Pair":{"A":1}}""", file: "record.json"), classValue, schema, engine: "game"));
        Assert.Equal("root.Pair", pair.Diagnostic.Path);
        Assert.Equal("Version 1 does not store a record.", pair.Diagnostic.Message);
        ObjectNode node = new(null, slot: null);
        node.Add("Scores", new ListNode());
        ConversionException written = Assert.Throws<ConversionException>(() => DocumentBackend.Write(node, classValue, schema, engine: "game"));
        Assert.Equal("root.Scores", written.Diagnostic.Path);
        Assert.Equal("Version 1 does not store a list.", written.Diagnostic.Message);
    }

    [Fact]
    public void Version1WritesAReferenceAsAPlainInteger()
    {
        ObjectNode node = new(null, slot: null);
        node.Add("Upkeep", new ReferenceNode("player-slot", key: 4));
        JsonObject document = DocumentBackend.Write(node, classValue: FormatSchema.Current.Get("TEnchantment"), schema: FormatSchema.Current, engine: "game");
        Assert.Equal(4, ((JsonInteger)document["Upkeep"]!).Value);
        ObjectNode read = DocumentBackend.Read(document, classValue: FormatSchema.Current.Get("TEnchantment"), schema: FormatSchema.Current, engine: "game");
        _ = Assert.IsType<IntegerNode>(read.Find("Upkeep"));
        ReferenceProbe probe = new();
        TreeReader.Read(node, objectValue: probe, factory: new TestFactory());
        Assert.Equal(4, probe.Key);
        ReferenceProbe fromDocument = new();
        TreeReader.Read(read, objectValue: fromDocument, factory: new TestFactory());
        Assert.Equal(4, fromDocument.Key);
    }

    private static JsonObject Write(Sample sample)
        => DocumentBackend.Write(TreeWriter.Write(sample, factory: new TestFactory()), classValue: SampleClass, Schema, engine: "game");

    [Theory]
    [InlineData("Byte", 300)]
    [InlineData("RawByte", 300)]
    [InlineData("SByte", 300)]
    [InlineData("RawSByte", 300)]
    [InlineData("UInt16", 70_000)]
    [InlineData("Int16", 40_000)]
    [InlineData("UInt32", -1)]
    public void NarrowReadersRefuseValuesOutsideTheirModelType(string member, long value)
    {
        ObjectNode node = new(null, slot: null);
        int width = member is "UInt16" or "Int16" ? 2 : member == "UInt32" ? 4 : 1;
        bool signed = member is "SByte" or "RawSByte" or "Int16";
        node.Add("Value", new IntegerNode(width, signed, value));
        ConversionException error = Assert.Throws<ConversionException>(() => TreeReader.Read(
            node, objectValue: new NarrowProbe(member), factory: new TestFactory()));
        Assert.Equal(Codes.Range, error.Diagnostic.Code);
        Assert.Equal("root.Value", error.Diagnostic.Path);
        Assert.Equal(value.ToString(System.Globalization.CultureInfo.InvariantCulture), error.Diagnostic.Value);
        Assert.True(error.Data[TreeErrors.NarrowModelDataKey] is true);
    }

    [Theory]
    [InlineData("Byte", 300)]
    [InlineData("SByte", 300)]
    [InlineData("UInt16", 70_000)]
    [InlineData("Int16", 40_000)]
    [InlineData("UInt32", -1)]
    public void ListItemReadersRefuseValuesOutsideTheirModelType(string member, long value)
    {
        int width = member is "UInt16" or "Int16" ? 2 : member == "UInt32" ? 4 : 1;
        bool signed = member is "SByte" or "Int16";
        ItemSlot slot = new(new IntegerNode(width, signed, value), loading: true, factory: null!, path: DocumentNodePath.Root);
        ConversionException error = Assert.Throws<ConversionException>(() => _ = member switch
        {
            "Byte" => slot.Byte(0),
            "SByte" => slot.SByte(0),
            "UInt16" => slot.UInt16(0),
            "Int16" => slot.Int16(0),
            "UInt32" => unchecked((int)slot.UInt32(0u)),
            _ => throw new InvalidOperationException(member),
        });
        Assert.Equal(Codes.Range, error.Diagnostic.Code);
        Assert.Equal("root", error.Diagnostic.Path);
        Assert.Equal(value.ToString(System.Globalization.CultureInfo.InvariantCulture), error.Diagnostic.Value);
    }

    private static Sample RoundTrip(Sample sample)
    {
        Sample loaded = new();
        TreeReader.Read(DocumentBackend.Read(Write(sample), classValue: SampleClass, Schema, engine: "game"), objectValue: loaded, factory: new TestFactory());
        return loaded;
    }

    private static Sample Full()
    {
        Sample sample = new()
        {
            Number = int.MinValue,
            NumberFallback = 8,
            Small = 255,
            SmallFallback = 1,
            SignedByte = 127,
            Word = 65535,
            WordFallback = 10,
            Flag = true,
            Title = "Jörg",
            Note = "seen",
            Player = 4,
            Blob = [0x0A, 0x0B, 0x0C, 0x0D],
            PairA = 1,
            PairB = 5,
            Made = new Inner { Number = 5 },
        };
        sample.Message.Add("one");
        sample.Message.Add("two");
        sample.EditorLines.Add("");
        sample.EditorObjects.Add(0);
        sample.EditorLines.Add("Gate");
        sample.EditorObjects.Add(4);
        sample.Scores.Add(0);
        sample.Scores.Add(int.MaxValue);
        sample.Flags.Add(false);
        sample.Flags.Add(true);
        sample.Kids.Add(new Inner { Number = 1 });
        sample.Kids.Add(new Inner());
        return sample;
    }

    private static void AssertSame(Sample expected, Sample actual)
    {
        Assert.Equal(expected.Number, actual.Number);
        Assert.Equal(expected.NumberFallback, actual.NumberFallback);
        Assert.Equal(expected.Small, actual.Small);
        Assert.Equal(expected.SmallFallback, actual.SmallFallback);
        Assert.Equal(expected.SignedByte, actual.SignedByte);
        Assert.Equal(expected.Word, actual.Word);
        Assert.Equal(expected.WordFallback, actual.WordFallback);
        Assert.Equal(expected.Flag, actual: actual.Flag);
        Assert.Equal(expected.Title, actual.Title);
        Assert.Equal(expected.Note, actual.Note);
        Assert.Equal(expected.Player, actual.Player);
        Assert.Equal(expected.Blob, actual.Blob);
        Assert.Equal(expected.PairA, actual.PairA);
        Assert.Equal(expected.PairB, actual.PairB);
        Assert.Equal(expected.Message, actual.Message);
        Assert.Equal(expected.EditorLines, actual.EditorLines);
        Assert.Equal(expected.EditorObjects, actual.EditorObjects);
        Assert.Equal(expected.Scores, actual.Scores);
        Assert.Equal(expected.Flags, actual.Flags);
        Assert.Equal(expected.Kids.Select(k => k.Number).ToList(), [.. actual.Kids.Select(k => k.Number)]);
        Assert.Equal(expected.Made is Inner made ? made.Number : -1, actual.Made is Inner loaded ? loaded.Number : -1);
        Assert.Equal(expected.Fixed.Number, actual.Fixed.Number);
    }

    private sealed class Inner : IPersistable
    {
        public int Number { get; set; }

        public void Persist(IPersister persister) => Number = persister.Int32("N", Number);
    }

    private sealed class Sample : IPersistable
    {
        public int Number { get; set; }
        public int NumberFallback { get; set; } = 7;
        public byte Small { get; set; }
        public byte SmallFallback { get; set; } = 3;
        public sbyte SignedByte { get; set; }
        public ushort Word { get; set; }
        public ushort WordFallback { get; set; } = 9;
        public bool Flag { get; set; }
        public string Title { get; set; } = "";
        public string Note { get; set; } = "";
        public int Player { get; set; }

        public byte[] Blob { get; init; } = new byte[4];

        public int PairA { get; set; }
        public int PairB { get; set; } = 4;

        public bool SkipNote { get; init; }
        public bool HadNote { get; private set; }

        public Inner Fixed { get; } = new();

        public IPersistable? Made { get; set; }

        public List<string> Message { get; } = [];
        public List<string> EditorLines { get; } = [];
        public List<int> EditorObjects { get; } = [];
        public List<int> Scores { get; } = [];
        public List<bool> Flags { get; } = [];
        public List<Inner> Kids { get; } = [];

        public void Persist(IPersister persister)
        {
            if (persister.Loading)
            {
                Kids.Clear();
            }

            Player = persister.Reference("Player", domain: "player-slot", key: Player);
            persister.List("Flags", items: Flags, transfer: FlagItem);
            persister.List("Scores", items: Scores, transfer: ScoreItem);
            persister.Record("Pair", body: WritePair);
            persister.Children("Children", children: new KidList(Kids));
            Made = persister.Created("Made", Made);
            persister.Object("Fixed", Fixed);
            persister.Bytes("Blob", data: Blob);
            persister.LinesWithObjects("Editors", lines: EditorLines, objects: EditorObjects);
            persister.Lines("Message", lines: Message);
            Title = persister.String("Title", Title);
            Flag = persister.Boolean("Flag", value: Flag);
            WordFallback = (ushort)persister.UInt16("WordFallback", WordFallback, fallback: 9);
            Word = (ushort)persister.UInt16("Word", Word);
            SignedByte = (sbyte)persister.SByte("SignedByte", SignedByte);
            SmallFallback = checked((byte)persister.Byte("SmallFallback", SmallFallback, fallback: 3));
            Small = checked((byte)persister.Byte("Small", Small));
            NumberFallback = persister.Int32("NumberFallback", NumberFallback, fallback: 7);
            Number = persister.Int32("Number", Number);
            if (SkipNote)
            {
                HadNote = persister.Has("Note");
            }
            else
            {
                Note = persister.String("Note", Note);
            }
        }

        private void WritePair(IPersister record)
        {
            PairB = record.Int32("B", PairB, fallback: 4);
            PairA = record.Int32("A", PairA);
        }

        private static int ScoreItem(IItemSlot slot, int value) => slot.Int32(value);

        private static bool FlagItem(IItemSlot slot, bool value) => slot.Boolean(value);
    }

    private sealed class KidList(List<Inner> kids) : IChildCollection
    {
        public int Count => kids.Count;

        public IPersistable Get(int index) => kids[index];

        public bool IsStored(int index) => true;

        public int Slot(int index) => index;

        public bool KeepIndex => false;

        public void Attach(IPersistable child)
        {
        }

        public void Place(int slot, IPersistable child) => kids.Add((Inner)child);
    }

    private sealed class NarrowProbe(string member) : IPersistable
    {
        public void Persist(IPersister persister)
        {
            _ = member switch
            {
                "Byte" => persister.Byte("Value", value: 0),
                "RawByte" => persister.RawByte("Value", value: 0),
                "SByte" => persister.SByte("Value", value: 0),
                "RawSByte" => persister.RawSByte("Value", value: 0),
                "UInt16" => persister.UInt16("Value", value: 0),
                "Int16" => persister.Int16("Value", value: 0),
                "UInt32" => unchecked((int)persister.UInt32("Value", value: 0u)),
                _ => throw new InvalidOperationException(member),
            };
        }
    }

    private sealed class BytesProbe : IPersistable
    {
        public byte[] Data { get; init; } = [];

        public void Persist(IPersister persister) => persister.Bytes("Blob", Data);
    }

    private sealed class Twice : IPersistable
    {
        public int Number { get; set; }

        public void Persist(IPersister persister)
        {
            Number = persister.Int32("Number", Number);
            Number = persister.Int32("Number", Number);
        }
    }

    private sealed class ReferenceProbe : IPersistable
    {
        public int Key { get; private set; }

        public void Persist(IPersister persister) => Key = persister.Reference("Upkeep", domain: "player-slot", Key);
    }

    private sealed class TestFactory : IPersistableFactory
    {
        public string ClassName(IPersistable objectValue) => NameTable.Stored(objectValue.GetType());

        public IPersistable Create(string className)
        {
            return NameTable.Names(typeof(Inner), name: className)
                ? new Inner()
                : NameTable.Names(typeof(Sample), name: className)
                ? (IPersistable)new Sample()
                : throw new InvalidOperationException($"The test factory has no class {className}.");
        }
    }
}
