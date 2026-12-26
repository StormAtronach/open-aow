using Aow.Formats.Json;
using Aow.Formats.Original;
using Aow.Formats.Schema;
using Aow.Formats.Tree;

namespace Aow.Formats.Tests;

/// <summary>
/// The values that the original stores a second time (own-formats.md 2.3, computed members). A
/// document leaves them out, the load computes them, and no document can contradict itself in them.
/// </summary>
public sealed class ComputedMemberTests
{
    // Two levels of two rows. A city stands on the first one in column 1, row 1. On the second one
    // stand two armies in row 1, and the unit of the army in column 0 has an enchantment.
    private const string Map = """
        {
          "Players": [
            {"$class": "Player", "LeaderSetup": {"SpherePicksMax": 2}, "MagicControl": {"ResearchPercentage": 50}},
            {"$class": "Player", "LeaderSetup": {"SpherePicksMax": 2}, "MagicControl": {"ResearchPercentage": 50}}],
          "HeroControl": {"Heroes": [{"$class": "Hero", "UnitId": 9, "Player": 1}]},
          "Map": {"$class": "MapContainer", "Width": 2, "Height": 2, "Levels": [
            {"$class": "MapLevel", "Fields": [[{}, {}], [{}, {"HexSpriteList": [{"$class": "City"}]}]]},
            {"$class": "MapLevel", "Fields": [[{}, {}], [
              {"HexSpriteList": [{"$class": "ArmyHexSprite", "Army": {"Player": 1, "Units": [
                {"$class": "Troop", "UnitId": 7, "AbilityBits": [3, 12], "AbilityData": [
                  {"$class": "UnitEnchantmentAbilityData", "Ability": 12, "Enchantment": {"$class": "UnitEnchantment"}}]}]}}]},
              {"HexSpriteList": [{"$class": "ArmyHexSprite", "Army": {"Units": [{"$class": "Troop", "UnitId": 8}]}}]}]]}]}
        }
        """;

    private static SchemaClass Class(string name) => FormatSchema.Current.Get(name);

    private static JsonObject Parse(string json) => (JsonObject)JsonReader.Parse(json);

    private static ObjectNode Read(string className, JsonObject document)
        => DocumentBackend.Read(document, classValue: Class(className), schema: FormatSchema.Current, engine: "game");

    private static JsonObject Write(string className, ObjectNode node)
        => DocumentBackend.Write(node, classValue: Class(className), schema: FormatSchema.Current, engine: "game");

    private static ObjectNode ReadMap() => Read("StrategicMap", document: Parse(Map));

    private static ObjectNode Item(ObjectNode node, string list, int position)
        => (ObjectNode)(node.Find(list) switch
        {
            ChildListNode children => children.Children[position],
            SlotListNode slots => slots.Entries[position].Value,
            SequenceNode sequence => sequence.Items[position],
            _ => throw new InvalidOperationException($"{list} is no list."),
        });

    private static ObjectNode Part(ObjectNode node, string name) => (ObjectNode)node.Find(name)!;

    private static ObjectNode Level(ObjectNode map, int level) => Item(Item(map, list: "Children", position: 0), list: "Children", position: level);

    private static ObjectNode Sprite(ObjectNode map, int level, int x, int y)
        => Item(((GridNode)Level(map, level).Find("Fields")!).Fields[(y * 2) + x], list: "HexSpriteList", position: 0);

    private static ObjectNode Army(ObjectNode map, int x = 1) => Part(Sprite(map, level: 1, x, y: 1), name: "Army");

    private static ObjectNode Troop(ObjectNode map, int x = 1) => Item(Army(map, x), list: "Children", position: 0);

    private static ObjectNode Enchantment(ObjectNode map) => Part(Item(Troop(map, x: 0), list: "AbilityData", position: 0), name: "Enchantment");

    private static long? Number(ObjectNode node, string name) => (node.Find(name) as IntegerNode)?.Value;

