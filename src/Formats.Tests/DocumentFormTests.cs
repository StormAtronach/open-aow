using Aow.Formats.Json;
using Aow.Formats.Schema;
using Aow.Formats.Tree;

namespace Aow.Formats.Tests;

/// <summary>
/// The form of a document against the terms of the original (own-formats.md 2.3 and 2.4): places,
/// slots, defaults and the residue in $original. The tree stays in the terms of the original.
/// </summary>
public sealed class DocumentFormTests
{
    private static ObjectNode Read(string className, string json)
        => DocumentBackend.Read((JsonObject)JsonReader.Parse(json), classValue: FormatSchema.Current.Get(className), schema: FormatSchema.Current, engine: "game");

    private static string Write(string className, ObjectNode node)
        => JsonWriter.ToMinimalText(DocumentBackend.Write(node, classValue: FormatSchema.Current.Get(className), schema: FormatSchema.Current, engine: "game"));

    private static string Again(string className, string json)
    {
        ObjectNode node = Read(className, json);
        byte[] image = OriginalBackend.Write(node, classValue: FormatSchema.Current.Get(className), schema: FormatSchema.Current, engine: "game");
        ObjectNode stored = OriginalBackend.Read(image, classValue: FormatSchema.Current.Get(className), schema: FormatSchema.Current, engine: "game");
        Assert.Equal(Write(className, node), Write(className, node: stored));
        return Write(className, node);
    }

    // The first form is the one that a write gives, so it comes back unchanged.
    [Theory]
    [InlineData("""{"TargetLocation":[5,7,"Surface"]}""", 0x0705)]
    [InlineData("""{"TargetLocation":[5,7,"Underground"]}""", 0x1_0705)]
    [InlineData("""{"TargetLocation":[5,7,9]}""", 0x9_0705)]
    [InlineData("""{"TargetLocation":null}""", 0xFF_FFFF)]
    [InlineData("""{"TargetLocation":null,"$original":{"TargetLocation":-1}}""", -1)]
    [InlineData("{}", null)]
    [InlineData("""{"$original":{"TargetLocation":0}}""", 0)]
    public void APackedTargetIsAPlace(string json, int? stored)
    {
        Assert.Equal(json, Again("PassiveAIGroup", json));
        Assert.Equal(stored, (int?)((IntegerNode?)Read("PassiveAIGroup", json).Find("TargetLocation"))?.Value);
    }

    // The original stores no nil object and no empty list of ability data, so nothing says that they are absent.
    [Theory]
    [InlineData("""{"UnitId":5}""", false)]
    [InlineData("""{"UnitId":5,"$original":{"AbilityDataIds":[],"LegacyGroup":null}}""", true)]
    public void ADefaultThatTheOriginalLeavesOutIsResidueOnlyWhenItIsStored(string json, bool stored)
    {
        Assert.Equal(json, Again("Unit", json));
        ObjectNode unit = Read("Unit", json);
        Assert.Equal((stored, stored), actual: (unit.Find("AbilityDataIds") is not null, unit.Find("LegacyGroup") is not null));
    }

    // A raw integer, a child, a created child, a fixed array, a list and a bit array. The original
    // stores each of them at its default.
    [Theory]
    [InlineData("PassiveAIGroup", "IndependentRelation", """{"IndependentRelation":0NOTE}""")]
    [InlineData("Hero", "HeroItems", """{"Worn":{}NOTE}""")]
    [InlineData("CombatUnit", "Troop", """{"Troop":nullNOTE}""")]
    [InlineData("ArmyView", "MoraleValues", """{"MoraleValues":[]NOTE}""")]
    [InlineData("ArmyId", "UnitIds", """{"UnitIds":[]NOTE}""")]
    [InlineData("CustomAbilityList", "AbilityBits", """{"AbilityCount":9,"AbilityBits":[]NOTE}""")]
    public void AMemberThatTheDocumentStatesIsNotAbsent(string className, string member, string json)
    {
        string note = $$"""
            ,"$original":{"$absent":["{{member}}"]}
            """;
        ObjectNode stated = Read(className, json: json.Replace("NOTE", note));
        Assert.NotNull(stated.Find(member));
        Assert.DoesNotContain("$absent", Write(className, node: stated), comparisonType: StringComparison.Ordinal);

        string documentName = className == "CustomAbilityList" ? member : json.Split('"')[1];
        JsonObject left = (JsonObject)JsonReader.Parse(json.Replace("NOTE", note));
        _ = left.Remove(documentName);
        ObjectNode absent = Read(className, json: JsonWriter.ToMinimalText(left));
        Assert.Null(absent.Find(member));
        Assert.Equal(JsonWriter.ToMinimalText(left), Write(className, node: absent));
    }

