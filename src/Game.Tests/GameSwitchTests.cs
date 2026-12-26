using System.Text;
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Game.AI.Groups;
using Aow.Game.Saves;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

/// <summary>
/// The game's switch to its own documents (own-formats.md 2.7, 4.1 and 4.2): every refusal of
/// the 2.7 table happens before the engine touches the live game, a valid edit reaches the
/// engine image unchanged, and saves replace their files atomically.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class GameSwitchTests
{
    private static JsonObject ShippedSave() => GameFiles.Import(File.ReadAllBytes(InstalledSave.Save), GameProfile.WorldMap.Profile, kind: "save", fileName: "After the Fall.asg").Document;

    private static JsonObject Root(JsonObject document) => (JsonObject)document["root"]!;

    private static JsonArray Players(JsonObject root) => (JsonArray)root["Players"]!;

    // The number of a player is its position.
    private static JsonObject Player(JsonObject document, int number) => (JsonObject)Players(Root(document)).Items[number];

    // The first object of the document that has the data of two abilities.
    private static JsonArray AbilityData(JsonValue value)
        => Objects(value).Select(static item => item["AbilityData"]).OfType<JsonArray>().First(static data => data.Items.Count > 1);

    private static IEnumerable<JsonObject> Objects(JsonValue value) => value switch
    {
        JsonObject item => item.Members.SelectMany(static member => Objects(member.Value)).Prepend(item),
        JsonArray list => list.Items.SelectMany(Objects),
        _ => [],
    };

    private static JsonObject Container(JsonObject document) => (JsonObject)Root(document)["Map"]!;

    private static JsonObject Level(JsonObject document) => (JsonObject)((JsonObject)Container(document)["Levels"]!)["Surface"]!;

    private static JsonArray GroundRows(JsonObject document) => (JsonArray)((JsonObject)Level(document)["Ground"]!)["Rows"]!;

    private static void Replace(JsonObject value, string member, JsonValue replacement) => value.Find(member)!.Value = replacement;

    /// <summary>Another width of the map, with levels of that width that hold nothing.</summary>
    private static void Widen(JsonObject document, int width)
    {
        Replace(Container(document), member: "Width", replacement: new JsonInteger(width));
        ((JsonObject)Container(document)["Levels"]!).Members.ForEach(static level => level.Value = new JsonObject());
    }

    public static TheoryData<string, string> Refusals => new()
    {
        { "removed-referenced-child", Codes.Reference },
        { "unknown-class", Codes.UnknownClass },
        { "incompatible-class", Codes.ClassFamily },
        { "duplicate-slot", Codes.Slot },
        { "row-length", Codes.Dimensions },
        { "row-count", Codes.Dimensions },
        { "stated-level-height", Codes.Computed },
        { "storage-range", Codes.Range },
        { "unknown-member", Codes.UnknownMember },
        { "mistyped-reserved-member", Codes.ReservedMember },
        { "missing-required-child", Codes.Required },
        { "dangling-turn-order", Codes.Reference },
        { "container-width-zero", Codes.Range },
        { "container-width-300", Codes.Range },
        { "container-width-mismatch", Codes.Dimensions },
        { "stated-level-count", Codes.Computed },
        { "stated-level-index", Codes.Computed },
        { "stated-player-index", Codes.Computed },
        { "stated-place", Codes.Computed },
        { "stated-hero-copy", Codes.Computed },
    };

    private static void Edit(JsonObject document, string edit)
    {
        JsonObject root = Root(document);
        JsonArray players = Players(root);
        switch (edit)
        {
            case "removed-referenced-child":
                // The last player leaves, and the others keep their numbers.
                players.Items.RemoveAt(players.Items.Count - 1);
                Replace(root, member: "CurrentPlayer", replacement: new JsonInteger(players.Items.Count));
                break;
            case "unknown-class":
                Replace(Player(document, number: 2), member: "$class", replacement: new JsonString("TNoSuchPlayer"));
                break;
            case "incompatible-class":
                // A known class of the game table that is not a world map root.
                Replace(root, member: "$class", replacement: new JsonString("GamePack"));
                break;
            case "duplicate-slot":
                JsonArray data = AbilityData(root);
                Replace((JsonObject)data.Items[1], member: "Ability", replacement: ((JsonObject)data.Items[0])["Ability"]!);
                break;
            case "row-length":
                GroundRows(document).Items[0] = new JsonString(((JsonString)GroundRows(document).Items[0]).Value.Split(' ', count: 2)[1]);
                break;
            case "row-count":
                GroundRows(document).Items.RemoveAt(0);
                break;
            case "stated-level-height":
                _ = Level(document).Add("Height", Container(document)["Height"]!);
                break;
            case "storage-range":
                Replace(root, member: "Day", replacement: new JsonInteger(1L << 40));
                break;
            case "unknown-member":
                _ = root.Add("Dya", new JsonInteger(3));
                break;
            case "mistyped-reserved-member":
                _ = Player(document, number: 2).Add("$slott", new JsonInteger(2));
                break;
            case "missing-required-child":
                Replace(root, member: "Map", replacement: new JsonArray());
                break;
            case "dangling-turn-order":
                ((JsonArray)root["TurnOrder"]!).Items.Add(new JsonInteger(40));
                break;
            case "container-width-zero":
                Widen(document, width: 0);
                break;
            case "container-width-300":
                Widen(document, width: 300);
                break;
            case "container-width-mismatch":
                Replace(Container(document), member: "Width", replacement: new JsonInteger(((JsonInteger)Container(document)["Width"]!).Value + 1));
                break;
            case "stated-level-count":
                _ = Container(document).Add("LevelCount", new JsonInteger(((JsonObject)Container(document)["Levels"]!).Members.Count));
                break;
            case "stated-level-index":
                _ = Level(document).Add("HexLevel", new JsonInteger(1));
                break;
            case "stated-player-index":
                _ = Player(document, number: 2).Add("PlayerIndex", new JsonInteger(2));
                break;
            case "stated-place":
                _ = ((JsonObject)Objects(root).Select(static item => item["Things"]).OfType<JsonArray>().SelectMany(static list => list.Items).First(static item => item is JsonObject sprite && sprite["$class"] is JsonString { Value: "City" })).Add("HexX", new JsonInteger(1));
                break;
            case "stated-hero-copy":
                _ = root.Add("HeroControlCopy", root["HeroControl"]!);
                break;
            default:
                throw new ArgumentException(edit);
        }
    }

    // own-formats.md 2.7: each refusal names its code and location, and the live map object, its
    // state and the source file stay exactly as they were.
    [PlayedSaveTheory]
    [MemberData(nameof(Refusals))]
    public void RefusedEditLeavesTheLiveGameAndTheFileIntact(string edit, string code)
    {
        JsonObject document = ShippedSave();
        Edit(document, edit);
        string directory = Path.Combine(EngineFixture.Root, "Save");
        _ = Directory.CreateDirectory(directory);
        string file = Path.Combine(directory, $"{edit}.asg");
        byte[] bytes = GameFiles.Write(document);
        File.WriteAllBytes(file, bytes);
        GameEngine engine = EngineFixture.Engine;
        StrategicMap live = EngineFixture.Configure(new StrategicMap(null!, holder: EngineFixture.Engine), value =>
        {
            value.Day = 7;
            value.MapName = "live";
        });
        GameMap? previous = engine.HexSpriteMap;
        engine.SetHexSpriteMapWithoutCurrentMap(live);
        try
        {
            engine.LoadHsm(file, edit: false, progress: null!, profile: GameProfile.WorldMap);
            Assert.Same(live, engine.HexSpriteMap);
            Assert.Equal(7, live.Day);
            Assert.Equal("live", live.MapName);
            Assert.Equal(bytes, File.ReadAllBytes(file));
            FileLogRecord? failure = FileBoundary.LastFailure;
            Assert.NotNull(failure);
            Assert.Equal(file, failure.Path);
            Assert.Equal(code, failure.Report.Error!.Code);
            Assert.True(failure.Report.Error.Span.IsKnown, userMessage: "an own-document refusal points at a line and column");
            Assert.Equal(DetectedFormat.OwnJson.ToString(), failure.Report.Format);
        }
        finally
        {
            engine.SetHexSpriteMapWithoutCurrentMap(previous);
            File.Delete(file);
        }
    }

    // A campaign autosave at the first new day of the campaign's first map (Keepers, Halfling1):
    // the embedded map's turn order names its own players, slot 0 the independent player. The
    // references of a nested map resolve in the nested map, never in the campaign root, which
    // has no players (the paths-campaign-map frames fixture).
    [InstalledFact("Scenario/Campaign/Keepers.CAM", "Scenario/Campaign/Halfling1.csm")]
    public void CampaignSaveAtTheFirstNewDayKeepsTheNestedMapReferences()
    {
        string campaignDirectory = Path.Combine(InstalledSave.Root, "Scenario", "Campaign");
        JsonObject campaign = GameFiles.Import(File.ReadAllBytes(Path.Combine(campaignDirectory, "Keepers.CAM")), GameProfile.Campaign.Profile, kind: "campaign").Document;
        JsonObject map = GameFiles.Import(File.ReadAllBytes(Path.Combine(campaignDirectory, "Halfling1.csm")), GameProfile.WorldMap.Profile, kind: "campaign-map").Document;
        JsonObject mapRoot = Root(map);
        JsonArray items = new JsonArray().Add(new JsonInteger(0)).Add(new JsonInteger(1)).Add(new JsonInteger(2));
        _ = mapRoot.Remove("TurnOrder");
        _ = mapRoot.Add("TurnOrder", items);
        Assert.Equal(3, Players(mapRoot).Items.Count);
        Root(campaign).Members.Insert(1, item: new JsonMember("Map", new JsonObject().Add("$container", map["$container"]!).Add("root", mapRoot)));
        Replace(campaign, member: "$kind", replacement: new JsonString("campaign-save"));
        byte[] image = GameFiles.ExportImage(GameFiles.Read(GameFiles.Write(campaign)).Document);

        GameFileTree tree = GameBoundary.ReadImageTree(image, use: GameProfile.Campaign);
        GameFileResult saved = GameBoundary.PrepareSave(tree.Root, className: tree.ClassName, fileName: "autosave.acg", use: GameProfile.Campaign, validators: FormatMapping.Validators);
        Assert.True(saved.Succeeded, userMessage: saved.Report.Error?.ToString());
        GameFileResult loaded = GameBoundary.PrepareLoad(saved.Bytes!, fileName: "autosave.acg", use: GameProfile.Campaign, FormatMapping.Validators);
        Assert.True(loaded.Succeeded, userMessage: loaded.Report.Error?.ToString());
        Assert.Equal(image, loaded.Bytes);

        _ = items.Add(new JsonInteger(7));
        GameFileResult refused = GameBoundary.PrepareLoad(GameFiles.Write(campaign), fileName: "autosave.acg", use: GameProfile.Campaign, FormatMapping.Validators);
        Assert.Equal(Codes.Reference, refused.Report.Error!.Code);
        Assert.Equal("root.Map.root.TurnOrder[3]", refused.Report.Error.Path);
        Assert.Contains("root.Map.root.Players", refused.Report.Error.Message);
    }

    [PlayedSaveFact]
    public void RemovedReferencedChildNamesTheReferenceAndItsDomain()
    {
        JsonObject document = ShippedSave();
        Edit(document, edit: "removed-referenced-child");
        GameFileResult result = GameBoundary.PrepareLoad(GameFiles.Write(document), fileName: "edited.asg", use: GameProfile.WorldMap, FormatMapping.Validators);
        Assert.False(result.Succeeded);
        Assert.Equal("refused", result.Report.Validation);
        Assert.Equal("root.CurrentPlayer", result.Report.Error!.Path);
        Assert.Equal("12", result.Report.Error.Value);
        Assert.Contains("root.Players", result.Report.Error.Message);
    }

    [PlayedSaveFact]
    public void RemovedUnreferencedChildIsAccepted()
    {
        // own-formats.md 2.7: the last player leaves, so the others keep their numbers. Player 12 is
        // in TurnOrder, so the turn order loses it too.
        JsonObject document = ShippedSave();
        JsonObject root = Root(document);
        Players(root).Items.RemoveAt(12);
        ((JsonArray)root["TurnOrder"]!).Items.RemoveAt(12);
        GameFileResult result = GameBoundary.PrepareLoad(GameFiles.Write(document), fileName: "edited.asg", use: GameProfile.WorldMap, FormatMapping.Validators);
        Assert.True(result.Succeeded, userMessage: result.Report.Error?.ToString());
        JsonObject image = GameFiles.ImportImage(result.Bytes!, GameProfile.WorldMap.Profile, kind: "save").Document;
        Assert.Equal(12, Players(Root(image)).Items.Count);
    }

    // own-formats.md 2.10 and 5.2: a valid hand edit reaches the engine image, and the image read
    // back is the edited document with nothing else changed.
    [PlayedSaveFact]
    public void ValidEditKeepsEverythingElseIdentical()
    {
        JsonObject document = ShippedSave();
        JsonObject root = Root(document);
        long day = ((JsonInteger)root["Day"]!).Value;
        Replace(root, member: "Day", replacement: new JsonInteger(day + 1));
        Replace(root, member: "DefendersSeed", replacement: new JsonInteger(123456789));
        byte[] edited = GameFiles.Write(document);
        GameFileResult result = GameBoundary.PrepareLoad(edited, fileName: "edited.asg", use: GameProfile.WorldMap, FormatMapping.Validators);
        Assert.True(result.Succeeded, userMessage: result.Report.Error?.ToString());
        Assert.Equal("not applicable: own document", result.Report.OriginalRoundTrip);
        JsonObject reread = GameFiles.ImportImage(result.Bytes!, GameProfile.WorldMap.Profile, kind: "save").Document;
        Assert.Equal(edited, GameFiles.Write(reread));
        Assert.Equal(day + 1, ((JsonInteger)Root(reread)["Day"]!).Value);
    }

    // own-formats.md 4.1: the CRC forms of in-scope files cover the engine image, so a user copy
    // in the own format gives the CRC of its original.
    private static JsonArray Groups(JsonObject document) => (JsonArray)((JsonObject)Root(document)["AIGroupManager"]!)["Groups"]!;

    private static GameFileResult Prepare(JsonObject document)
        => GameBoundary.PrepareLoad(GameFiles.Write(document), fileName: "edited.asg", use: GameProfile.WorldMap, FormatMapping.Validators);

    [PlayedSaveTheory]
    [InlineData("container-width-zero", "root.Map.Width")]
    [InlineData("container-width-mismatch", "root.Map.Levels.Surface.Ground.Rows[0]")]
    [InlineData("stated-level-count", "root.Map.LevelCount")]
    [InlineData("stated-level-index", "root.Map.Levels.Surface.HexLevel")]
    [InlineData("stated-player-index", "root.Players[2].PlayerIndex")]
    [InlineData("stated-hero-copy", "root.HeroControlCopy")]
    public void ARefusalOfAMapNamesTheMember(string edit, string path)
    {
        JsonObject document = ShippedSave();
        Edit(document, edit);
        GameFileResult result = Prepare(document);
        Assert.False(result.Succeeded);
        Assert.Equal(path, result.Report.Error!.Path);
    }

    // A map has one to three levels. The reader refuses a fourth name before the rule sees it.
    [Theory]
    [InlineData(0, "A map has at least one level.")]
    [InlineData(1, null)]
    [InlineData(3, null)]
    [InlineData(4, "A map has at most three levels.")]
    public void AMapHasOneToThreeLevels(int count, string? message)
    {
        JsonObject levels = new();
        for (int i = 0; i < count; i++)
        {
            _ = levels.Add($"Level{i}", new JsonObject());
        }

        JsonObject map = new JsonObject().Add("Width", new JsonInteger(1)).Add("Height", new JsonInteger(1)).Add("Levels", levels);
        ValidationContext context = new(document: new JsonObject().Add("root", map), GameProfile.WorldMap.Profile, kind: "save", file: null);
        FormatDiagnostic? finding = new MapDimensionsRule().Check(scope: new ContentScope(context, root: map, rootPath: DocumentNodePath.Root), value: map, path: DocumentNodePath.Root).SingleOrDefault();
        Assert.Equal((message, message is null ? null : "1 to 3"), (finding?.Message, finding?.Constraint));
    }

    // own-formats.md 2.7, allowed class change: the new class's inherited and own fields are
    // validated, and an old field the new class lacks is refused by name, never read again
    // under its numeric id.
    [PlayedSaveFact]
    public void AllowedClassChangeValidatesTheNewClassFields()
    {
        JsonObject document = ShippedSave();
        JsonArray groups = Groups(document);
        int passive = groups.Items.FindIndex(g => ((JsonObject)g)["$class"] is JsonString { Value: "PassiveAIGroup" });
        string before = Encoding.UTF8.GetString(JsonWriter.ToUtf8(groups.Items[passive]));
        Replace((JsonObject)groups.Items[passive], member: "$class", replacement: new JsonString("FortifyAIGroup"));
        GameFileResult result = Prepare(document);
        Assert.True(result.Succeeded, userMessage: result.Report.Error?.ToString());
        JsonArray reread = Groups(GameFiles.ImportImage(result.Bytes!, GameProfile.WorldMap.Profile, kind: "save").Document);
        Assert.Equal(before.Replace("\"PassiveAIGroup\"", "\"FortifyAIGroup\""), Encoding.UTF8.GetString(JsonWriter.ToUtf8(reread.Items[passive])));

        document = ShippedSave();
        JsonObject area = Groups(document).Items.Cast<JsonObject>().First(g => g["$class"] is JsonString { Value: "GuardAreaAIGroup" });
        _ = area.Remove("GuardLocation");
        _ = area.Add("GuardLocation", new JsonArray().Add(new JsonInteger(3)).Add(new JsonInteger(4)));
        Replace(area, member: "$class", replacement: new JsonString("PassiveAIGroup"));
        GameFileResult refused = Prepare(document);
        Assert.Equal(Codes.UnknownMember, refused.Report.Error!.Code);
        Assert.EndsWith(".GuardLocation", refused.Report.Error.Path);
    }

    // own-formats.md 2.4: a removed member takes its default. A member that $absent names is absent
    // from the engine image, and the engine's read of an absent rwData id leaves the
    // constructor's value, not 0.
    [PlayedSaveFact]
    public void AnAbsentReadWriteDataPropertyKeepsTheConstructorDefault()
    {
        JsonObject document = ShippedSave();
        JsonArray groups = Groups(document);
        int index = groups.Items.FindIndex(g => ((JsonObject)g)["IndependentRelation"] is not null);
        Assert.True(index >= 0, userMessage: "a stored AI group relation");
        JsonObject edited = (JsonObject)groups.Items[index];
        _ = edited.Remove("IndependentRelation");
        _ = edited.Remove("$original");
        _ = edited.Add("$original", new JsonObject().Add("$absent", new JsonArray().Add(new JsonString("IndependentRelation"))));
        GameFileResult result = Prepare(document);
        Assert.True(result.Succeeded, userMessage: result.Report.Error?.ToString());
        JsonArray reread = Groups(GameFiles.ImportImage(result.Bytes!, GameProfile.WorldMap.Profile, kind: "save").Document);
        JsonObject kept = (JsonObject)reread.Items[index];
        Assert.Null(kept["IndependentRelation"]);
        Assert.Contains(((JsonArray)((JsonObject)kept["$original"]!)["$absent"]!).Items, static name => name is JsonString { Value: "IndependentRelation" });

        // The id table is weak since C12, so the unlinked group needs no teardown.
        PassiveAIGroup group = new(null!) { Holder = EngineFixture.Engine };
        Assert.Equal(-1, group.IndependentRelation);
    }

    [PlayedSaveFact("Release/Release.hss")]
    public void OriginalAndItsOwnDocumentGiveOneCrc()
    {
        string directory = Path.Combine(EngineFixture.Root, "Crc");
        _ = Directory.CreateDirectory(directory);
        try
        {
            foreach ((string? source, GameProfile? profile) in new[] { (InstalledSave.Save, GameProfile.WorldMap), (Path.Combine(InstalledSave.Root, "Release", "Release.hss"), GameProfile.ScenarioSet) })
            {
                byte[] original = File.ReadAllBytes(source);
                string originalPath = Path.Combine(directory, $"original{Path.GetExtension(source)}");
                string ownPath = Path.Combine(directory, $"own{Path.GetExtension(source)}");
                File.WriteAllBytes(originalPath, bytes: original);
                ImportResult imported = GameFiles.Import(original, profile.Profile, kind: profile.Kinds.First(k => GameFiles.KindForExtension(Path.GetExtension(source)) == k), fileName: source);
                File.WriteAllBytes(ownPath, bytes: GameFiles.Write(imported.Document));
                Assert.NotEqual(0, FileBoundary.ImageCrc32(originalPath, profile));
                Assert.Equal(FileBoundary.ImageCrc32(originalPath, profile), FileBoundary.ImageCrc32(ownPath, profile));
                if (profile == GameProfile.ScenarioSet)
                {
                    int originalTail = FileBoundary.ImageTailInt32(originalPath, profile);
                    int ownTail = FileBoundary.ImageTailInt32(ownPath, profile);
                    Assert.NotEqual(0, ownTail);
                    Assert.Equal(originalTail, ownTail);
                    // The canonical export zeroes the uninitialized HSS header tail and ILB padding
                    // bytes of the shipped Release.hss, so its file CRC differs from the shipped file.
                    Assert.NotEqual(BitConverter.ToInt32(original, startIndex: original.Length - 4), ownTail);
                }
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [PlayedSaveFact]
    public void OriginalLoadPassesUnmaskedG1()
    {
        byte[] file = File.ReadAllBytes(InstalledSave.Save);
        GameFileResult result = GameBoundary.PrepareLoad(file, fileName: InstalledSave.Save, use: GameProfile.WorldMap, FormatMapping.Validators);
        Assert.True(result.Succeeded, userMessage: result.Report.Error?.ToString());
        Assert.Equal("equal", result.Report.OriginalRoundTrip);
        Assert.Equal("passed", result.Report.Validation);
        Assert.Equal(GameProfile.WorldMap.Profile.Comparable(file, limits: FormatLimits.Default)[5..], result.Bytes);
    }

    [PlayedSaveFact]
    public void ReconstructedOriginalMismatchNamesTheFirstDifferingOffset()
    {
        byte[] file = File.ReadAllBytes(InstalledSave.Save);
        JsonObject document = GameFiles.Import(file, GameProfile.WorldMap.Profile, kind: "save").Document;
        byte[] image = GameFiles.ExportImage(document);
        JsonObject container = (JsonObject)document["$container"]!;
        Assert.Null(GameFiles.FirstG1Difference(file, GameProfile.WorldMap.Profile, container, image));
        image[1000] ^= 0xFF;
        // B of a CFS file is the five-byte prefix and the inflated payload.
        Assert.Equal(5 + 1000, GameFiles.FirstG1Difference(file, GameProfile.WorldMap.Profile, container, image));
        image[1000] ^= 0xFF;
        Assert.Equal(5 + image.Length - 1, GameFiles.FirstG1Difference(file, GameProfile.WorldMap.Profile, container, image: image[..^1]));
    }

    [PlayedSaveFact]
    public void OwnDocumentOfAnotherProfileIsRefused()
    {
        GameFileResult result = GameBoundary.PrepareLoad(GameFiles.Write(ShippedSave()), fileName: "map.hsm", use: GameProfile.TacticalMap, validators: FormatMapping.Validators);
        Assert.Equal(Codes.Profile, result.Report.Error!.Code);
    }

    // One file per caller profile. The save is a played save from testdata. The others are
    // shipped files. `aowconv check` runs the unit validators over the whole corpus and reports
    // its Validation line.
    public static TheoryData<string, string, string> InstalledFiles => new()
    {
        { "Scenario/Campaign/Valley01.CSM", "world-map", "equal as document" },
        { "saves/After the Fall.asg", "world-map", "equal" },
        { "TCMaps/0126c000.HSM", "tactical-map", "equal outside marks" },
        { "Scenario/Campaign/Keepers.CAM", "campaign", "equal" },
        { "Release/Release.hss", "scenario-set", "equal outside marks" },
        { "Release/High Level.ahl", "hero-list", "equal" },
    };

    // A shipped file of each profile passes the whole game preflight, the unit validators
    // included: no validator refuses a file the original game loads.
    [SkippableTheory]
    [MemberData(nameof(InstalledFiles))]
    public void ShippedFilePassesThePreflight(string relative, string use, string expectedRoundTrip)
    {
        const string playedPrefix = "saves/";
        if (relative.StartsWith(playedPrefix, comparisonType: StringComparison.Ordinal))
        {
            string? missingSave = TestData.MissingSaveMessage(relative[playedPrefix.Length..]);
            Skip.If(missingSave is not null, reason: missingSave ?? "");
        }
        else
        {
            string? missingShipped = InstalledContent.Missing(
                InstalledSave.ConfiguredRoot,
                shipped: [relative],
                savesDirectory: null,
                playedSaveName: null,
                requireGameRoot: true);
            Skip.If(missingShipped is not null, reason: missingShipped ?? "");
        }

        GameProfile profile = new[] { GameProfile.WorldMap, GameProfile.TacticalMap, GameProfile.Campaign, GameProfile.ScenarioSet, GameProfile.HeroList, GameProfile.ItemList }.Single(p => p.Name == use);
        string file = CorpusPath(relative);
        GameFileResult result = GameBoundary.PrepareLoad(File.ReadAllBytes(file), fileName: file, use: profile, FormatMapping.Validators);
        Assert.True(result.Succeeded, userMessage: result.Report.Error?.ToString());
        Assert.Equal(expectedRoundTrip, result.Report.OriginalRoundTrip);
    }

    private static string CorpusPath(string relative)
    {
        const string playedPrefix = "saves/";
        return relative.StartsWith(playedPrefix, comparisonType: StringComparison.Ordinal)
            ? TestData.RequireSave(relative[playedPrefix.Length..])
            : Path.Combine(InstalledSave.Root, relative.Replace('/', Path.DirectorySeparatorChar));
    }

    [Fact]
    public void MalformedOwnInputNeverFallsBackToBinary()
    {
        GameFileResult result = GameBoundary.PrepareLoad("{\"$format\": \"OpenAoW\", "u8.ToArray(), fileName: "broken.asg", use: GameProfile.WorldMap, FormatMapping.Validators);
        Assert.False(result.Succeeded);
        Assert.Equal(DetectedFormat.OwnJson.ToString(), result.Report.Format);
        Assert.Equal(Codes.Syntax, result.Report.Error!.Code);
    }

    [Fact]
    public void FileLogRecordNamesEveryField() => Assert.Equal(actual: new FileLogRecord(report: new GameFileReport { Operation = "open", Profile = GameProfile.WorldMap, Kind = "save", Format = "OwnJson", Version = 1, OriginalRoundTrip = "not applicable: own document", Validation = "refused", Error = new FormatDiagnostic(Codes.Reference, Message: "x") { File = "a.asg" } }, path: @"C:\Save\a.asg", layer: "user").ToJson(), expected: "{\"operation\":\"open\",\"path\":\"C:\\\\Save\\\\a.asg\",\"layer\":\"user\",\"profile\":\"world-hsm\",\"use\":\"world-map\",\"kind\":\"save\",\"format\":\"OwnJson\",\"version\":1,\"g1\":\"not applicable: own document\",\"validation\":\"refused\",\"error\":\"E_REFERENCE\",\"diagnostic\":\"a.asg E_REFERENCE\\nx\",\"cached\":false}");
}
