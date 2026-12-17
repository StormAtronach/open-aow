using System.Globalization;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Formats.Original;
using Aow.Formats.Schema;
using Aow.Formats.Tree;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Saves;
using Aow.Game.Units;
using Aow.Game.World.Structures;
using Xunit.Abstractions;

namespace Aow.Game.Tests;

/// <summary>
/// Unit level, spell level and city size are 1 to 4. A stored value outside that range is refused
/// at load, and the shipped game stays inside it. Hero level is a different field.
/// </summary>
[Collection("Engine")]
[EngineState]
[Trait("Issue", "564")]
public sealed class LevelCapTests(ITestOutputHelper output)
{
    public static TheoryData<string, int> OutOfRange => new()
    {
        { "unit", 0 },
        { "unit", 5 },
        { "spell", 0 },
        { "spell", 5 },
        { "city", 0 },
        { "city", 5 },
    };

    [Theory]
    [MemberData(nameof(OutOfRange))]
    public void OriginalImageRefusesAValueOutside1To4(string kind, int value)
    {
        ConversionException error = Assert.Throws<ConversionException>(() => LoadOriginal(kind, value));
        AssertRefusal(kind, value, diagnostic: error.Diagnostic, fileBoundary: false);
    }

    [Theory]
    [MemberData(nameof(OutOfRange))]
    public void OwnDocumentRefusesAValueOutside1To4(string kind, int value)
    {
        ConversionException error = Assert.Throws<ConversionException>(() => LoadDocument(kind, value));
        AssertRefusal(kind, value, diagnostic: error.Diagnostic, fileBoundary: false);
    }

    [Theory]
    [MemberData(nameof(OutOfRange))]
    public void FileBoundaryRefusesAValueOutside1To4(string kind, int value)
    {
        GameFileResult result = GameBoundary.PrepareLoad(GameFiles.Write(Scenario(kind, value)), fileName: "probe.hss", use: GameProfile.ScenarioSet, FormatMapping.Validators);
        Assert.Equal(Codes.Range, result.Report.Error?.Code);
        AssertRefusal(kind, value, diagnostic: result.Report.Error!, fileBoundary: true);
    }

    [Fact]
    public void ANamelessUnitNamesItsListPositionAtTheFileBoundary()
    {
        JsonObject unit = new JsonObject()
            .Add("Level", new JsonInteger(5))
            .Add("$class", new JsonString("UnitResource"))
            .Add("$slot", new JsonInteger(0));
        JsonObject root = new JsonObject().Add("UnitResources", new JsonObject().Add("Children", new JsonArray().Add(unit)));
        GameFileResult result = GameBoundary.PrepareLoad(GameFiles.Write(Envelope(root)), fileName: "probe.hss", use: GameProfile.ScenarioSet, FormatMapping.Validators);
        Assert.Equal(Codes.Range, result.Report.Error?.Code);
        Assert.Contains("Level 5", result.Report.Error!.Message);
        Assert.Contains("UnitResource at list position 0", result.Report.Error.Message);
    }

    [Fact]
    public void ANamelessCityNamesItsListPositionAtTheFileBoundary()
    {
        JsonArray pairs = new();
        for (int i = 0; i < 5; i++)
        {
            _ = pairs.Add(new JsonArray().Add(new JsonInteger(0)).Add(new JsonInteger(-1)));
        }

        JsonObject city = new JsonObject()
            .Add("TerrainList", pairs)
            .Add("$class", new JsonString("Resource"))
            .Add("$slot", new JsonInteger(0));
        JsonObject root = new JsonObject().Add("MapObjectResourceList", new JsonObject().Add("Children", new JsonArray().Add(city)));
        GameFileResult result = GameBoundary.PrepareLoad(GameFiles.Write(Envelope(root)), fileName: "probe.hss", use: GameProfile.ScenarioSet, FormatMapping.Validators);
        Assert.Equal(Codes.Range, result.Report.Error?.Code);
        Assert.Contains("Size 5", result.Report.Error!.Message);
        Assert.Contains("a city resource at list position 0", result.Report.Error.Message);
    }

