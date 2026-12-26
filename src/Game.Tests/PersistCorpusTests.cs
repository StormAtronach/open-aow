using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Formats.Original;
using Aow.Formats.Schema;
using Aow.Formats.Tree;
using Aow.Game.Draw;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Map;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace Aow.Game.Tests;

/// <summary>Every tree-persistable instance in the installed corpus matches the converter after an engine rewrite.</summary>
/// <remarks>
/// Eight sealed parts share this walk. A file goes to the part whose SHA-256 of the relative path,
/// with separators written as '/', has a first byte modulo 8 equal to that part.
/// In one process the parts share a static ledger and <see cref="PersistCorpusWatch"/> checks the union
/// after the engine collection, with no results folder. When <c>OPENAOW_CORPUS_PARTS</c> names a
/// directory, each part writes a file there and a later run of <see cref="PersistCorpusUnionTests"/>
/// reads the eight files. A missing part fails that check.
/// </remarks>
public abstract class PersistCorpusTests(ITestOutputHelper output)
{
    private static readonly string[] s_patterns =
        ["Scenario/Custom/*.hsm", "Scenario/Campaign/*.csm", "Scenario/Campaign/*.cam", "Release/*.ahl", "Release/*.hss", "TCMaps/*.hsm"];

    // These subclasses are in the installed scenarios and saves. TRaidAG, TScoutAG and the other
    // behavior groups are absent from those files. Items prove the bit array of
    // TCustomAbilityList, the ability-id list and the keyed ability data, item controls the keyed
    // items, the relation and tutorial lists the byte and integer lists with a stored default, and
    // race resources the unit index lists, diplomatic action lists the reference children of
    // EReferenceNode.
    // Class id 80 is shared with TEObject, so a created object is not named TAbilityList.
    // TSetupSettings is not a member of a map, campaign, hero list or save. Storm and animation
    // sprites are absent from these files. Diplomatic actions prove the proposal's case mapping,
    // the campaign files the world map campaign, its scenarios and pages and the transfer settings,
    // and the sound libraries and unit graphics the sound sequences.
    // The game set files hold the resources of units, heroes, items and abilities, which no map,
    // campaign, hero list or save stores. Each is a written object between two CRC words, read as
    // GameSetTests reads it.
    private static readonly (string Relative, string RootClass, string Engine)[] s_gameSetFiles =
    [
        ("Release/Ability.pfs", "AbilityControl", "game"),
        ("Release/Spells.pfs", "SpellControl", "game"),
        ("Release/Unitgfx.pfs", "UnitGFXResourceList", "game"),
        ("Release/Unitres.pfs", "UnitResourceList", "game"),
        ("Release/HERORES.PFS", "HeroResourceList", "game"),
        ("Release/ITEMGFX.PFS", "ItemGFXList", "game"),
        ("Release/FACERES.PFS", "FaceResourceList", "game"),
        ("Release/TEXT.pfs", "TextControl", "game"),
        ("Release/comb_res.pfs", "MapObjectResourceList", "tactical"),
    ];

    private static readonly string[] s_required =
    [
        "GuardAIGroup", "PassiveAIGroup", "FortifyAIGroup", "NormalAIGroup", "SkirmishAIGroup",
        "AIBudgetManager", "ResourceEditSettings", "GlobalMagicControl",
        "Item", "ItemControl", "PlayerDiplomaticRelations", "TutorialControl", "RaceResource",
        "DiplomaticActionList", "Army", "DefendersArmy", "PrisonersArmy", "Unit", "Hero", "Leader",
        "ProductionItem", "ProductionQueue", "UnitProduction",
        "Player", "PlayerList", "DiplomaticAction", "WorldMapCampaign", "WorldMapCampaignScenario", "CampaignScenarioPage",
        "CampaignTransferSettings", "EventLogbook", "EventLogList", "AIGroupManager", "GuardAreaAIGroup", "PatrolAIGroup",
        "SfxSequence", "SfxLibrary", "UnitGraphicsResource",
        "CombatParty", "CombatPlayer", "CombatUnit", "FastBattleUnit", "CombatLogbook",
    ];

    private static readonly string[] s_watched =
    [
"GuardAIGroup", "PassiveAIGroup", "FortifyAIGroup", "RaidAIGroup", "ScoutAIGroup", "NormalAIGroup", "SkirmishAIGroup",
        "GuardAreaAIGroup", "PatrolAIGroup", "RefugeAIGroup", "DefenderAIGroup", "AggressorAIGroup", "ExpanderAIGroup", "ScorcherAIGroup",
        "SuicidalAIGroup", "TransportAIGroup", "BehaviorAIGroup",
        "Storm", "IceStorm", "DeathStorm", "DivineStorm", "FireStorm", "LightningStorm", "PestilenceStorm", "BlastStorm",
        "Animation", "BloodShrineAnimation", "ImageSequenceAnimation", "SpringOfLifeAnimation", "TwinkleAnimation",
        "DamageCombatAction", "SelfDestructCombatAction", "TurnUndeadCombatAction", "RemotePlayer", "CustomAbilityList", "SetupSettings", "AIGroup",
        "AIBudgetManager", "ResourceEditSettings", "GlobalMagicControl",
        "Item", "ItemControl", "PlayerDiplomaticRelations", "TutorialControl",
        "CommandAbilityData", "CommandedAbilityData", "PossessedAbilityData", "ItemExplorationSiteEventLog",
        "RaceResource", "AIPlayerControl", "AbilityControl", "SpellControl",
        "DiplomaticActionList", "PlayerList", "EResourceList",
    ];

    private const int PartCount = 8;

    private readonly ITestOutputHelper _output = output;

    protected abstract int Part { get; }

    // TArmy.Destroy notifies AoWHSMap unless that map is being destroyed. A blank instance has no map.
    private static StrategicMap? s_reaper;

