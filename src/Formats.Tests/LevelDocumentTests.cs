using System.Text;
using Aow.Formats.Json;
using Aow.Formats.Mapping;
using Aow.Formats.Schema;
using Aow.Formats.Tree;

namespace Aow.Formats.Tests;

/// <summary>
/// The cells of a map level in a document (own-formats.md 2.3, levels): the layers with their
/// legends, the pictures of what the players explored, the things, and the move marks that the
/// document leaves out.
/// </summary>
public sealed class LevelDocumentTests
{
    private const string Level = """
        {
          "Width": 3,
          "Height": 2,
          "HexLevel": 1,
          "Ground": {
            "Legend": {
              "H0a": {"$class": "Hex", "ResourceId": 10},
              "H0b": {"$class": "Hex", "ResourceId": 11},
              "W00": {"$class": "WaterHex"}
            },
            "Rows": [
              "W00 H0a H0a",
              "H0b H0a ."
            ]
          },
          "Cover": {
            "Legend": {
              "M07": {"$class": "MountainMapObject", "ResourceId": 7},
              "T7ps": {"$class": "Terrain", "ResourceId": 10000},
              "T8ps": {"$class": "Terrain", "ResourceId": 11296}
            },
            "Rows": [
              ".    M07  T7ps",
              "T8ps M07  ."
            ]
          },
          "Roads": {
            "Legend": {
              "R01": {"$class": "Road", "ResourceId": 1}
            },
            "Rows": [
              ".   .   R01",
              ".   .   ."
            ]
          },
          "Explored": {
            "Player[1]": [
              "##.",
              "..."
            ],
            "Player[12]": [
              "...",
              "..#"
            ]
          },
          "Viewed": [
            "#..",
            "..."
          ],
          "Things": [
            {
              "$class": "City",
              "At": [0, 0],
              "Name": "Home"
            },
            {
              "$class": "MountainMapObject",
              "At": [1, 1],
              "ResourceId": 7
            },
            {
              "$class": "Road",
              "At": [1, 1],
              "ResourceId": 1
            }
          ]
        }

        """;

    private static readonly FormatSchema s_schema = FormatSchema.Current;