    // PersistFields does not receive the child's place in the list, so an object load names the class.
    [Fact]
    public void ANamelessUnitLoadNamesTheClass()
    {
        UnitResource unit = new(null) { Holder = EngineFixture.Engine };
        try
        {
            ConversionException error = Assert.Throws<ConversionException>(() => Read(new JsonObject().Add("Level", new JsonInteger(5)), className: "UnitResource", target: unit));
            Assert.Contains("UnitResource", error.Diagnostic.Message);
            Assert.DoesNotContain("list position", error.Diagnostic.Message, comparisonType: StringComparison.Ordinal);
        }
        finally
        {
            unit.Dispose();
        }
    }

    [Fact]
    public void ANamelessCityLoadNamesTheClass()
    {
        Resource city = new(null!) { Holder = EngineFixture.Engine };
        try
        {
            JsonArray pairs = new();
            for (int i = 0; i < 5; i++)
            {
                _ = pairs.Add(new JsonArray().Add(new JsonInteger(0)).Add(new JsonInteger(-1)));
            }

            ConversionException error = Assert.Throws<ConversionException>(() => Read(new JsonObject().Add("TerrainList", pairs), className: "Resource", target: city));
            Assert.Contains("a city resource", error.Diagnostic.Message);
            Assert.DoesNotContain("list position", error.Diagnostic.Message, comparisonType: StringComparison.Ordinal);
        }
        finally
        {
            city.Dispose();
        }
    }

    // Fire Breath leaves SpellLevel at 0 until the game set loads it. The save boundary names the slot.
    [Fact]
    public void AnUnloadedSpellSlotIsRefusedWhenASessionSaves()
    {
        SpellControl spells = new(null) { Holder = EngineFixture.Engine };
        FireBreath spell = new(null!, holder: EngineFixture.Engine);
        try
        {
            Assert.Equal(0, spell.SpellLevel);
            spells.RegisterSpell(spell);
            ObjectNode written = TreeWriter.Write(spells, factory: new EnginePersistableFactory(EngineFixture.Engine));
            SlotListNode slots = Assert.IsType<SlotListNode>(written.Find("RegisteredSpells"));
            int slot = Assert.Single(slots.Entries).Slot;
            ObjectNode pack = new(className: null, slot: null);
            pack.Add(name: "SpellControl", value: written);
            GameFileResult result = GameBoundary.PrepareSave(
                pack,
                className: "GamePack",
                fileName: "session.hss",
                use: GameProfile.ScenarioSet,
                validators: FormatMapping.Validators,
                headerName: "probe");
            Assert.Equal(Codes.Range, result.Report.Error?.Code);
            Assert.Contains("SpellLevel", result.Report.Error!.Message);
            Assert.Contains("spell slot " + slot.ToString(CultureInfo.InvariantCulture), result.Report.Error.Message);
            Assert.Null(result.Bytes);
        }
        finally
        {
            spells.Dispose();
        }
    }

    // Hero.PAS:1650 stores FLevel at id 22. GetUnitLevel (Hero.PAS:680) returns that field.
    // UnitRes.PAS:171 stores the unit level at id 20. A hero level above 4 is not that field.
    [Fact]
    public void HeroLevelAbove4Loads()
    {
        Hero hero = new(null) { Holder = EngineFixture.Engine };
        try
        {
            Read(HeroJson(level: 5), className: "Hero", target: hero);
            Assert.Equal(5, hero.Level);
        }
        finally
        {
            hero.Dispose();
        }
    }

    [InstalledFact("Release/Unitres.pfs", "Release/Spells.pfs", "Release/Release.hss", "Release/HEROES.PFS")]
    public void ShippedUnitsSpellsAndCitiesStayInside1To4()
    {
        // The fixture enlists the engine's start classes. A unit child is created from the game
        // class table, so the load enlists the game classes and drops them again afterwards.
        EngineClass[] enlisted = EnlistGameClasses();
        try
        {
            LoadShipped();
        }
        finally
        {
            EngineFixture.Engine.UnregisterEngineClasses(enlisted);
        }
    }