    [CorpusFact]
    public void CorpusInstancesMatchTheConverter()
    {
        IDisposable previousScope = EngineFixture.UseMap(EngineFixture.Engine.StrategicMapOrNull);
        StrategicMap map = new(null, holder: EngineFixture.Engine)
        {
            Status = HexSpriteMapStatuses.Destroying
        };
        s_reaper = map;
        // A player's write reads the current map (its seat, its connection type and the view
        // center), so the walk runs with the destroying map current.
        EngineFixture.SetMap(map);
        s_blocked.Clear();
        s_proved.Clear();
        s_refusers.Clear();
        s_levels.Clear();
        s_levelBlocks.Clear();
        // A unit's load looks its resource up in the game set, so the walk reads the installed
        // unit resources into the fixture's game set and puts the empty list back after.
        GamePack? gameSet = EngineFixture.Engine.GamePack;
        UnitResourceList emptyResources = gameSet.UnitResources;
        UnitResourceList unitResources = UnitResources();
        gameSet.UnitResources = unitResources;
        EngineClass[] enlisted = Enlist();
        try
        {
            FormatSchema schema = FormatSchema.Current;
            EnginePersistableFactory factory = new(EngineFixture.Engine);
            Dictionary<string, int> counts = [with(StringComparer.Ordinal)];
            int fileCount = 0;
            foreach ((string path, string relative) in CorpusInputs())
            {
                if (PartOf(relative) != Part)
                {
                    continue;
                }

                fileCount++;
                byte[] bytes = File.ReadAllBytes(path);
                Classification found = GameFiles.Classify(bytes, extension: Path.GetExtension(path));
                if (found.Format != DetectedFormat.Original || found.Profile is null || found.Kind is null)
                {
                    continue;
                }

                ImportResult imported = GameFiles.Import(bytes, found.Profile, found.Kind, fileName: relative);
                Assert.Equal(OwnFormat.CurrentVersion, ((JsonInteger)imported.Document["$version"]!).Value);
                (ObjectNode root, SchemaClass classValue) = RootOf(imported.Document, family: found.Profile.RootFamily, engine: found.Profile.Engine, schema);
                Walk(root, classValue, found.Profile.Engine, file: relative, schema, factory, counts);
            }
            foreach ((string relative, string rootClass, string engine) in s_gameSetFiles)
            {
                if (PartOf(relative) != Part)
                {
                    continue;
                }

                string path = Path.Combine(Root, relative);
                if (!File.Exists(path))
                {
                    continue;
                }

                fileCount++;
                byte[] bytes = File.ReadAllBytes(path);
                WrittenObjectProfile profile = new("pfs", kinds: ["pfs"], rootClass, engine);
                ImportResult imported = GameFiles.Import(bytes[4..^4], profile, kind: "pfs", fileName: relative);
                (ObjectNode root, SchemaClass classValue) = RootOf(imported.Document, family: rootClass, engine, schema);
                Walk(root, classValue, engine, file: relative, schema, factory, counts);
            }
            SortedSet<string> printed = [with(StringComparer.Ordinal)];
            foreach (KeyValuePair<string, int> pair in counts)
            {
                if (pair.Value > 0)
                {
                    _ = printed.Add(pair.Key);
                }
            }

            foreach (string name in printed)
            {
                _ = s_proved.TryGetValue(name, out int ok);
                _ = s_blocked.TryGetValue(name, out (int Count, string Reason) held);
                string line = held.Count == 0
                    ? $"{name} {ok}"
                    : $"{name} {ok} blocked {held.Count} {held.Reason}";
                _output.WriteLine(line);
                Console.WriteLine(line);
            }
            foreach (KeyValuePair<string, int> pair in s_refusers.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, comparer: StringComparer.Ordinal))
            {
                string line = $"refused {pair.Value} {pair.Key}";
                _output.WriteLine(line);
                Console.WriteLine(line);
            }
            Print($"part {Part.ToString(CultureInfo.InvariantCulture)} files {fileCount.ToString(CultureInfo.InvariantCulture)}");
            PrintLevels();
            RecordSight(fileCount);
        }
        finally
        {
            EngineFixture.Engine.UnregisterEngineClasses(enlisted);
            gameSet.UnitResources = emptyResources;
            unitResources.Dispose();
            s_reaper = null;
            previousScope.Dispose();
            map.Dispose();
        }
    }

    // The fixture engine enlists the classes the game registers when the engine starts. The game
    // enlists the event logs, the campaign pages and scenarios and the AI groups and budgets the saves
    // hold when its screens and the AI start, and the combat spell actions with the combat spells, so
    // the walk enlists every class of the session, event, AI, magic, interface, audio and combat
    // namespaces that the engine does not hold yet, and takes them out after. Each class id is
    // enlisted once.
    private static readonly string[] s_enlistedNamespaces =
        ["Aow.Game.Session", "Aow.Game.Events", "Aow.Game.AI", "Aow.Game.Magic", "Aow.Game.UI", "Aow.Game.Audio", "Aow.Game.Combat"];

    private static EngineClass[] Enlist()
    {
        Dictionary<int, EngineClass?> table = EngineFixture.Engine.ClassTable;
        Dictionary<int, EngineClass> added = [];
        foreach (EngineClass engineClass in EngineClass.All)
        {
            if (engineClass.Type.Assembly != typeof(GamePack).Assembly || engineClass.Type.Namespace is not { } space)
            {
                continue;
            }

            if (!s_enlistedNamespaces.Any(prefix => space == prefix || space.StartsWith($"{prefix}.", comparisonType: StringComparison.Ordinal)))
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

    // Unitres.pfs holds the stored object between two CRC words, and GameEngine.ReadFromFileCrc
    // reads the image between them.
    private static UnitResourceList UnitResources()
    {
        UnitResourceList list = new(null) { Holder = EngineFixture.Engine };
        byte[] bytes = File.ReadAllBytes(Path.Combine(Root, "Release", "Unitres.pfs"));
        EngineFixture.Engine.ReadObjectImage(bytes[4..^4], objectValue: list, progress: null, classTable: "game");
        return list;
    }

    // The walk goes over the tree of the document, so every object is one that an image can hold.
    private static (ObjectNode Root, SchemaClass Class) RootOf(JsonObject document, string family, string engine, FormatSchema schema)
    {
        JsonObject stored = (JsonObject)document["root"]!;
        SchemaClass classValue = schema.Get(stored["$class"] is JsonString name ? name.Value : family);
        JsonObject body = new();
        body.Members.AddRange(stored.Members.Where(static member => member.Name != "$class"));
        return (DocumentBackend.Read(body, classValue, schema, engine), classValue);
    }

    private static ObjectNode WithoutPlace(ObjectNode item)
    {
        ObjectNode node = new(null, slot: null);
        foreach ((string name, TreeValue value) in item.Members)
        {
            node.Add(name, value);
        }

        return node;
    }

    private static void Walk(ObjectNode item, SchemaClass classValue, string engine, string file, FormatSchema schema, EnginePersistableFactory factory, Dictionary<string, int> counts)
    {
        ObjectNode objectValue = WithoutPlace(item);
        if (IsMapLevel(classValue))
        {
            ProveLevel(objectValue, classValue, engine, file, schema);
        }
        else if (classValue.Name != "MapField" && s_engineTypes.TryGetValue(classValue.Name, out Type? type) && EngineObject.TreePersistenceRefusal(type) is null)
        {
            _ = counts.TryGetValue(classValue.Name, out int seen);
            counts[classValue.Name] = seen + 1;
            if (Prove(objectValue, classValue, engine, file, schema, factory))
            {
                _ = s_proved.TryGetValue(classValue.Name, out int ok);
                s_proved[classValue.Name] = ok + 1;
            }
        }
        foreach (SchemaProperty prop in classValue.Properties)
        {
            if (objectValue.Find(prop.Name) is { } value)
            {
                Visit(classValue, prop, value, engine, file, schema, factory, counts);
            }
        }
    }

    private static void Visit(SchemaClass classValue, SchemaProperty prop, TreeValue value, string engine, string file, FormatSchema schema, EnginePersistableFactory factory, Dictionary<string, int> counts)
    {
        switch (value)
        {
            case ObjectNode { ClassName: string name } created:
                Walk(created, classValue: schema.Get(name), engine, file, schema, factory, counts);
                break;
            case ObjectNode nested when prop.Codec is FixedObjectCodec fixedObject:
                Walk(nested, classValue: schema.Get(fixedObject.ClassName), engine, file, schema, factory, counts);
                break;
            case SlotListNode slots:
                foreach (SlotEntry entry in slots.Entries)
                {
                    Visit(classValue, prop, value: entry.Value, engine, file, schema, factory, counts);
                }

                break;
            case SequenceNode sequence:
                foreach (TreeValue item in sequence.Items)
                {
                    Visit(classValue, prop, value: item, engine, file, schema, factory, counts);
                }

                break;
            case ChildListNode children:
                foreach (ObjectNode child in children.Children)
                {
                    Visit(classValue, prop, value: child, engine, file, schema, factory, counts);
                }

                break;
            case GridNode grid:
                SchemaClass fieldClass = schema.Get(classValue.FieldClass ?? "MapField");
                foreach (ObjectNode field in grid.Fields)
                {
                    Walk(field, classValue: fieldClass, engine, file, schema, factory, counts);
                }

                break;
            case NestedDocumentNode map:
                Walk(map.Root, classValue: schema.Get(map.ClassName), engine, file, schema, factory, counts);
                break;
            default:
                break;
        }
    }

    private static bool Prove(ObjectNode objectValue, SchemaClass classValue, string engine, string file, FormatSchema schema, EnginePersistableFactory factory)
    {
        // MapContainer.ReadWrite makes its owner's map hold it, so a blank container with no map
        // cannot load. Its levels are proved on the direct path, and a constructed test proves it.
        if (classValue.Name == "MapContainer")
        {
            Block(classValue.Name, label: "fixture: a map container loads only into its map");
            return false;
        }

        try
        {
            byte[] image = OriginalBackend.Write(objectValue, classValue, schema, engine);
            // An image sequence draws its frame index from the picture generator when it loads, so every
            // load of the instance starts from the same game seed and the same picture seed.
            int seed = EngineFixture.Engine.Random.Seed;
            EngineObject loaded = Blank(classValue.Name);
            try
            {
                try
                {
                    BeginLoad(seed);
                    Load(loaded, image, classValue: classValue, engine: engine, factory: factory);
                }
                catch (Exception error) when (PortedExceptions.Is(error))
                {
                    // The fixture loads no game resources, so a part that needs one (a unit's
                    // resource) cannot load. Such an instance proves nothing either way.
                    Block(classValue.Name, label: $"fixture: {FixtureLabel(error)}");
                    return false;
                }
                catch (NullReferenceException error)
                {
                    // A hexagon sprite whose resource does not link reads that resource anyway
                    // (HexBridge.LinkToResource), and the fixture has no map for a sprite to
                    // place itself on. The stream load fails before the tree is involved.
                    Block(classValue.Name, label: $"fixture: null reference in {error.TargetSite?.DeclaringType?.Name}.{error.TargetSite?.Name}");
                    return false;
                }
                byte[] rewritten = Image(loaded, engine: engine);
                JsonObject expected = PilotImage.Decode(rewritten, className: classValue.Name, engine);
                ObjectNode tree = TreeWriter.Write(loaded, factory);
                ProjectedMembers.Omit(tree, classValue, schema);
                EqualJson(actual: DocumentBackend.Write(tree, classValue, schema, engine), expected: expected, label: $"{file} {classValue.Name} write");
                byte[] direct;
                try
                {
                    direct = OriginalBackend.Write(tree, classValue, schema, engine);
                }
                catch (ConversionException error) when (IsDirectRefusal(error))
                {
                    Block(classValue.Name, label: error.Diagnostic.Message);
                    return false;
                }
                EqualBytes(rewritten, direct, label: $"{file} {classValue.Name} original");
                EngineObject again = Blank(classValue.Name);
                try
                {
                    BeginLoad(seed);
                    TreeReader.Read(DocumentBackend.Read(expected, classValue, schema, engine), objectValue: again, factory, onError: Stop);
                    EqualBytes(PilotImage.Encode(expected, className: classValue.Name, engine), Image(again, engine: engine), label: $"{file} {classValue.Name} read");
                }
                finally
                {
                    Release(again);
                }
                EngineObject fromImage = Blank(classValue.Name);
                try
                {
                    ObjectNode read;
                    try
                    {
                        read = OriginalBackend.Read(image, classValue, schema, engine);
                    }
                    catch (ConversionException error) when (IsDirectRefusal(error))
                    {
                        Block(classValue.Name, label: error.Diagnostic.Message);
                        return false;
                    }
                    BeginLoad(seed);
                    TreeReader.Read(read, objectValue: fromImage, factory, onError: Stop);
                    EqualBytes(Image(loaded, engine: engine), actual: Image(fromImage, engine: engine), label: $"{file} {classValue.Name} read");
                }
                finally
                {
                    Release(fromImage);
                }
                // A catalog class with no id of its own refuses registry construction, so its copy refuses.
                if (CatalogIdentityTests.CatalogClassesThatRefuse.Contains(loaded.GetType()))
                {
                    _ = Assert.Throws<NotSupportedException>(() => loaded.Copy(EngineFixture.Engine));
                    return true;
                }
                // PE-3-h: a copy goes through the tree and loads what the stream copy of the
                // instance loaded (WriteEObject, then ReadEObject into a new object).
                BeginLoad(seed);
                EngineObject copied = loaded.Copy(EngineFixture.Engine);
                EngineObject streamCopied = Blank(classValue.Name);
                try
                {
                    BeginLoad(seed);
                    Load(streamCopied, image: Image(loaded, engine: engine), classValue: classValue, engine: engine, factory: factory);
                    EqualBytes(Image(streamCopied, engine: engine), actual: Image(copied, engine: engine), label: $"{file} {classValue.Name} copy");
                }
                finally
                {
                    Release(streamCopied);
                    Release(copied);
                }
            }
            finally
            {
                Release(loaded);
            }
            return true;
        }
        catch (InvalidOperationException error) when (IsTreeRefusal(error))
        {
            Block(classValue.Name, label: RefusalName(error));
            return false;
        }
        catch (Exception error) when (error is not XunitException)
        {
            throw new InvalidOperationException($"{file} {classValue.Name} failed. {error.Message}", innerException: error);
        }
    }

    // A map level and its fields have no engine proof here: the fixture loads no resources, so
    // every hexagon sprite fails its resource link, and a level needs a map to report progress
    // to. The constructed level of PersistEquivalenceTests proves them against the main visit. The
    // direct path proves every level of the corpus: the converter's image of the level, read into
    // a tree by the original backend, writes back the canonical image, the document backend writes
    // the converter's document of that image, and that document read back writes the same image.
    // The read keeps every value: the converter's document of the stored image equals the
    // document of the canonical image.
    private static readonly Dictionary<string, (int Levels, long Fields, long Sprites)> s_levels = [with(StringComparer.Ordinal)];
    private static readonly Dictionary<string, int> s_levelBlocks = [with(StringComparer.Ordinal)];

    private static bool IsMapLevel(SchemaClass classValue) => classValue.Properties.Any(prop => prop.Codec is MapFieldsCodec);

    private static void ProveLevel(ObjectNode level, SchemaClass classValue, string engine, string file, FormatSchema schema)
    {
        string label = $"{file} {classValue.Name}";
        byte[] image = OriginalBackend.Write(level, classValue, schema, engine);
        ObjectNode tree;
        byte[] direct;
        try
        {
            tree = OriginalBackend.Read(image, classValue, schema, engine);
            direct = OriginalBackend.Write(tree, classValue, schema, engine);
        }
        catch (ConversionException error) when (IsDirectRefusal(error))
        {
            _ = s_levelBlocks.TryGetValue(error.Diagnostic.Message, out int seen);
            s_levelBlocks[error.Diagnostic.Message] = seen + 1;
            return;
        }
        JsonObject expected = PilotImage.Decode(direct, className: classValue.Name, engine);
        EqualJson(PilotImage.Decode(image, className: classValue.Name, engine), expected, label: $"{label} direct read");
        EqualBytes(direct, PilotImage.Encode(expected, className: classValue.Name, engine), label: $"{label} direct canonical");
        EqualJson(expected, DocumentBackend.Write(tree, classValue, schema, engine), label: $"{label} direct document");
        EqualBytes(direct, OriginalBackend.Write(DocumentBackend.Read(expected, classValue, schema, engine), classValue, schema, engine), label: $"{label} direct document read");
        GridNode grid = (GridNode)tree.Find("Fields")!;
        long sprites = 0;
        foreach (ObjectNode field in grid.Fields)
        {
            if (field.Find("HexSpriteList") is SequenceNode sequence)
            {
                sprites += sequence.Items.Count;
            }
        }

        _ = s_levels.TryGetValue(classValue.Name, out (int Levels, long Fields, long Sprites) total);
        s_levels[classValue.Name] = (total.Levels + 1, total.Fields + grid.Fields.Count, total.Sprites + sprites);
    }

    private void PrintLevels()
    {
        int levels = 0;
        foreach ((string name, (int count, long fields, long sprites)) in s_levels.OrderBy(pair => pair.Key, comparer: StringComparer.Ordinal))
        {
            levels += count;
            Print($"direct {name} {count} levels, {fields} fields, {sprites} sprites");
        }
        foreach ((string message, int count) in s_levelBlocks.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, comparer: StringComparer.Ordinal))
        {
            levels += count;
            Print($"direct blocked {count} {message}");
        }
        Print($"direct levels {levels}");
        foreach (string message in s_levelBlocks.Keys)
        {
            Assert.False(message.Contains("map fields", comparisonType: StringComparison.Ordinal) || message.Contains("dynamic member", comparisonType: StringComparison.Ordinal),
                userMessage: $"A map level is refused for its fields or sprites: {message}");
        }
    }

    private void Print(string line)
    {
        _output.WriteLine(line);
        Console.WriteLine(line);
    }

    // An instance is proved only when the write and both reads finish. A refusal anywhere in the
    // closure blocks it. The label is the refusing class, or the direct-path diagnostic when no class is named.
    private static readonly Dictionary<string, int> s_proved = [with(StringComparer.Ordinal)];
    private static readonly Dictionary<string, (int Count, string Reason)> s_blocked = [with(StringComparer.Ordinal)];
    private static readonly Dictionary<string, int> s_refusers = [with(StringComparer.Ordinal)];

    private static void Block(string className, string label)
    {
        if (s_blocked.TryGetValue(className, out (int Count, string Reason) seen))
        {
            s_blocked[className] = (seen.Count + 1, seen.Reason);
        }
        else
        {
            s_blocked[className] = (1, label);
        }

        _ = s_refusers.TryGetValue(label, out int count);
        s_refusers[label] = count + 1;
    }

    private static string RefusalName(InvalidOperationException error)
    {
        const string prefix = "Class ";
        int nameEnd = error.Message.IndexOf(' ', startIndex: prefix.Length);
        return error.Message[prefix.Length..nameEnd];
    }

    private static bool IsDirectRefusal(ConversionException error)
    {
        string message = error.Diagnostic.Message;
        return message.StartsWith("The direct path does not store", comparisonType: StringComparison.Ordinal)
            || message.StartsWith("PE-2c still needs", comparisonType: StringComparison.Ordinal)
            || message.StartsWith("PE-3 still needs", comparisonType: StringComparison.Ordinal)
            || message.StartsWith("A record has no image.", comparisonType: StringComparison.Ordinal)
            || message.Contains("uses a case mapping.", comparisonType: StringComparison.Ordinal);
    }

    // Stored names pinned in names.csv by this part. The schema still uses these names.
    private static readonly HashSet<string> s_pinnedStored =
    [
        "ECustomNode", "ENode", "EReferenceNode", "EChangeNotifyNode", "EChangeNotifyEventList",
        "ESortNode", "EInverseSortNode", "ECustomOwner", "EControlStyleNode", "EControlStyleInverseSortNode",
        "EResourceList", "PlayerList",
    ];

    private static readonly Dictionary<string, Type?> s_engineTypes = BuildEngineTypes();

    private static Dictionary<string, Type?> BuildEngineTypes()
    {
        Dictionary<string, Type?> types = [];
        foreach (EngineClass engineClass in EngineClass.All)
        {
            if (engineClass.Type.Assembly != typeof(EngineObject).Assembly)
            {
                continue;
            }

            _ = types.TryAdd(engineClass.Type.Name, engineClass.Type);
            // A pinned class keeps its schema name while Type.Name changes. Nested stored names stay out of this set.
            if (s_pinnedStored.Contains(engineClass.StorageKey))
            {
                _ = types.TryAdd(engineClass.StorageKey, engineClass.Type);
            }
        }
        return types;
    }

    // A missing resource names its id, and a missing hexagon sprite set its path under the
    // fixture's temporary root (the stream's error text). The label keeps the class and the file
    // name, so one cause sums under one refuser line.
    private static string FixtureLabel(Exception error) => error switch
    {
        MapObjectResourceMissingException => Regex.Replace(error.Message, pattern: " -?[0-9]+$", replacement: ""),
        _ when error.Message.StartsWith(EngineFixture.Root, comparisonType: StringComparison.OrdinalIgnoreCase) =>
            $"no hexagon sprite set {Path.GetFileName(error.Message.Split(' ')[0]).ToUpperInvariant()}",
        _ => error.Message,
    };

    private static bool IsTreeRefusal(InvalidOperationException error)
    {
        string message = error.Message;
        const string prefix = "Class ";
        if (!message.StartsWith(prefix, comparisonType: StringComparison.Ordinal))
        {
            return false;
        }

        int nameEnd = message.IndexOf(' ', startIndex: prefix.Length);
        if (nameEnd < 0)
        {
            return false;
        }

        string name = message[prefix.Length..nameEnd];
        return s_engineTypes.TryGetValue(name, out Type? type) && EngineObject.TreePersistenceRefusal(type) == message;
    }

    private static void Release(EngineObject objectValue)
    {
        IDisposable previousScope = EngineFixture.UseMap(EngineFixture.Engine.StrategicMapOrNull);
        EngineFixture.SetMap(s_reaper);
        try
        {
            objectValue.Dispose();
        }
        finally
        {
            previousScope.Dispose();
        }
    }

    // StorageKey rebuilds the qualified name on every read. The walk asks for a blank instance of the
    // same classes many times, so the first call stores the catalog and later calls look up the name.
    // The scan returns the first class for a storage key, and the cache keeps that one.
    private static Dictionary<string, EngineClass>? s_byStorageKey;

    private static Dictionary<string, EngineClass> StorageKeys()
    {
        if (s_byStorageKey is not null)
        {
            return s_byStorageKey;
        }

        Dictionary<string, EngineClass> byStorageKey = [with(StringComparer.Ordinal)];
        foreach (EngineClass engineClass in EngineClass.All)
        {
            _ = byStorageKey.TryAdd(engineClass.StorageKey, engineClass);
        }

        s_byStorageKey = byStorageKey;
        return byStorageKey;
    }

    private static EngineObject Blank(string className)
        => StorageKeys().TryGetValue(className, out EngineClass? found) && found is not null
            ? CatalogIdentityTests.CatalogClassesThatRefuse.Contains(found.Type)
                ? CatalogIdentityTests.CreateWithStandInId(found.Type, holder: EngineFixture.Engine)
                : found.CreateInstance(null, holder: EngineFixture.Engine)
            : throw new InvalidOperationException($"The engine has no class {className}.");

    // Both loads stop on a nested error, so a dropped part fails the comparison instead of
    // vanishing from both sides.
    private static void Stop(string message, out bool continueLoad) => continueLoad = false;

    private static void Load(EngineObject objectValue, byte[] image, SchemaClass classValue, string engine, EnginePersistableFactory factory) => TreeReader.Read(OriginalBackend.Read(image, classValue: classValue, schema: FormatSchema.Current, engine: engine), objectValue: objectValue, factory: factory, onError: Stop);

    private static byte[] Image(EngineObject objectValue, string engine)
    {
        EnginePersistableFactory factory = new(EngineFixture.Engine);
        ObjectNode root = TreeWriter.Write(objectValue, factory: factory);
        SchemaClass classValue = FormatSchema.Current.Get(factory.ClassName(objectValue));
        ProjectedMembers.Omit(root, classValue, schema: FormatSchema.Current);
        return OriginalBackend.Write(root, classValue: classValue, schema: FormatSchema.Current, engine: engine);
    }

    private static void EqualJson(JsonObject expected, JsonObject actual, string label)
    {
        byte[] left = JsonWriter.ToUtf8(expected);
        byte[] right = JsonWriter.ToUtf8(actual);
        if (left.AsSpan().SequenceEqual(right))
        {
            return;
        }

        Assert.Fail($"{label} at {FirstDifference(expected, actual, path: "")}");
    }

    private static string FirstDifference(JsonValue expected, JsonValue actual, string path)
    {
        if (expected is JsonObject left && actual is JsonObject right)
        {
            int count = Math.Max(left.Members.Count, right.Members.Count);
            for (int i = 0; i < count; i++)
            {
                if (i >= left.Members.Count)
                {
                    return $"{Join(path, right.Members[i].Name)} extra";
                }

                if (i >= right.Members.Count)
                {
                    return $"{Join(path, left.Members[i].Name)} missing";
                }

                JsonMember one = left.Members[i];
                JsonMember other = right.Members[i];
                if (!string.Equals(one.Name, other.Name, comparisonType: StringComparison.Ordinal))
                {
                    return string.Create(CultureInfo.InvariantCulture, handler: $"{path} member {i} {one.Name} / {other.Name}");
                }

                string nested = FirstDifference(one.Value, other.Value, path: Join(path, one.Name));
                if (nested.Length != 0)
                {
                    return nested;
                }
            }
            return "";
        }
        if (expected is JsonArray leftItems && actual is JsonArray rightItems)
        {
            int count = Math.Max(leftItems.Items.Count, rightItems.Items.Count);
            for (int i = 0; i < count; i++)
            {
                string at = string.Create(CultureInfo.InvariantCulture, handler: $"{path}[{i}]");
                if (i >= leftItems.Items.Count)
                {
                    return $"{at} extra";
                }

                if (i >= rightItems.Items.Count)
                {
                    return $"{at} missing";
                }

                string nested = FirstDifference(leftItems.Items[i], rightItems.Items[i], path: at);
                if (nested.Length != 0)
                {
                    return nested;
                }
            }
            return "";
        }
        byte[] expectedBytes = JsonWriter.ToUtf8(expected);
        byte[] actualBytes = JsonWriter.ToUtf8(actual);
        if (expectedBytes.AsSpan().SequenceEqual(actualBytes))
        {
            return "";
        }

        string text = Encoding.UTF8.GetString(actualBytes);
        if (text.Length > 80)
        {
            text = text[..80];
        }

        return $"{path} {text}";
    }

    private static string Join(string path, string name) => path.Length == 0 ? name : $"{path}.{name}";

    private static void BeginLoad(int seed)
    {
        EngineFixture.Engine.Random.Seed = seed;
        PresentationRandom.SetSeed(seed, emulate: false);
    }

    private static void EqualBytes(byte[] expected, byte[] actual, string label)
    {
        if (expected.AsSpan().SequenceEqual(actual))
        {
            return;
        }

        Assert.Fail($"{label} at {expected.AsSpan().CommonPrefixLength(actual)}");
    }

    private static string Root => InstalledSave.Root;

    // UnitResources reads Release/Unitres.pfs before the walk. The game-set loop
    // continues when one of its other members is absent, so that loop is not this gate.
    internal static string? SkipReason
        => InstalledSave.ConfiguredRoot is not { } root
            ? ConfiguredPaths.MissingGameRootEnvironmentMessage
            : InstalledContent.Missing(
                root,
                shipped: ["Release/Release.hss", "Scenario/Custom", "Release/Unitres.pfs"],
                savesDirectory: null,
                playedSaveName: null,
                requireGameRoot: true) ?? MissingPlayedSave();

    private static string? MissingPlayedSave()
    {
        foreach (string name in TestData.PlayedSaveNames)
        {
            if (TestData.MissingSaveMessage(name) is { } missing)
            {
                return missing;
            }
        }

        return null;
    }

    private static IEnumerable<(string Path, string Label)> CorpusInputs()
    {
        foreach (string relative in Files())
        {
            yield return (Path.Combine(Root, relative), relative);
        }

        foreach (string name in TestData.PlayedSaveNames)
        {
            string? path = TestData.Save(name);
            if (path is null || !File.Exists(path))
            {
                continue;
            }

            yield return (path, "saves/" + name);
        }
    }

    private static IEnumerable<string> Files()
    {
        if (InstalledSave.ConfiguredRoot is not { } root)
        {
            yield break;
        }

        foreach (string pattern in s_patterns)
        {
            string directory = Path.Combine(root, Path.GetDirectoryName(pattern)!);
            if (!Directory.Exists(directory))
            {
                continue;
            }

            foreach (string file in Directory.EnumerateFiles(directory, searchPattern: Path.GetFileName(pattern), enumerationOptions: new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive }))
            {
                yield return Path.GetRelativePath(root, path: file);
            }
        }
    }

    private static int PartOf(string relative)
    {
        string normalized = relative.Replace('\\', '/');
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return hash[0] % PartCount;
    }

    private sealed record PartSight(
        int FileCount,
        Dictionary<string, int> Proved,
        Dictionary<string, (int Count, string Reason)> Blocked,
        Dictionary<string, int> Refusers);

    private static readonly Lock s_sightGate = new();

    private static readonly Dictionary<int, PartSight> s_sights = [];

    internal static string? SharedDirectory
        => Environment.GetEnvironmentVariable("OPENAOW_CORPUS_PARTS") is { Length: > 0 } directory ? directory : null;

    private void RecordSight(int fileCount)
    {
        PartSight sight = new(fileCount, Proved: Copy(s_proved), Blocked: Copy(s_blocked), Refusers: Copy(s_refusers));
        lock (s_sightGate)
        {
            s_sights[Part] = sight;
        }

        if (SharedDirectory is { } directory)
        {
            _ = Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, PartFileName(Part)), contents: FormatSight(sight));
        }
    }

    internal static void FinishUnion()
    {
        if (s_sights.Count == 0 || SharedDirectory is not null)
        {
            return;
        }

        RequireComplete(s_sights.Keys);
        CheckMerged(s_sights);
    }

    internal static void RequireComplete(IEnumerable<int> parts)
    {
        HashSet<int> present = [.. parts];
        List<string> missing = [];
        for (int part = 0; part < PartCount; part++)
        {
            if (!present.Contains(part))
            {
                missing.Add(part.ToString(CultureInfo.InvariantCulture));
            }
        }

        if (missing.Count > 0)
        {
            Assert.Fail($"Corpus parts are missing: {string.Join(", ", values: missing)}.");
        }
    }

    internal static void CheckFiles(string directory)
    {
        Dictionary<int, PartSight> sights = [];
        List<string> missing = [];
        for (int part = 0; part < PartCount; part++)
        {
            string path = Path.Combine(directory, PartFileName(part));
            if (!File.Exists(path))
            {
                missing.Add(part.ToString(CultureInfo.InvariantCulture));
                continue;
            }

            sights[part] = ReadPart(path);
        }

        if (missing.Count > 0)
        {
            Assert.Fail($"Corpus parts are missing: {string.Join(", ", values: missing)}.");
        }

        CheckMerged(sights);
    }

    private static void CheckMerged(IReadOnlyDictionary<int, PartSight> sights)
    {
        Dictionary<string, int> proved = [with(StringComparer.Ordinal)];
        Dictionary<string, (int Count, string Reason)> blocked = [with(StringComparer.Ordinal)];
        Dictionary<string, int> refusers = [with(StringComparer.Ordinal)];
        int walked = 0;
        foreach (PartSight sight in sights.Values)
        {
            walked += sight.FileCount;
            foreach (KeyValuePair<string, int> pair in sight.Proved)
            {
                _ = proved.TryGetValue(pair.Key, out int count);
                proved[pair.Key] = count + pair.Value;
            }

            foreach (KeyValuePair<string, (int Count, string Reason)> pair in sight.Blocked)
            {
                blocked[pair.Key] = blocked.TryGetValue(pair.Key, out (int Count, string Reason) seen)
                    ? (seen.Count + pair.Value.Count, seen.Reason)
                    : pair.Value;
            }

            foreach (KeyValuePair<string, int> pair in sight.Refusers)
            {
                _ = refusers.TryGetValue(pair.Key, out int count);
                refusers[pair.Key] = count + pair.Value;
            }
        }

        SortedSet<string> printed = [with(StringComparer.Ordinal)];
        foreach (string name in proved.Keys)
        {
            _ = printed.Add(name);
        }

        foreach (string name in blocked.Keys)
        {
            _ = printed.Add(name);
        }

        foreach (string name in s_watched)
        {
            _ = printed.Add(name);
        }

        foreach (string name in printed)
        {
            _ = proved.TryGetValue(name, out int ok);
            _ = blocked.TryGetValue(name, out (int Count, string Reason) held);
            string line = held.Count == 0
                ? $"{name} {ok}"
                : $"{name} {ok} blocked {held.Count} {held.Reason}";
            Console.WriteLine(line);
        }

        foreach (KeyValuePair<string, int> pair in refusers.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, comparer: StringComparer.Ordinal))
        {
            Console.WriteLine($"refused {pair.Value} {pair.Key}");
        }

        foreach (string name in s_required)
        {
            _ = proved.TryGetValue(name, out int ok);
            _ = blocked.TryGetValue(name, out (int Count, string Reason) held);
            Assert.True(ok > 0, userMessage: $"{name} has no proved instance in the corpus. {held.Reason ?? ""}");
        }

        int expected = SingleWalkFileCount();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, handler: $"corpus files {walked}"));
        Assert.Equal(expected, walked);
    }

    private static int SingleWalkFileCount()
    {
        int count = CorpusInputs().Count();
        foreach ((string relative, _, _) in s_gameSetFiles)
        {
            if (File.Exists(Path.Combine(Root, relative)))
            {
                count++;
            }
        }

        return count;
    }

    private static string PartFileName(int part) => string.Create(CultureInfo.InvariantCulture, handler: $"part-{part}.txt");

    private static string OneLine(string text) => text.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

    private static string FormatSight(PartSight sight)
    {
        StringBuilder text = new();
        _ = text.Append("files\t").Append(sight.FileCount.ToString(CultureInfo.InvariantCulture)).Append('\n');
        foreach (KeyValuePair<string, int> pair in sight.Proved.OrderBy(pair => pair.Key, comparer: StringComparer.Ordinal))
        {
            _ = text.Append("proved\t").Append(OneLine(pair.Key)).Append('\t').Append(pair.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
        }

        foreach (KeyValuePair<string, (int Count, string Reason)> pair in sight.Blocked.OrderBy(pair => pair.Key, comparer: StringComparer.Ordinal))
        {
            _ = text.Append("blocked\t").Append(OneLine(pair.Key)).Append('\t')
                .Append(pair.Value.Count.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(OneLine(pair.Value.Reason)).Append('\n');
        }

        foreach (KeyValuePair<string, int> pair in sight.Refusers.OrderBy(pair => pair.Key, comparer: StringComparer.Ordinal))
        {
            _ = text.Append("refused\t").Append(pair.Value.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(OneLine(pair.Key)).Append('\n');
        }

        return text.ToString();
    }

    private static PartSight ReadPart(string path)
    {
        Dictionary<string, int> proved = [with(StringComparer.Ordinal)];
        Dictionary<string, (int Count, string Reason)> blocked = [with(StringComparer.Ordinal)];
        Dictionary<string, int> refusers = [with(StringComparer.Ordinal)];
        int files = 0;
        foreach (string line in File.ReadLines(path))
        {
            string[] field = line.Split('\t');
            switch (field[0])
            {
                case "files" when field.Length == 2:
                    files = int.Parse(field[1], provider: CultureInfo.InvariantCulture);
                    break;
                case "proved" when field.Length == 3:
                    proved[field[1]] = int.Parse(field[2], provider: CultureInfo.InvariantCulture);
                    break;
                case "blocked" when field.Length == 4:
                    blocked[field[1]] = (int.Parse(field[2], provider: CultureInfo.InvariantCulture), field[3]);
                    break;
                case "refused" when field.Length == 3:
                    refusers[field[2]] = int.Parse(field[1], provider: CultureInfo.InvariantCulture);
                    break;
                default:
                    throw new InvalidOperationException($"The corpus part file {path} has an unreadable line.");
            }
        }

        return new PartSight(files, proved, blocked, refusers);
    }

    private static Dictionary<string, int> Copy(Dictionary<string, int> source)
    {
        Dictionary<string, int> copy = [with(StringComparer.Ordinal)];
        foreach (KeyValuePair<string, int> pair in source)
        {
            copy[pair.Key] = pair.Value;
        }

        return copy;
    }

    private static Dictionary<string, (int Count, string Reason)> Copy(Dictionary<string, (int Count, string Reason)> source)
    {
        Dictionary<string, (int Count, string Reason)> copy = [with(StringComparer.Ordinal)];
        foreach (KeyValuePair<string, (int Count, string Reason)> pair in source)
        {
            copy[pair.Key] = pair.Value;
        }

        return copy;
    }
}

[Collection("Engine")]
[EngineState]
public sealed class PersistCorpusPart0Tests(ITestOutputHelper output) : PersistCorpusTests(output)
{
    protected override int Part => 0;
}

[Collection("Engine")]
[EngineState]
public sealed class PersistCorpusPart1Tests(ITestOutputHelper output) : PersistCorpusTests(output)
{
    protected override int Part => 1;
}

[Collection("Engine")]
[EngineState]
public sealed class PersistCorpusPart2Tests(ITestOutputHelper output) : PersistCorpusTests(output)
{
    protected override int Part => 2;
}

[Collection("Engine")]
[EngineState]
public sealed class PersistCorpusPart3Tests(ITestOutputHelper output) : PersistCorpusTests(output)
{
    protected override int Part => 3;
}

[Collection("Engine")]
[EngineState]
public sealed class PersistCorpusPart4Tests(ITestOutputHelper output) : PersistCorpusTests(output)
{
    protected override int Part => 4;
}

[Collection("Engine")]
[EngineState]
public sealed class PersistCorpusPart5Tests(ITestOutputHelper output) : PersistCorpusTests(output)
{
    protected override int Part => 5;
}

[Collection("Engine")]
[EngineState]
public sealed class PersistCorpusPart6Tests(ITestOutputHelper output) : PersistCorpusTests(output)
{
    protected override int Part => 6;
}

[Collection("Engine")]
[EngineState]
public sealed class PersistCorpusPart7Tests(ITestOutputHelper output) : PersistCorpusTests(output)
{
    protected override int Part => 7;
}

/// <summary>The eight corpus parts are one walk. A missing part fails, in memory and in the shared folder.</summary>
public sealed class PersistCorpusUnionTests
{
    [Fact]
    public void AMissingPartFails()
    {
        FailException error = Assert.Throws<FailException>(() => PersistCorpusTests.RequireComplete([0, 1, 2, 3, 4, 5, 6]));
        Assert.Contains(expectedSubstring: "7", actualString: error.Message);
    }

    [Fact]
    public void AMissingPartFileFailsTheUnion()
    {
        string directory = Directory.CreateTempSubdirectory("openaow-corpus-union-").FullName;
        try
        {
            for (int part = 0; part < 7; part++)
            {
                File.WriteAllText(Path.Combine(directory, string.Create(CultureInfo.InvariantCulture, handler: $"part-{part}.txt")), contents: "files\t0\n");
            }

            FailException error = Assert.Throws<FailException>(() => PersistCorpusTests.CheckFiles(directory));
            Assert.Contains(expectedSubstring: "7", actualString: error.Message);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void TheSharedFolderFailsWhenAPartIsMissing()
    {
        if (PersistCorpusTests.SharedDirectory is not { } directory)
        {
            return;
        }

        PersistCorpusTests.CheckFiles(directory);
    }
}

/// <summary>
/// After the engine collection, checks the in-memory union of the corpus parts.
/// One process needs no results folder. A process that sets OPENAOW_CORPUS_PARTS writes part files
/// and leaves the eight-file check to PersistCorpusUnionTests, so one shard can finish alone.
/// </summary>
public sealed class PersistCorpusWatch : IDisposable
{
    public void Dispose() => PersistCorpusTests.FinishUnion();
}