    // The original stores no empty list of these members, and a tree that holds one with another
    // value for a missing item keeps that value.
    [Fact]
    public void AnUnusualDefaultOfAnEmptyListThatTheOriginalLeavesOutIsKept()
    {
        const string Json = """{"$original":{"AbilityDataIds":{"default":7}}}""";
        Assert.Equal(Json, Again("Unit", Json));
        Assert.Equal(7, ((DefaultListNode)Read("Unit", Json).Find("AbilityDataIds")!).Default);
    }

    [Fact]
    public void TheResidueOfAPlaceThatAPersonMovedIsLeft()
        => Assert.Equal("""{"TargetLocation":[1,2,"Surface"]}""", Again("PassiveAIGroup", json: """{"TargetLocation":[1,2],"$original":{"TargetLocation":-1}}"""));

    [Theory]
    [InlineData("""{"TargetLocation":[5]}""", Codes.Type, "root.TargetLocation")]
    [InlineData("""{"TargetLocation":[5,"7"]}""", Codes.Type, "root.TargetLocation[1]")]
    [InlineData("""{"TargetLocation":[5,7,"Cellar"]}""", Codes.Type, "root.TargetLocation[2]")]
    [InlineData("""{"TargetLocation":[5,256]}""", Codes.Range, "root.TargetLocation")]
    [InlineData("""{"TargetLocation":{"X":5,"Y":7}}""", Codes.Type, "root.TargetLocation")]
    [InlineData("""{"$original":{"Target":1}}""", Codes.UnknownMember, "root.$original.Target")]
    [InlineData("""{"$original":{"$absent":["Target"]}}""", Codes.UnknownMember, "root.$original.$absent[0]")]
    [InlineData("""{"$original":{"$absent":"Player"}}""", Codes.Type, "root.$original.$absent")]
    [InlineData("""{"$original":{"$slott":1}}""", Codes.ReservedMember, "root.$original.$slott")]
    [InlineData("""{"$slot":1}""", Codes.ReservedMember, "root.$slot")]
    [InlineData("""{"$absent":[]}""", Codes.ReservedMember, "root.$absent")]
    public void AMalformedPlaceOrResidueIsRefusedWithItsPath(string json, string code, string path)
    {
        ConversionException error = Assert.Throws<ConversionException>(() => Read("PassiveAIGroup", json));
        Assert.Equal((code, path), (error.Diagnostic.Code, error.Diagnostic.Path));
    }