    /// <summary>The object that holds a member, by the name of the member in the cases below.</summary>
    private static ObjectNode Holder(ObjectNode map, string member) => member switch
    {
        "Troop.Player" => Troop(map, x: 0),
        "LeaderSetup.Player" => Part(Item(Part(map, name: "Players"), list: "Children", position: 1), name: "LeaderSetup"),
        "Player.PlayerIndex" => Item(Part(map, name: "Players"), list: "Children", position: 1),
        "MapLevel.HexLevel" or "MapLevel.Width" or "MapLevel.Height" => Level(map, level: 1),
        "MapContainer.LevelCount" => Item(map, list: "Children", position: 0),
        "StructureControl.CityCount" => Part(map, name: "StructureControl"),
        "City.HexX" or "City.HexY" => Sprite(map, level: 0, x: 1, y: 1),
        "Troop.AbilityCount" => Troop(map, x: 0),
        "UnitEnchantmentAbilityData.EnchantmentAbilityId" => Item(Troop(map, x: 0), list: "AbilityData", position: 0),
        "UnitEnchantment.EnchantmentAbilityId" or "UnitEnchantment.UnitId" => Enchantment(map),
        _ => throw new ArgumentException(member),
    };

    public static TheoryData<string, long> Values => new()
    {
        { "Troop.Player", 1 },
        { "LeaderSetup.Player", 1 },
        { "Player.PlayerIndex", 1 },
        { "MapLevel.HexLevel", 1 },
        { "MapLevel.Width", 2 },
        { "MapLevel.Height", 2 },
        { "MapContainer.LevelCount", 2 },
        { "StructureControl.CityCount", 1 },
        { "City.HexX", 1 },
        { "City.HexY", 1 },
        { "Troop.AbilityCount", 13 },
        { "UnitEnchantmentAbilityData.EnchantmentAbilityId", 12 },
        { "UnitEnchantment.EnchantmentAbilityId", 12 },
        { "UnitEnchantment.UnitId", 7 },
    };

    [Theory]
    [MemberData(nameof(Values))]
    public void TheLoadComputesTheValue(string member, long value)
        => Assert.Equal(value, Number(Holder(ReadMap(), member), name: member.Split('.')[1]));

    [Fact]
    public void TheLoadComputesPlacesListsAndTheCopyOfTheHeroes()
    {
        ObjectNode map = ReadMap();
        RecordNode place = (RecordNode)Army(map).Find("Location")!;
        Assert.Equal([1L, 1L, 1L], place.Members.Select(static member => ((IntegerNode)member.Value).Value));
        Assert.Equal([12L], ((DefaultListNode)Troop(map, x: 0).Find("AbilityDataIds")!).Items);
        Assert.True(map.Find("HeroControlCopy")!.ValueEquals(map.Find("HeroControl")!));
        Assert.Equal(1, Number(Item(Part(Part(map, name: "HeroControl"), name: "Heroes"), list: "Children", position: 0), name: "Player"));
    }

    [Fact]
    public void TheDocumentLeavesTheValuesOut()
    {
        string text = JsonWriter.ToMinimalText(Write("StrategicMap", node: ReadMap()));
        string[] names = [.. Values.Select(static row => ((string)row[0]).Split('.')[1]), "AbilityDataIds", "HeroControlCopy", "Location"];
        Assert.All(names.Except(["Player", "Width", "Height", "UnitId"]), name => Assert.DoesNotContain($"\"{name}\":", text, comparisonType: StringComparison.Ordinal));
        Assert.Equal(1, text.Split("\"Width\":").Length - 1);
        Assert.Equal(1, text.Split("\"Height\":").Length - 1);

        // The army and the hero that stands on no map keep their player, and each unit its id.
        Assert.Equal(3, text.Split("\"UnitId\":").Length - 1);
        Assert.Equal(2, text.Split("\"Player\":1").Length - 1);
        Assert.Equal(text, JsonWriter.ToMinimalText(Write("StrategicMap", node: Read("StrategicMap", document: Parse(text)))));
    }

    /// <summary>A file or a program that holds another value than the computed one gives no document.</summary>
    [Theory]
    [MemberData(nameof(Values))]
    public void AContradictionIsRefusedWithBothValues(string member, long value)
    {
        if (member == "Troop.AbilityCount")
        {
            return;
        }

        ObjectNode map = ReadMap();
        string name = Replace(Holder(map, member), member, value: 5);
        ConversionException error = Assert.Throws<ConversionException>(() => Write("StrategicMap", node: map));
        Assert.Equal((Codes.Computed, "5", $"{value}"), (error.Diagnostic.Code, error.Diagnostic.Value, error.Diagnostic.Constraint));
        Assert.EndsWith($".{name}", error.Diagnostic.Path);
    }