    private static JsonObject Parse(string text) => (JsonObject)JsonReader.Parse(Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\n")), file: "level.json");

    private static ObjectNode Read(JsonObject document, string className = "MapLevel", FormatSchema? schema = null)
        => DocumentBackend.Read(document, classValue: (schema ?? s_schema).Get(className), schema: schema ?? s_schema, engine: "game", file: "level.json");

    private static JsonObject Write(ObjectNode node, string className = "MapLevel", FormatSchema? schema = null)
        => DocumentBackend.Write(node, classValue: (schema ?? s_schema).Get(className), schema: schema ?? s_schema, engine: "game");

    private static string Text(JsonObject document) => JsonWriter.ToText(document);

    private static FormatDiagnostic Refusal(string text, string className = "MapLevel")
        => Assert.Throws<ConversionException>(() => Read(Parse(text), className)).Diagnostic;

    /// <summary>The objects of a cell from the bottom, as class and number.</summary>
    private static string Cell(ObjectNode level, int x, int y)
    {
        GridNode grid = (GridNode)level.Find("Fields")!;
        SequenceNode? sprites = (SequenceNode?)grid.Fields[(y * grid.Width) + x].Find("HexSpriteList");
        return string.Join(' ', values: (sprites?.Items ?? []).Select(static sprite => sprite is ObjectNode node ? $"{node.ClassName}:{(node.Find("ResourceId") as IntegerNode)?.Value ?? 0}" : "nil"));
    }

    private static long Flags(ObjectNode level, int x, int y)
    {
        GridNode grid = (GridNode)level.Find("Fields")!;
        return (grid.Fields[(y * grid.Width) + x].Find("FieldFlags") as IntegerNode)?.Value ?? 0;
    }

    private static string Marks(ObjectNode level)
    {
        GridNode grid = (GridNode)level.Find("Fields")!;
        return string.Join('/', values: Enumerable.Range(0, count: grid.Height).Select(y => string.Concat(Enumerable.Range(0, count: grid.Width).Select(x => Flags(level, x, y) >> 13))));
    }

    /// <summary>
    /// The level has an object that lies out of the order of the layers, a cell with nothing on it
    /// and two kinds whose codes are the same with two digits.
    /// </summary>
    [Fact]
    public void ALevelIsWrittenAsItsLayersPicturesAndThings()
    {
        ObjectNode level = Read(Parse(Level));
        Assert.Equal("WaterHex:0 City:0", Cell(level, x: 0, y: 0));
        Assert.Equal("Hex:10 MountainMapObject:7", Cell(level, x: 1, y: 0));
        Assert.Equal("Hex:10 Terrain:10000 Road:1", Cell(level, x: 2, y: 0));
        Assert.Equal("Hex:10 MountainMapObject:7 MountainMapObject:7 Road:1", Cell(level, x: 1, y: 1));
        Assert.Equal("", Cell(level, x: 2, y: 1));
        Assert.Equal([0x1001 | 0x6000, 1, 0, 0, 0, 0x800], from y in Enumerable.Range(0, count: 2) from x in Enumerable.Range(0, count: 3) select Flags(level, x, y));
        Assert.Equal(Level.ReplaceLineEndings("\n"), Text(Write(level)));
    }

    [Fact]
    public void ALevelGoesThroughTheOriginalImage()
    {
        SchemaClass classValue = s_schema.Get("MapLevel");
        ObjectNode level = Read(Parse(Level));
        ObjectNode stored = OriginalBackend.Read(OriginalBackend.Write(level, classValue, s_schema, engine: "game"), classValue, s_schema, engine: "game");
        Assert.True(stored.ValueEquals(level));
        Assert.Equal(Level.ReplaceLineEndings("\n"), Text(Write(stored)));
    }

    [Fact]
    public void ALevelWithNothingIsAnEmptyObject()
    {
        ObjectNode level = Read(Parse("""{"Width":2,"Height":1}"""));
        Assert.Equal(2, ((GridNode)level.Find("Fields")!).Fields.Count);
        Assert.Equal("""{"Width":2,"Height":1}""", JsonWriter.ToMinimalText(Write(level)));
    }

    /// <summary>A map object without a class that the game knows by its number is a kind as any other.</summary>
    [Fact]
    public void AnUnknownNumberIsAKind()
    {
        const string Text = """{"Width":1,"Height":1,"Ground":{"Legend":{"H7f":{"$class":"Hex","ResourceId":-1953719669}},"Rows":["H7f"]}}""";
        ObjectNode level = Read(Parse(Text));
        Assert.Equal("Hex:-1953719669", Cell(level, x: 0, y: 0));
        string written = JsonWriter.ToMinimalText(Write(level));
        Assert.Equal("Hex:-1953719669", Cell(Read(Parse(written)), x: 0, y: 0));
    }

    // Edits by hand.
    [Fact]
    public void AChangedCodeChangesTheCell()
    {
        ObjectNode level = Read(Parse(Level.Replace("\"H0b H0a .\"", "\"H0a   W00\\t H0b\"")));
        Assert.Equal("Hex:10 Terrain:11296", Cell(level, x: 0, y: 1));
        Assert.Equal("WaterHex:0 MountainMapObject:7 MountainMapObject:7 Road:1", Cell(level, x: 1, y: 1));
        Assert.Equal("Hex:11", Cell(level, x: 2, y: 1));
        Assert.Contains("\"H0a W00 H0b\"", Text(Write(level)), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void ANewKindWithACodeOfThePersonIsAccepted()
    {
        string text = Level.Replace("\"W00\": {\"$class\": \"WaterHex\"}", "\"W00\": {\"$class\": \"WaterHex\"}, \"swamp\": {\"$class\": \"Hex\", \"ResourceId\": 99}").Replace("\"W00 H0a H0a\"", "\"swamp swamp H0a\"");
        ObjectNode level = Read(Parse(text));
        Assert.Equal("Hex:99 City:0", Cell(level, x: 0, y: 0));
        Assert.Contains("\"H2r H2r H0a\"", Text(Write(level)), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void ACodeOutsideTheLegendIsRefusedAtItsColumn()
    {
        FormatDiagnostic refusal = Refusal(Level.Replace("\"H0b H0a .\"", "\"H0b Q1 .\""));
        Assert.Equal((Codes.Legend, "root.Ground.Rows[1]", "Q1"), (refusal.Code, refusal.Path, refusal.Value));
        Assert.StartsWith("Cell [1, 1] of Ground", refusal.Message, comparisonType: StringComparison.Ordinal);
        Assert.Equal((13, 12), (refusal.Span.Line, refusal.Span.Column));
    }

    [Theory]
    [InlineData("\"H0b H0a .\"", "\"H0b H0a\"", Codes.Dimensions, "root.Ground.Rows[1]")]
    [InlineData("\"H0b H0a .\"", "\"H0b H0a . .\"", Codes.Dimensions, "root.Ground.Rows[1]")]
    [InlineData("\"H0b H0a .\"", "\"\"", Codes.Dimensions, "root.Ground.Rows[1]")]
    [InlineData("\"H0b H0a .\"", "3", Codes.Type, "root.Ground.Rows[1]")]
    [InlineData("\"W00 H0a H0a\",", "", Codes.Dimensions, "root.Ground.Rows")]
    [InlineData("\"##.\"", "\"##\"", Codes.Dimensions, "root.Explored.Player[1][0]")]
    [InlineData("\"##.\"", "\"#x.\"", Codes.Legend, "root.Explored.Player[1][0]")]
    [InlineData("\"Player[12]\"", "\"Player[13]\"", Codes.UnknownMember, "root.Explored.Player[13]")]
    [InlineData("\"H0b\":", "\"H-b\":", Codes.Legend, "root.Ground.Legend.H-b")]
    [InlineData("\"H0b\":", "\"H0a\":", Codes.Duplicate, null)]
    [InlineData("{\"$class\": \"WaterHex\"}", "{\"$class\": \"Road\"}", Codes.ClassFamily, "root.Ground.Legend.W00")]
    [InlineData("{\"$class\": \"WaterHex\"}", "{\"$class\": \"City\"}", Codes.ClassFamily, "root.Ground.Legend.W00")]
    [InlineData("{\"$class\": \"WaterHex\"}", "{\"$class\": \"NoSuchHex\"}", Codes.UnknownClass, "root.Ground.Legend.W00")]
    [InlineData("{\"$class\": \"WaterHex\"}", "{\"ResourceId\": 4}", Codes.MissingMember, "root.Ground.Legend.W00")]
    [InlineData("{\"$class\": \"WaterHex\"}", "{\"$class\": \"WaterHex\", \"HexX\": 1}", Codes.UnknownMember, "root.Ground.Legend.W00.HexX")]
    [InlineData("\"Roads\": {", "\"Roads\": {\"Name\": 1,", Codes.UnknownMember, "root.Roads.Name")]
    [InlineData("\"Rows\": [\r\n      \".   .   R01\"", "\"Row\": [\".   .   R01\"", Codes.UnknownMember, "root.Roads.Row")]
    public void AnEditThatDoesNotFitIsRefused(string text, string replacement, string code, string? path)
    {
        string level = Level.ReplaceLineEndings("\n");
        text = text.ReplaceLineEndings("\n");
        Assert.Contains(text, level, comparisonType: StringComparison.Ordinal);
        int at = level.IndexOf(text, comparisonType: StringComparison.Ordinal);
        ConversionException error = Assert.Throws<ConversionException>(() => Read(Parse(level[..at] + replacement + level[(at + text.Length)..])));
        Assert.Equal((code, path), (error.Diagnostic.Code, error.Diagnostic.Path));
    }

    /// <summary>A person who changes the size of a level changes each row too. A message names the first one that does not fit.</summary>
    [Theory]
    [InlineData("\"Width\": 3", "\"Width\": 4", "root.Ground.Rows[0]")]
    [InlineData("\"Height\": 2", "\"Height\": 3", "root.Ground.Rows")]
    public void AnotherSizeOfTheLevelIsRefused(string text, string replacement, string path)
    {
        FormatDiagnostic refusal = Refusal(Level.Replace(text, replacement));
        Assert.Equal((Codes.Dimensions, path), (refusal.Code, refusal.Path));
    }

    /// <summary>The code of a kind follows from the kinds of the layer. Kinds that share it take one more digit.</summary>
    [Fact]
    public void TheCodesOfALayerDiffer()
    {
        // 5, 5 + 36 * 36 and 5 + 36 * 36 * 36 end in the same two digits, and the first and the last in the same three.
        string[] kinds = [.. new[] { 5, 1301, 46_661, 7 }.Select(static (number, i) => $$"""  "k{{i}}": {"$class": "Hex", "ResourceId": {{number}}}""")];
        string text = $$$"""{"Width":4,"Height":1,"Ground":{"Legend":{ {{{string.Join(',', value: kinds)}}} },"Rows":["k0 k1 k2 k3"]}}""";
        JsonObject ground = (JsonObject)Write(Read(Parse(text)))["Ground"]!;
        Assert.Equal(["H0005", "H07", "H105", "H1005"], ((JsonObject)ground["Legend"]!).Members.Select(static kind => kind.Name));
        Assert.Equal("H0005 H105  H1005 H07", ((JsonString)((JsonArray)ground["Rows"]!).Items[0]).Value);
    }

    // Move marks.
    private static string Thing(string className, int x, int y, long resourceId)
        => $$$"""{"$class":"{{{className}}}","At":[{{{x}}},{{{y}}}],"ResourceId":{{{resourceId}}}}""";

    /// <summary>A document without <c>$original</c> gets the marks that the load of the game sets.</summary>
    [Theory]
    [InlineData("Mine", 2, 2, 0, "00000/00000/00300/00000/00000")]
    [InlineData("Ruin", 2, 2, 0, "00000/00000/00000/00000/00000")]
    [InlineData("City", 2, 2, 22, "00000/00000/00300/00000/00000")]
    [InlineData("City", 2, 2, 57, "00000/00030/00300/00000/00000")]
    [InlineData("City", 2, 2, 59, "00000/03330/00300/00000/00000")]
    [InlineData("City", 1, 2, 59, "00000/03000/33300/00000/00000")]
    [InlineData("City", 1, 2, 63, "00000/00000/33000/30000/00000")]
    [InlineData("City", 4, 0, 64, "00003/00000/00000/00000/00000")]
    [InlineData("Cave", 0, 4, 0, "00000/00000/00000/00000/40000")]
    [InlineData("Teleport", 4, 0, 0, "00004/00000/00000/00000/00000")]
    [InlineData("HexBridge", 2, 2, 0, "00000/04440/04040/00400/00000")]
    [InlineData("HexBridge", 1, 2, 0, "00000/04000/40400/44400/00000")]
    [InlineData("Fire", 3, 3, 0, "00000/00000/00000/00010/00000")]
    [InlineData("PoisonCloud", 2, 2, 0, "01110/11111/11111/11111/00100")]
    public void TheMarksOfAThingAreComputed(string className, int x, int y, long resourceId, string marks)
    {
        string text = $$"""{"Width":5,"Height":5,"Things":[{{Thing(className, x, y, resourceId)}}]}""";
        ObjectNode level = Read(Parse(text));
        Assert.Equal(marks, Marks(level));
        Assert.DoesNotContain("MoveMarks", Text(Write(level)), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void AMarkThatTheObjectsDoNotGiveIsResidue()
    {
        const string Marks = """{"Width":3,"Height":1,"Viewed":["#.."],"Things":[{"$class":"Mine","At":[0,0]}],"$original":{"Fields":{"MoveMarks":["01z"]}}}""";
        ObjectNode level = Read(Parse(Marks));
        Assert.Equal([0x1000, 0x2000, 0], Enumerable.Range(0, count: 3).Select(x => Flags(level, x, y: 0)));
        Assert.NotNull(((GridNode)level.Find("Fields")!).Fields[2].Find("FieldFlags"));
        Assert.Equal(Marks, JsonWriter.ToMinimalText(Write(level)));

        // The document without the residue loads with the marks of its objects.
        JsonObject document = Parse(Marks);
        Assert.True(document.Remove("$original"));
        Assert.Equal([0x7000, 0, 0], Enumerable.Range(0, count: 3).Select(x => Flags(Read(document), x, y: 0)));
    }

    /// <summary>The picture of the marks is from before a person changed the size of the level. It says nothing about the new cells.</summary>
    [Fact]
    public void MarksOfAnotherSizeAreIgnored()
        => Assert.Equal("30", Marks(Read(Parse("""{"Width":2,"Height":1,"Things":[{"$class":"Mine","At":[0,0]}],"$original":{"Fields":{"MoveMarks":["01z"]}}}"""))));

    [Theory]
    [InlineData("""{"Fields":{"MoveMarks":["0x"]}}""", Codes.Legend, "root.$original.Fields.MoveMarks")]
    [InlineData("""{"Fields":{"MoveMarks":["08"]}}""", Codes.Legend, "root.$original.Fields.MoveMarks")]
    [InlineData("""{"Fields":[]}""", Codes.Type, "root.$original.Fields")]
    [InlineData("""{"Ground":1}""", Codes.UnknownMember, "root.$original.Ground")]
    public void AMalformedResidueIsRefused(string original, string code, string path)
    {
        FormatDiagnostic refusal = Refusal($$"""{"Width":2,"Height":1,"$original":{{original}}}""");
        Assert.Equal((code, path), (refusal.Code, refusal.Path));
    }

    /// <summary>A map of the combat has no layers. The objects of each cell are a list in its row.</summary>
    [Fact]
    public void ALevelWithoutLayersListsItsCells()
    {
        const string Text = """{"Width":2,"Height":1,"Explored":{"Player[2]":[".#"]},"Cells":[[[{"$class":"Hex","ResourceId":3},{"$class":"CityWall","ResourceId":9}],[]]],"$original":{"Fields":{"MoveMarks":["0."]}}}""";
        ObjectNode level = Read(Parse(Text), className: "CombatMapLevel");
        Assert.Equal("Hex:3 CityWall:9", Cell(level, x: 0, y: 0));
        Assert.Equal((0, 2), (Flags(level, x: 0, y: 0), Flags(level, x: 1, y: 0)));
        Assert.Equal(Text, JsonWriter.ToMinimalText(Write(level, className: "CombatMapLevel")));
    }

    // The levels of a map.
    private static ObjectNode ReadMap(string levels) => Read(Parse($$"""{"Width":1,"Height":1,"Levels":{{levels}}}"""), className: "MapContainer");

    [Fact]
    public void ALevelHasANameAndLeavesOutTheUsualClass()
    {
        ObjectNode map = ReadMap("""{"Underground":{"$class":"MapLevel","Viewed":["#"]},"Surface":{"$class":"CombatMapLevel"}}""");
        Assert.Equal(["CombatMapLevel", "MapLevel"], ((ChildListNode)map.Find("Children")!).Children.Select(static level => level.ClassName));
        Assert.Equal("""{"Width":1,"Height":1,"Levels":{"Surface":{"$class":"CombatMapLevel"},"Underground":{"Viewed":["#"]}}}""", JsonWriter.ToMinimalText(Write(map, className: "MapContainer")));
    }

    [Theory]
    [InlineData("""{"Underground":{}}""", Codes.Slot, "root.Levels.Underground")]
    [InlineData("""{"Surface":{},"Depths":{}}""", Codes.Slot, "root.Levels.Depths")]
    [InlineData("""{"Surface":{},"Sky":{}}""", Codes.UnknownMember, "root.Levels.Sky")]
    [InlineData("""{"Surface":{"$class":"City"}}""", null, null)]
    [InlineData("""[{}]""", Codes.Type, "root.Levels")]
    public void AnotherListOfLevelsIsRefused(string levels, string? code, string? path)
    {
        if (code is null)
        {
            // The content rules of the game refuse a child of another class.
            _ = ReadMap(levels);
            return;
        }

        FormatDiagnostic refusal = Assert.Throws<ConversionException>(() => ReadMap(levels)).Diagnostic;
        Assert.Equal((code, path), (refusal.Code, refusal.Path));
    }

    /// <summary>
    /// A class names its layer, and a level names its layers. So a class that another schema adds
    /// goes to a layer without a change of the reader.
    /// </summary>
    [Fact]
    public void AClassOfAnotherSchemaGoesToItsLayer()
    {
        JsonObject root = Parse(Encoding.UTF8.GetString(SchemaText()));
        JsonArray classes = (JsonArray)root["classes"]!;
        _ = classes.Add(Parse("""{"name":"LavaHex","parent":"AbstractHexagon","id":900001,"engines":["game"],"properties":[]}"""))
            .Add(Parse("""{"name":"Cloud","parent":"MapObject","id":900002,"engines":["game"],"layer":"Sky","moveMarks":{"marks":["MoveOn"],"hexes":[0]},"properties":[]}"""))
            .Add(Parse("""{"name":"SkyLevel","parent":"MapLevel","id":900003,"engines":["game"],"layers":["Ground","Cover","Roads","Sky"],"properties":[]}"""));
        FormatSchema schema = FormatSchema.Load(JsonWriter.ToUtf8(root), file: "mod.json");
        const string Text = """{"Width":2,"Height":1,"Ground":{"Legend":{"L05":{"$class":"LavaHex","ResourceId":5}},"Rows":["L05 L05"]},"Sky":{"Legend":{"C02":{"$class":"Cloud","ResourceId":2}},"Rows":[".   C02"]}}""";
        ObjectNode level = Read(Parse(Text), className: "SkyLevel", schema);
        Assert.Equal("LavaHex:5 Cloud:2", Cell(level, x: 1, y: 0));
        Assert.Equal("02", Marks(level));
        Assert.Equal(Text, JsonWriter.ToMinimalText(Write(level, className: "SkyLevel", schema)));
    }

    /// <summary>
    /// A save has three names for the levels of a map. An original with a fourth level is refused
    /// when it is opened, and so is the map in memory that a network host sent.
    /// </summary>
    [Fact]
    public void AnOriginalWithAFourthLevelIsRefusedWhenItIsOpened()
    {
        ObjectNode root = Read(Parse("""{"Map":{"Width":1,"Height":1,"Levels":{"Surface":{},"Underground":{},"Depths":{}}}}"""), className: "StrategicMap");
        ObjectNode map = ((ChildListNode)root.Find("Children")!).Children[0];
        IReadOnlyList<ObjectNode> levels = ((ChildListNode)map.Find("Children")!).Children;
        byte[] three = GameBoundary.WriteImage(root, className: "StrategicMap", use: GameProfile.WorldMap);
        Assert.Null(GameBoundary.PrepareLoad(three, fileName: "three.hsm", use: GameProfile.WorldMap, validators: []).Report.Error);
        Assert.NotNull(GameBoundary.ReadImageTree(three, use: GameProfile.WorldMap));

        ObjectNode fourth = With(levels[2], slot: 3, name: "HexLevel", value: new IntegerNode(width: 1, signed: false, value: 3));
        ObjectNode larger = With(With(map, map.Slot, name: "LevelCount", value: new IntegerNode(width: 1, signed: false, value: 4)), map.Slot, name: "Children", value: new ChildListNode([.. levels, fourth]));
        ObjectNode withFour = With(root, slot: null, name: "Children", value: new ChildListNode([larger]));
        byte[] four = GameBoundary.WriteImage(withFour, className: "StrategicMap", use: GameProfile.WorldMap);
        FormatDiagnostic opened = GameBoundary.PrepareLoad(four, fileName: "four.hsm", use: GameProfile.WorldMap, validators: []).Report.Error!;
        FormatDiagnostic sent = Assert.Throws<ConversionException>(() => GameBoundary.ReadImageTree(four, use: GameProfile.WorldMap)).Diagnostic;
        Assert.Equal((Codes.Range, "A map has at most three levels.", "root.Map.Levels[3]", "3"), (opened.Code, opened.Message, opened.Path, opened.Value));
        Assert.Equal((opened.Code, opened.Message, opened.Path, opened.Value), (sent.Code, sent.Message, sent.Path, sent.Value));

        // A tree in memory with a fourth level has the same refusal at a save.
        FormatDiagnostic saved = Assert.Throws<ConversionException>(() => Write(withFour, className: "StrategicMap")).Diagnostic;
        Assert.Equal((opened.Code, opened.Message), (saved.Code, saved.Message));

        static ObjectNode With(ObjectNode source, int? slot, string name, TreeValue value)
        {
            ObjectNode copy = new(source.ClassName, slot);
            foreach ((string member, TreeValue old) in source.Members)
            {
                copy.Add(member, member == name ? value : old);
            }

            return copy;
        }
    }

    /// <summary>The limit of the message and of the content rule is the number of the names in the schema.</summary>
    [Fact]
    public void TheLevelsOfAMapHaveAsManyNamesAsTheLimitSays()
    {
        SchemaClass map = FormatSchema.Current.Get("MapContainer");
        Assert.Equal((null, MapLevels.TooMany), (map.Slots.Refusal(MapLevels.MaximumCount - 1, ownerClass: map), map.Slots.Refusal(MapLevels.MaximumCount, ownerClass: map)));
    }

    /// <summary>
    /// Kinds of classes whose names differ only in signs that a code does not have. Each gets a code
    /// of its own, whatever kinds stand beside it, and the reader takes the codes.
    /// </summary>
    [Fact]
    public void ClassesThatDifferInASignHaveDifferentCodes()
    {
        (string Name, string Code)[] kinds =
        [
            ("Foo.Bar", "FooBar0000005X0003002EX"),
            ("FooBar", "FooBar0000005"),
            ("Foo_Bar", "FooBar0000005X0003005FX"),
            ("Fo.oBar", "FooBar0000005X0002002EX"),
            ("_.", "0000005X0000005F0001002EX"),
            ("._", "0000005X0000002E0001005FX"),
            ("_Ground", "G05"),
        ];
        JsonObject root = Parse(Encoding.UTF8.GetString(SchemaText()));
        JsonArray classes = (JsonArray)root["classes"]!;
        for (int i = 0; i < kinds.Length; i++)
        {
            _ = classes.Add(Parse($$"""{"name":"{{kinds[i].Name}}","parent":"AbstractHexagon","id":{{900_001 + i}},"engines":["game"],"properties":[]}"""));
        }

        FormatSchema schema = FormatSchema.Load(JsonWriter.ToUtf8(root), file: "mod.json");
        string things = string.Join(",", values: kinds.Select(static (kind, i) => $$"""{"$class":"{{kind.Name}}","At":[{{i}},0],"ResourceId":5}"""));
        ObjectNode level = Read(Parse($$"""{"Width":{{kinds.Length}},"Height":1,"Things":[{{things}}]}"""), className: "MapLevel", schema);
        JsonObject written = Write(level, className: "MapLevel", schema);
        JsonObject legend = (JsonObject)((JsonObject)written["Ground"]!)["Legend"]!;
        Assert.Equal(kinds.Order(), legend.Members.Select(static kind => (Name: ((JsonString)((JsonObject)kind.Value)["$class"]!).Value, Code: kind.Name)).Order());
        Assert.Equal(JsonWriter.ToMinimalText(written), JsonWriter.ToMinimalText(Write(Read(written, className: "MapLevel", schema), className: "MapLevel", schema)));
    }

    private static byte[] SchemaText()
    {
        using Stream stream = typeof(FormatSchema).Assembly.GetManifestResourceStream("Aow.Formats.schema.json")!;
        using MemoryStream memory = new();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