    // The bag names a place from 1, the worn items their part of the body, a player its number,
    // and a map holds its levels without a list around them.
    [Theory]
    [InlineData("Hero", "Inventory", """[{"$class":"Item","Place":1,"ItemId":3},{"$class":"Item","Place":9,"ItemId":4}]""", new[] { 0, 8 })]
    [InlineData("Hero", "Worn", """{"Attack":{"$class":"Item","ItemId":3},"RightRing":{"$class":"Item","ItemId":4}}""", new[] { 0, 5 })]
    [InlineData("StrategicMap", "Players", """[{"$class":"Player","LeaderSetup":{"SpherePicksMax":2},"MagicControl":{"ResearchPercentage":40}},{"$class":"Player","PlayerIndex":4,"LeaderSetup":{"SpherePicksMax":3},"MagicControl":{"ResearchPercentage":50}}]""", new[] { 0, 4 })]
    [InlineData("StrategicMap", "Players", """[{"$class":"Player","PlayerIndex":1,"LeaderSetup":{"SpherePicksMax":3},"MagicControl":{"ResearchPercentage":50},"$original":{"$slot":0}}]""", new[] { 0 })]
    [InlineData("StrategicMap", "Map", """{"$class":"MapContainer","Width":3}""", new[] { 6 })]
    [InlineData("StrategicMap", "Map", """[{"$class":"MapContainer"},{"$class":"MapContainer"}]""", new[] { 6, 7 })]
    [InlineData("StrategicMap", "Map", """[{"$class":"MapContainer"},{"$class":"MapContainer","$original":{"$slot":9}}]""", new[] { 6, 9 })]
    [InlineData("GamePack", "UnitResources", """[{"$class":"UnitResource"},{"$class":"UnitResource"}]""", new[] { 0, 1 })]
    [InlineData("GamePack", "UnitResources", """[{"$class":"UnitResource","$original":{"$slot":2}}]""", new[] { 2 })]
    public void AListNamesItsSlots(string className, string member, string json, int[] slots)
    {
        string document = $$"""{"{{member}}":{{json}}}""";
        ObjectNode node = Read(className, json: document);
        string written = Write(className, node);
        Assert.Equal(((JsonObject)JsonReader.Parse(document))[member] is { } expected ? JsonWriter.ToMinimalText(expected) : null,
            JsonWriter.ToMinimalText(((JsonObject)JsonReader.Parse(written))[member]!));
        string stored = member == "Worn" ? "HeroItems" : member;
        TreeValue list = member == "Map" ? node.Find("Children")! : node.Find(stored)!;
        ChildListNode children = list as ChildListNode ?? (ChildListNode)((ObjectNode)list).Find("Children")!;
        Assert.Equal(slots, children.Children.Select(static child => child.Slot ?? -1));
    }

    [Fact]
    public void TheOrderOfNamedItemsMeansNothing()
    {
        ObjectNode hero = Read("Hero", json: """{"Worn":{"RightRing":{"$class":"Item","ItemId":4},"Attack":{"$class":"Item","ItemId":3}}}""");
        Assert.Equal([0, 5], ((ChildListNode)((ObjectNode)hero.Find("HeroItems")!).Find("Children")!).Children.Select(static child => child.Slot ?? -1));
        Assert.Equal("""{"Worn":{"Attack":{"$class":"Item","ItemId":3},"RightRing":{"$class":"Item","ItemId":4}}}""", Write("Hero", node: hero));
    }

    // A person deletes a place or writes another one, and the stored form of the old place goes with it.
    [Theory]
    [InlineData("PassiveAIGroup", """{"TargetLocation":null,"$original":{"TargetLocation":-2139062144}}""", null)]
    [InlineData("PassiveAIGroup", """{"$original":{"TargetLocation":-2139062144}}""", "{}")]
    [InlineData("PassiveAIGroup", """{"$original":{"TargetLocation":0}}""", null)]
    [InlineData("PassiveAIGroup", """{"TargetLocation":null,"$original":{"TargetLocation":0}}""", """{"TargetLocation":null}""")]
    [InlineData("PassiveAIGroup", """{"TargetLocation":[5,7,"Surface"],"$original":{"TargetLocation":0}}""", """{"TargetLocation":[5,7,"Surface"]}""")]
    [InlineData("Army", """{"Location":[0,7,"Surface"],"$original":{"Location":{"X":0,"Y":7}}}""", null)]
    [InlineData("Army", """{"$original":{"Location":{"X":0,"Y":7}}}""", "{}")]
    [InlineData("Army", """{"$original":{"Location":{"X":-1,"Y":7}}}""", null)]
    public void TheResidueOfAPlaceCountsOnlyWhileItSaysTheSame(string className, string json, string? expected)
        => Assert.Equal(expected ?? json, Again(className, json));