    /// <summary>
    /// The save of a running game writes the computed value, so its document loads. A level of
    /// another size than its map holds other cells too, and that save is refused as before.
    /// </summary>
    [Theory]
    [MemberData(nameof(Values))]
    public void ASaveOfAGameRepairsAContradiction(string member, long value)
    {
        ObjectNode map = ReadMap();
        _ = Replace(Holder(map, member), member, value: member == "Troop.AbilityCount" ? value : 5);
        GameFileResult saved = GameBoundary.PrepareSave(map, className: "StrategicMap", fileName: null, use: GameProfile.WorldMap, validators: []);
        if (member is "MapLevel.Width" or "MapLevel.Height")
        {
            Assert.Equal(Codes.Dimensions, saved.Report.Error?.Code);
            return;
        }

        Assert.True(saved.Succeeded, userMessage: saved.Report.Error?.ToString());
        JsonObject root = (JsonObject)saved.Document!["root"]!;
        Assert.True(root.Remove("$class"));
        Assert.Equal(value, Number(Holder(Read("StrategicMap", document: root), member), name: member.Split('.')[1]));
    }

    private static string Replace(ObjectNode holder, string member, long value)
    {
        string name = member.Split('.')[1];
        IntegerNode old = (IntegerNode)holder.Find(name)!;
        _ = holder.Remove(name);
        holder.Add(name, new IntegerNode(old.Width, old.Signed, value, old.Mapping));
        return name;
    }

    /// <summary>A document that states such a member is refused, also with the right value.</summary>
    [Theory]
    [InlineData("""{"$class":"City"}""", """{"$class":"City","HexX":1}""", "root.Map.Levels[0].Fields[1][1].HexSpriteList[0].HexX")]
    [InlineData("\"Army\": {\"Player\": 1,", "\"Army\": {\"Location\": [0, 1], \"Player\": 1,", "root.Map.Levels[1].Fields[1][0].HexSpriteList[0].Army.Location")]
    [InlineData("\"UnitId\": 8", "\"Player\": 0, \"UnitId\": 8", "root.Map.Levels[1].Fields[1][1].HexSpriteList[0].Army.Units[0].Player")]
    [InlineData("\"AbilityBits\": [3, 12]", "\"AbilityCount\": 13, \"AbilityBits\": [3, 12]", "root.Map.Levels[1].Fields[1][0].HexSpriteList[0].Army.Units[0].AbilityCount")]
    [InlineData("\"AbilityBits\": [3, 12]", "\"AbilityDataIds\": [12], \"AbilityBits\": [3, 12]", "root.Map.Levels[1].Fields[1][0].HexSpriteList[0].Army.Units[0].AbilityDataIds")]
    [InlineData("\"Ability\": 12,", "\"Ability\": 12, \"EnchantmentAbilityId\": 12,", "root.Map.Levels[1].Fields[1][0].HexSpriteList[0].Army.Units[0].AbilityData[0].EnchantmentAbilityId")]
    [InlineData("\"HeroControl\":", "\"HeroControlCopy\": {}, \"HeroControl\":", "root.HeroControlCopy")]
    [InlineData("\"HeroControl\":", "\"StructureControl\": {\"CityCount\": 1}, \"HeroControl\":", "root.StructureControl.CityCount")]
    [InlineData("\"Height\": 2,", "\"Height\": 2, \"LevelCount\": 2,", "root.Map.LevelCount")]
    public void AStatedValueIsRefused(string text, string replacement, string path)
    {
        string map = Map.Replace("\"$class\": \"City\"", "\"$class\":\"City\"");
        Assert.Contains(text, map, comparisonType: StringComparison.Ordinal);
        ConversionException error = Assert.Throws<ConversionException>(() => Read("StrategicMap", document: Parse(map.Replace(text, replacement))));
        Assert.Equal((Codes.Computed, path), (error.Diagnostic.Code, error.Diagnostic.Path));
    }

    // A hero in a list of heroes, an army of a battle view and a level alone have nothing around
    // them that says these values.
    [Theory]
    [InlineData("Hero", """{"Player":3}""")]
    [InlineData("Army", """{"Location":[4,5,"Surface"]}""")]
    [InlineData("MapLevel", """{"Width":1,"Height":1,"HexLevel":2,"Fields":[[{}]]}""")]
    [InlineData("UnitEnchantment", """{"EnchantmentAbilityId":4,"UnitId":6}""")]
    public void AMemberAtAnotherPlaceIsOrdinary(string className, string json)
        => Assert.Equal(json, JsonWriter.ToMinimalText(Write(className, node: Read(className, document: Parse(json)))));