    private void LoadShipped()
    {
        string root = InstalledSave.Root;
        byte[] unitBytes = File.ReadAllBytes(Path.Combine(root, "Release", "Unitres.pfs"));
        UnitResourceList units = new(null) { Holder = EngineFixture.Engine };
        try
        {
            EngineFixture.Engine.ReadObjectImage(unitBytes[4..^4], objectValue: units, progress: null, classTable: "game");
            Assert.True(units.Count > 0, userMessage: "Unitres.pfs has no units");
            ObjectNode unitTree = GameBoundary.ReadWrittenObject(unitBytes[4..^4], className: "UnitResourceList", classTable: "game");
            List<long> treeLevels = [];
            CollectClassIntegers(unitTree, className: "UnitResource", memberName: "Level", found: treeLevels);
            int loaded = 0;
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i] is not UnitResource unit)
                {
                    continue;
                }

                Assert.InRange(unit.Level, low: 1, high: 4);
                loaded++;
            }

            Assert.Equal(treeLevels.Count, loaded);
            foreach (long level in treeLevels)
            {
                Assert.InRange(level, low: 1, high: 4);
            }

            output.WriteLine($"units {loaded.ToString(CultureInfo.InvariantCulture)}");
        }
        finally
        {
            units.Dispose();
        }

        byte[] spellBytes = File.ReadAllBytes(Path.Combine(root, "Release", "Spells.pfs"));
        ObjectNode spells = GameBoundary.ReadWrittenObject(spellBytes[4..^4], className: "SpellControl", classTable: "game");
        List<long> spellLevels = [];
        CollectIntegers(spells, name: "SpellLevel", found: spellLevels);
        Assert.True(spellLevels.Count > 0, userMessage: "Spells.pfs has no SpellLevel");
        foreach (long level in spellLevels)
        {
            Assert.InRange(level, low: 1, high: 4);
        }

        output.WriteLine($"spells {spellLevels.Count.ToString(CultureInfo.InvariantCulture)}");

        byte[] scenarioBytes = File.ReadAllBytes(Path.Combine(root, "Release", "Release.hss"));
        JsonObject scenario = GameFiles.Import(scenarioBytes, GameProfile.ScenarioSet.Profile, kind: "scenario-set", fileName: "Release.hss").Document;
        int cities = 0;
        WalkObjects(scenario, resource =>
        {
            if (resource["$class"] is not JsonString { Value: "Resource" })
            {
                return;
            }

            int size = CitySize(resource);
            Assert.InRange(size, low: 1, high: 4);
            Resource city = new(null!) { Holder = EngineFixture.Engine };
            try
            {
                Read(Stored(resource), className: "Resource", target: city);
                city.ActivateMessage();
                Assert.Equal(size, city.Size);
            }
            finally
            {
                city.Dispose();
            }

            cities++;
        });
        Assert.True(cities > 0, userMessage: "Release.hss has no city resource");
        output.WriteLine($"cities {cities.ToString(CultureInfo.InvariantCulture)}");

        byte[] heroBytes = File.ReadAllBytes(Path.Combine(root, "Release", "HEROES.PFS"));
        HeroLibrary library = new(null) { Holder = EngineFixture.Engine };
        try
        {
            EngineFixture.Engine.ReadObjectImage(heroBytes, objectValue: library, progress: null, classTable: "game");
            Assert.NotEmpty(library.Heroes);
            int minimum = int.MaxValue;
            int maximum = int.MinValue;
            int leaders = 0;
            foreach (Hero hero in library.Heroes)
            {
                minimum = Math.Min(minimum, hero.Level);
                maximum = Math.Max(maximum, hero.Level);
                if (hero is Leader)
                {
                    leaders++;
                }
            }

            output.WriteLine($"heroes {library.Heroes.Count.ToString(CultureInfo.InvariantCulture)} leaders {leaders.ToString(CultureInfo.InvariantCulture)} level {minimum.ToString(CultureInfo.InvariantCulture)} to {maximum.ToString(CultureInfo.InvariantCulture)}");
        }
        finally
        {
            library.Dispose();
        }
    }

    private static EngineClass[] EnlistGameClasses()
    {
        Dictionary<int, EngineClass?> table = EngineFixture.Engine.ClassTable;
        Dictionary<int, EngineClass> added = [];
        foreach (EngineClass engineClass in EngineClass.All)
        {
            if (engineClass.Type.Assembly != typeof(UnitResource).Assembly)
            {
                continue;
            }

            if (table.ContainsKey(engineClass.ClassId) || added.ContainsKey(engineClass.ClassId))
            {
                continue;
            }

            added[engineClass.ClassId] = engineClass;
        }

        EngineClass[] classes = [.. added.Values];
        EngineFixture.Engine.RegisterEngineClasses(classes);
        return classes;
    }

    private static void AssertRefusal(string kind, int value, FormatDiagnostic diagnostic, bool fileBoundary)
    {
        Assert.Equal(Codes.Range, diagnostic.Code);
        Assert.Equal(value.ToString(CultureInfo.InvariantCulture), diagnostic.Value);
        Assert.Equal("1 to 4", diagnostic.Constraint);
        string message = diagnostic.Message;
        switch (kind)
        {
            case "unit":
                Assert.Contains("Level", message);
                Assert.Contains("Swordsman", message);
                break;
            case "spell":
                Assert.Contains("SpellLevel", message);
                if (fileBoundary)
                {
                    Assert.Contains("spell slot 104", message);
                    Assert.Contains("RegisteredSpells", diagnostic.Path);
                }
                else
                {
                    Assert.Contains("Fire Breath", message);
                }

                break;
            case "city":
                Assert.Contains("Size", message);
                Assert.Contains("Valley", message);
                break;
            default:
                throw new ArgumentException(kind);
        }
    }

    private static void LoadOriginal(string kind, int value)
    {
        (JsonObject json, string className, EngineObject target) = Fresh(kind, value);
        try
        {
            byte[] image = PilotImage.Encode(json, className);
            FormatSchema schema = FormatSchema.Current;
            ObjectNode node = OriginalBackend.Read(image, classValue: schema.Get(className), schema, engine: "game");
            TreeReader.Read(node, objectValue: target, factory: new EnginePersistableFactory(EngineFixture.Engine));
        }
        finally
        {
            target.Dispose();
        }
    }

    private static void LoadDocument(string kind, int value)
    {
        (JsonObject json, string className, EngineObject target) = Fresh(kind, value);
        try
        {
            Read(json, className, target);
        }
        finally
        {
            target.Dispose();
        }
    }

    private static void Read(JsonObject json, string className, EngineObject target)
    {
        FormatSchema schema = FormatSchema.Current;
        ObjectNode node = DocumentBackend.Read(json, classValue: schema.Get(className), schema, engine: "game");
        TreeReader.Read(node, objectValue: target, factory: new EnginePersistableFactory(EngineFixture.Engine));
    }

    private static (JsonObject Json, string ClassName, EngineObject Target) Fresh(string kind, int value)
        => kind switch
        {
            "unit" => (UnitJson(value), "UnitResource", new UnitResource(null) { Holder = EngineFixture.Engine }),
            "spell" => (SpellJson(value), "Spell", new FireBreath(null!, holder: EngineFixture.Engine)),
            "city" => (CityJson(value), "Resource", new Resource(null!) { Holder = EngineFixture.Engine }),
            _ => throw new ArgumentException(kind),
        };

    private static JsonObject Envelope(JsonObject root)
        => new JsonObject()
            .Add("$format", new JsonString(OwnFormat.FormatName))
            .Add("$version", new JsonInteger(OwnFormat.CurrentVersion))
            .Add("$kind", new JsonString("scenario-set"))
            .Add("$container", new JsonObject()
                .Add("profile", new JsonString("scenario-set"))
                .Add("compression", new JsonString("none"))
                .Add("header", new JsonObject().Add("Name", new JsonString("probe"))))
            .Add("root", root);

    private static JsonObject Scenario(string kind, int value)
    {
        JsonObject root = kind switch
        {
            "unit" => new JsonObject().Add("UnitResources", new JsonObject().Add("Children", new JsonArray().Add(UnitJson(value).Add("$class", new JsonString("UnitResource")).Add("$slot", new JsonInteger(0))))),
            "spell" => new JsonObject().Add("SpellControl", new JsonObject().Add("RegisteredSpells", new JsonArray().Add(SpellJson(value).Add("$slot", new JsonInteger(104))))),
            "city" => new JsonObject().Add("MapObjectResourceList", new JsonObject().Add("Children", new JsonArray().Add(CityJson(value).Add("$class", new JsonString("Resource")).Add("$slot", new JsonInteger(0))))),
            _ => throw new ArgumentException(kind),
        };

        return new JsonObject()
            .Add("$format", new JsonString(OwnFormat.FormatName))
            .Add("$version", new JsonInteger(OwnFormat.CurrentVersion))
            .Add("$kind", new JsonString("scenario-set"))
            .Add("$container", new JsonObject()
                .Add("profile", new JsonString("scenario-set"))
                .Add("compression", new JsonString("none"))
                .Add("header", new JsonObject().Add("Name", new JsonString("probe"))))
            .Add("root", root);
    }

    private static JsonObject UnitJson(int level)
        => new JsonObject().Add("Name", new JsonString("Swordsman")).Add("Level", new JsonInteger(level));

    private static JsonObject SpellJson(int level)
        => new JsonObject().Add("SpellLevel", new JsonInteger(level));

    private static JsonObject HeroJson(int level)
        => new JsonObject().Add("HeroName", new JsonString("Squire")).Add("Level", new JsonInteger(level));

    private static JsonObject CityJson(int size)
    {
        JsonArray pairs = new();
        for (int i = 0; i < size; i++)
        {
            _ = pairs.Add(new JsonArray().Add(new JsonInteger(0)).Add(new JsonInteger(-1)));
        }

        return new JsonObject().Add("Name", new JsonString("Valley")).Add("TerrainList", pairs);
    }

    private static JsonObject Stored(JsonObject source)
    {
        JsonObject copy = new();
        foreach (JsonMember member in source.Members)
        {
            if (member.Name is "$class" or "$slot")
            {
                continue;
            }

            _ = copy.Add(member.Name, member.Value);
        }

        return copy;
    }

    private static int CitySize(JsonObject resource)
    {
        if (resource["TerrainList"] is not JsonArray pairs)
        {
            return 0;
        }

        int count = 0;
        foreach (JsonValue pair in pairs.Items)
        {
            if (pair is JsonArray cells && cells.Items.Count == 2 && cells.Items[0] is JsonInteger terrain && terrain.Value >= 0)
            {
                count++;
            }
        }

        return count;
    }

    private static void WalkObjects(JsonValue value, Action<JsonObject> visit)
    {
        switch (value)
        {
            case JsonObject objectValue:
                visit(objectValue);
                foreach (JsonMember member in objectValue.Members)
                {
                    WalkObjects(member.Value, visit);
                }

                break;
            case JsonArray array:
                foreach (JsonValue item in array.Items)
                {
                    WalkObjects(item, visit);
                }

                break;
            default:
                break;
        }
    }

    private static void CollectClassIntegers(TreeValue value, string className, string memberName, List<long> found)
    {
        switch (value)
        {
            case ObjectNode node:
                if (node.ClassName == className && node.Find(memberName) is IntegerNode number)
                {
                    found.Add(number.Value);
                }

                foreach ((string _, TreeValue child) in node.Members)
                {
                    CollectClassIntegers(child, className, memberName, found);
                }

                break;
            case SlotListNode slots:
                foreach (SlotEntry entry in slots.Entries)
                {
                    CollectClassIntegers(entry.Value, className, memberName, found);
                }

                break;
            case ChildListNode children:
                foreach (ObjectNode child in children.Children)
                {
                    CollectClassIntegers(child, className, memberName, found);
                }

                break;
            case ListNode list:
                foreach (TreeValue item in list.Items)
                {
                    CollectClassIntegers(item, className, memberName, found);
                }

                break;
            default:
                break;
        }
    }

    private static void CollectIntegers(TreeValue value, string name, List<long> found)
    {
        switch (value)
        {
            case ObjectNode node:
                foreach ((string member, TreeValue child) in node.Members)
                {
                    if (member == name && child is IntegerNode number)
                    {
                        found.Add(number.Value);
                    }

                    CollectIntegers(child, name, found);
                }

                break;
            case SlotListNode slots:
                foreach (SlotEntry entry in slots.Entries)
                {
                    CollectIntegers(entry.Value, name, found);
                }

                break;
            case ChildListNode children:
                foreach (ObjectNode child in children.Children)
                {
                    CollectIntegers(child, name, found);
                }

                break;
            case ListNode list:
                foreach (TreeValue item in list.Items)
                {
                    CollectIntegers(item, name, found);
                }

                break;
            default:
                break;
        }
    }
}