    [Theory]
    [InlineData("Hero", """{"Inventory":[{"$class":"Item"}]}""", Codes.MissingMember, "root.Inventory[0]")]
    [InlineData("Hero", """{"Inventory":[{"$class":"Item","Place":0}]}""", Codes.Range, "root.Inventory[0].Place")]
    [InlineData("Hero", """{"Inventory":[{"$class":"Item","Place":10}]}""", Codes.Range, "root.Inventory[0].Place")]
    [InlineData("Hero", """{"Inventory":[{"$class":"Item","Place":2},{"$class":"Item","Place":2}]}""", Codes.Slot, "root.Inventory[1]")]
    [InlineData("StrategicMap", """{"Players":[{"$class":"Player","PlayerIndex":2},{"$class":"Player","PlayerIndex":2}]}""", Codes.Slot, "root.Players[1]")]
    [InlineData("GamePack", """{"UnitResources":[{"$class":"UnitResource","$slot":2}]}""", Codes.ReservedMember, "root.UnitResources[0].$slot")]
    [InlineData("GamePack", """{"UnitResources":{"Children":[]}}""", Codes.Type, "root.UnitResources")]
    public void AWrongSlotIsRefusedWithItsPath(string className, string json, string code, string path)
    {
        ConversionException error = Assert.Throws<ConversionException>(() => Read(className, json));
        Assert.Equal((code, path), (error.Diagnostic.Code, error.Diagnostic.Path));
    }

    // Slots of the residue that no longer fit after an edit are left, and the positions count.
    [Fact]
    public void ResidueSlotsThatCollideAreLeft()
        => Assert.Equal("""{"UnitResources":[{"$class":"UnitResource"},{"$class":"UnitResource"}]}""",
            Write("GamePack", node: Read("GamePack", json: """{"UnitResources":[{"$class":"UnitResource","$original":{"$slot":2}},{"$class":"UnitResource","$original":{"$slot":2}}]}""")));

    // The original leaves out a TransporterId of -1 itself and always stores an IndependentRelation.
    [Fact]
    public void AMemberAtItsDefaultIsLeftOutAndAnAbsentOneIsNamed()
    {
        Assert.Equal("{}", Again("PassiveAIGroup", json: """{"GroupId":0,"TransporterId":-1,"Player":0}"""));
        ObjectNode stored = Read("PassiveAIGroup", json: "{}");
        Assert.Null(stored.Find("TransporterId"));
        ObjectNode absent = Read("PassiveAIGroup", json: """{"$original":{"$absent":["IndependentRelation"]}}""");
        Assert.Null(absent.Find("IndependentRelation"));
        Assert.NotNull(stored.Find("IndependentRelation"));
        Assert.Equal("""{"$original":{"$absent":["IndependentRelation"]}}""", Write("PassiveAIGroup", node: absent));

        // A person sets the member. The note about the original then no longer holds.
        Assert.Equal("""{"IndependentRelation":3}""", Again("PassiveAIGroup", json: """{"IndependentRelation":3,"$original":{"$absent":["IndependentRelation"]}}"""));
    }

    // A level gives its number to the places below it.
    [Fact]
    public void APlaceBelowALevelLeavesOutTheLevel()
    {
        const string Level = """{"Width":1,"Height":1,"HexLevel":1,"Fields":[[{"HexSpriteList":[{"$class":"ArmyHexSprite","Army":{"Destination":@}}]}]]}""";
        string own = Level.Replace("@", "[4,5]");
        Assert.Equal(own, Write("MapLevel", node: Read("MapLevel", json: own)));
        Assert.Equal(own, Write("MapLevel", node: Read("MapLevel", json: Level.Replace("@", """[4,5,"Underground"]"""))));
        string other = Level.Replace("@", """[4,5,"Surface"]""");
        Assert.Equal(other, Write("MapLevel", node: Read("MapLevel", json: other)));
    }
}