    // A longer list of abilities is residue. The bits past a shorter one are state, so the document
    // states its count.
    [Theory]
    [InlineData("""{"AbilityBits":[0,3]}""", 4)]
    [InlineData("""{"AbilityBits":[0,3],"$original":{"AbilityCount":170}}""", 170)]
    [InlineData("""{"$original":{"AbilityCount":9}}""", 9)]
    [InlineData("""{"AbilityCount":1,"AbilityBits":[0,7]}""", 1)]
    public void TheCountOfAnAbilityListIsKept(string json, long count)
    {
        ObjectNode list = Read("CustomAbilityList", document: Parse(json));
        Assert.Equal(count, Number(list, name: "AbilityCount"));
        Assert.Equal(count, ((BitArrayNode)list.Find("AbilityBits")!).Count);
        Assert.Equal(json, JsonWriter.ToMinimalText(Write("CustomAbilityList", node: list)));
        byte[] image = OriginalBackend.Write(list, classValue: Class("CustomAbilityList"), schema: FormatSchema.Current, engine: "game");
        ObjectNode stored = OriginalBackend.Read(image, classValue: Class("CustomAbilityList"), schema: FormatSchema.Current, engine: "game");
        Assert.Equal(json, JsonWriter.ToMinimalText(Write("CustomAbilityList", node: stored)));
    }

    [Theory]
    [InlineData("""{"AbilityCount":4,"AbilityBits":[0,3]}""")]
    [InlineData("""{"AbilityCount":5,"AbilityBits":[0,3]}""")]
    [InlineData("""{"AbilityCount":2}""")]
    public void ACountThatTheBitsGiveIsRefused(string json)
        => Assert.Equal(Codes.Computed, Assert.Throws<ConversionException>(() => Read("CustomAbilityList", document: Parse(json))).Diagnostic.Code);

    // The place of an army in column 0 is none in the original once the game activated it.
    [Fact]
    public void AnArmyInColumnZeroKeepsItsStoredPlaceAsResidue()
    {
        ObjectNode map = ReadMap();
        SetPlace(Army(map, x: 0), x: -1, y: -1, level: -1);
        JsonObject document = Write("StrategicMap", node: map);
        Assert.Contains("\"$original\":{\"Location\":", JsonWriter.ToMinimalText(document), comparisonType: StringComparison.Ordinal);
        ObjectNode loaded = Read("StrategicMap", document);
        Assert.True(Army(loaded, x: 0).Find("Location")!.ValueEquals(Army(map, x: 0).Find("Location")!));
        Assert.True(Army(loaded, x: 1).Find("Location")!.ValueEquals(Army(map, x: 1).Find("Location")!));

        SetPlace(Army(map, x: 1), x: -1, y: -1, level: -1);
        Assert.Equal(Codes.Computed, Assert.Throws<ConversionException>(() => Write("StrategicMap", node: map)).Diagnostic.Code);
    }

    private static void SetPlace(ObjectNode army, int x, int y, int level)
    {
        RecordNode place = new();
        foreach ((string name, int value) in new[] { ("X", x), ("Y", y), ("MapLevel", level) })
        {
            place.Add(name, new IntegerNode(1, signed: true, value, mapping: IntegerMapping.TwosComplement));
        }

        _ = army.Remove("Location");
        army.Add("Location", place);
    }

    [Theory]
    [InlineData("{}", 0)]
    [InlineData("""{"Loot":"OneToThreeRandomItems"}""", 4)]
    public void TheNumberOfItemsOfARuinHasAName(string json, long number)
    {
        ObjectNode ruin = Read("Ruin", document: Parse(json));
        Assert.Equal(number, Number(ruin, name: "ItemCount") ?? 0);
        Assert.Contains(json[..^1], JsonWriter.ToMinimalText(Write("Ruin", node: ruin)), comparisonType: StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"Loot\":5", Codes.Type)]
    [InlineData("\"Loot\":\"FourItems\"", Codes.Type)]
    [InlineData("\"ItemCount\":1", Codes.UnknownMember)]
    public void AnotherNumberOfItemsIsRefused(string member, string code)
        => Assert.Equal(code, Assert.Throws<ConversionException>(() => Read("Ruin", document: Parse($$"""{{{member}}}"""))).Diagnostic.Code);
}
