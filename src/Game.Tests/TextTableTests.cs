using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Reflection;
using System.Runtime.CompilerServices;
using Aow.Engine;
using Aow.Game.Combat;
using Aow.Game.Draw.Images;
using Aow.Game.Layout;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.UI.Dialogs;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 530. The original fills its enum text tables from resource strings in the package
/// initialization (AoWEPACK.dpl InitResStrings table). An older recovery declared several of them
/// without values, so the port held empty strings and the screens showed blank items. Every
/// expected text here is the string the recovery's current main gives that table slot.
/// Issue 553 classifies the type of every static member, nested types included, as no text, text or
/// unknown. A proven leaf holds no text: a primitive, an enum, a pointer, a delegate or runtime
/// metadata. A string inside a table is text. Every other type is a holder, and the walk classifies
/// a holder from its type. An audited storage is read entry by entry: an array, an exact framework
/// sequence, set, map or tuple, Lazy, Memory over an array or a string, StringCollection,
/// StringDictionary, NameValueCollection, a frozen collection, a framework view over its one store,
/// or a compiler collection wrapper. A framework interface or abstract container is a slot whose
/// value needs a storage of its own type. An inline array, AsyncLocal and ReadOnlySpan hold no text
/// only for a closed element with no text, and nothing reads them. The fields define the data of a
/// type of the product or test assemblies whose framework bases declare no instance field, and of
/// Guid, TimeSpan and KeyValuePair. An interface, an abstract type or an unsealed class of the
/// product is text only when the product assemblies hold types that implement or derive from it
/// and every one is proven no text or read. An unrecognized holder has no reader and answers
/// unknown: a handle, a weak reference, a context key, an unaudited container, a framework type that
/// keeps state in its own way, and a non-record class with a text field. A table with a text verdict
/// uses its audited reader. Map ordering and slot formatting can call key code before the key is
/// visited. A read that throws fails the run. A member of a generic definition whose type mentions
/// a type parameter is unknown. The census skips values on generic definitions and
/// compiler-generated types and reports unread text as unknown in the guard. Unknown fails the walk
/// until a pin or an exemption names the member. The one exception to the rule is a single string
/// as the whole member, which is not a table and answers no text. A null,
/// default, empty or whitespace entry fails, and each filled table is pinned to the original text
/// and order.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed partial class TextTableTests
{
    // No table in Aow.Game has an entry that is empty by design. An exemption names the entry
    // as Type.Member[index], states why, and cites the original line.
    private static readonly FrozenDictionary<string, string> s_emptyByDesign = [];

    // These members hold names read from disk or built while the game runs. They are not fixed text.
    private static readonly FrozenDictionary<string, string> s_workingStorage = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Aow.Game.Saves.FormatMapping.s_mappings"] = "Register adds persisted class names while the game starts. The dictionary is working storage.",
        ["Aow.Game.Saves.FormatMapping.All"] = "This property returns s_mappings. The names are the classes registered at startup.",
        ["Aow.Game.Saves.FormatMapping.Validators"] = "This property returns the validators registered at startup. Their names identify rules, not game text.",
        ["Aow.Game.Invariants.InvariantChecks.s_reported"] = "The checker adds a violation key when a rule reports it. The list holds run time keys, not fixed text.",
        ["Aow.Game.Draw.Images.ImageDraw.s_seen"] = "ImageDraw adds a file name and an index when a draw asks for an image that is not there.",
        ["Aow.Game.Audio.AudioPlayback.s_unreadableSamples"] = "AudioPlayback adds a file name when a sample does not play. The set holds run time names, not fixed text.",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    // Members of an unknown shape whose value is not a text table. Each entry names one member.
    private static readonly FrozenDictionary<string, string> s_unknownShapes = UnknownShapes();

    private const string ViewPrefix = "A view over ";

    // The reason of a getter the census does not run, which returns a field the census covers or
    // a view over it.
    private static string ViewOver(string field, string returned) => ViewPrefix + field + ". The getter returns " + returned + ", and the census does not run getters.";

    private static FrozenDictionary<string, string> UnknownShapes()
    {
        const string viewKey = "A view key. Its name is the handler identifier the logs show, not game text.";
        const string notice = "An engine notice. Its name identifies the notice in the dispatch, not game text.";
        const string catalog = "A catalog of classes or kinds registered at startup. Its name labels a failed lookup, not game text.";
        const string descriptor = "A class descriptor. Its name is the registered class name, not game text.";
        const string live = "A slot for a live object or working list of the running game, not a table.";
        const string generic = "An empty or marker value of a generic definition. It holds no entries.";
        Dictionary<string, string> shapes = [with(StringComparer.Ordinal)];
        Add(shapes, reason: generic, type: "Aow.Engine.Collections.ImmutableOrderedSet`2", "Empty");
        Add(shapes, reason: ViewOver("Aow.Engine.EngineClass.s_catalog", returned: "s_catalog.All"), type: "Aow.Engine.EngineClass", "All");
        Add(shapes, reason: ViewOver("Aow.Engine.EngineClass.s_aliases", returned: "that field"), type: "Aow.Engine.EngineClass", "Aliases");
        Add(shapes, reason: ViewOver("Aow.Engine.Nodes.EditorClass.s_catalog", returned: "s_catalog.All"), type: "Aow.Engine.Nodes.EditorClass", "All");
        Add(shapes, reason: ViewOver("Aow.Game.AI.AIPlayerActionClass.s_catalog", returned: "s_catalog.All"), type: "Aow.Game.AI.AIPlayerActionClass", "All");
        Add(shapes, reason: ViewOver("Aow.Game.AI.Groups.AIGroupClass.s_catalog", returned: "s_catalog.All"), type: "Aow.Game.AI.Groups.AIGroupClass", "All");
        Add(shapes, reason: ViewOver("Aow.Game.Draw.ImageFileClass.s_catalog", returned: "s_catalog.All"), type: "Aow.Game.Draw.ImageFileClass", "All");
        Add(shapes, reason: catalog, type: "Aow.Engine.EngineClass", "s_catalog");
        Add(shapes, reason: catalog, type: "Aow.Engine.Nodes.EditorClass", "s_catalog");
        Add(shapes, reason: notice, type: "Aow.Engine.Nodes.IEditorPlacement", "PlaceOptionsNotice");
        Add(shapes, reason: notice, type: "Aow.Engine.Nodes.IEngineAttachment", "AttachToEngineNotice", "RegisterWithControlsNotice");
        Add(shapes, reason: catalog, type: "Aow.Game.AI.AIPlayerActionClass", "s_catalog");
        Add(shapes, reason: live, type: "Aow.Game.AI.AIPlayerControl", "s_reportedThrows");
        Add(shapes, reason: catalog, type: "Aow.Game.AI.Groups.AIGroupClass", "s_catalog");
        Add(shapes, reason: live, type: "Aow.Game.AI.Groups.GroupDefenseSelector", "s_defenseSortUnits");
        Add(shapes, reason: live, type: "Aow.Game.Audio.AudioHost", "SoundSystem");
        Add(shapes, reason: live, type: "Aow.Game.Audio.AudioHost", "<SongPlayer>k__BackingField", "<SoundSystems>k__BackingField", "<SampleDataList>k__BackingField", "<SampleList>k__BackingField");
        Add(shapes, reason: ViewOver("Aow.Game.Audio.AudioHost.<SongPlayer>k__BackingField", returned: "that field"), type: "Aow.Game.Audio.AudioHost", "SongPlayer", "SongPlayerOrNull");
        Add(shapes, reason: ViewOver("Aow.Game.Audio.AudioHost.<SoundSystems>k__BackingField", returned: "that field"), type: "Aow.Game.Audio.AudioHost", "SoundSystems", "SoundSystemsOrNull");
        Add(shapes, reason: ViewOver("Aow.Game.Audio.AudioHost.<SampleDataList>k__BackingField", returned: "that field"), type: "Aow.Game.Audio.AudioHost", "SampleDataList", "SampleDataListOrNull");
        Add(shapes, reason: ViewOver("Aow.Game.Audio.AudioHost.<SampleList>k__BackingField", returned: "that field"), type: "Aow.Game.Audio.AudioHost", "SampleList", "SampleListOrNull");
        Add(shapes, reason: descriptor, type: "Aow.Game.Audio.NullSoundSystem", "Descriptor", "Samples");
        Add(shapes, reason: descriptor, type: "Aow.Game.Audio.Sample", "Descriptor");
        Add(shapes, reason: descriptor, type: "Aow.Game.Audio.SampleData", "Descriptor");
        Add(shapes, reason: live, type: "Aow.Game.Combat.CombatMap", "Current");
        Add(shapes, reason: "The image file classes GFXE registers at startup. Each entry is a class descriptor, not game text.", type: "Aow.Game.Draw.GraphicsState", "ImageFileClassList");
        Add(shapes, reason: catalog, type: "Aow.Game.Draw.ImageFileClass", "s_catalog");
        Add(shapes, reason: descriptor, type: "Aow.Game.Draw.Images.BitMask+GrabInfo", "Descriptor");
        Add(shapes, reason: descriptor, type: "Aow.Game.Draw.Images.GrabInfo", "Descriptor");
        Add(shapes, reason: live, type: "Aow.Game.Draw.Images.ImageDraw", "s_gate");
        Add(shapes, reason: catalog, type: "Aow.Game.Draw.Images.ImageLibraries", "LibraryImageClasses");
        Add(shapes, reason: catalog, type: "Aow.Game.Draw.Images.LibraryImageClass", "s_catalog", "All");
        Add(shapes, reason: viewKey, type: "Aow.Game.Events.EventView", "None", "Acknowledge", "Combat", "ArmyEvent", "CityRebellion", "DiplomaticAction", "CityNegotiation", "PartyJoin", "HeroNegotiation", "GameOver", "ReceivedMessage", "NewTurn", "CombatType", "InformationBook", "SpellResearched", "OutOfMana", "StartResearch", "HeroUpgrade", "HeroJoin", "ArmyInfo", "HeroInfo", "PrisonerHero", "PrisonersJoin", "WizardsTower", "Arena", "Message", "Tutorial", "FlagMessage", "Help", "SaveGame", "SendEmailGame", "Smtp", "Password", "ItemsFound", "CityProduction", "ProductionPlace");
        Add(shapes, reason: live, type: "Aow.Game.Host.GameHost", "<MainForm>k__BackingField");
        Add(shapes, reason: ViewOver("Aow.Game.Host.GameHost.<MainForm>k__BackingField", returned: "that field"), type: "Aow.Game.Host.GameHost", "MainForm", "MainFormOrNull");
        Add(shapes, reason: live, type: "Aow.Game.Layout.LayoutSession", "Default");
        Add(shapes, reason: live, type: "Aow.Game.Magic.Abilities.Item", "s_disposingItem");
        Add(shapes, reason: live, type: "Aow.Game.Magic.Abilities.Troop", "s_disposingTroop");
        Add(shapes, reason: notice, type: "Aow.Game.Magic.IMasteryWatcher", "ValidateLifeMasteryNotice", "ValidateDeathMasteryNotice", "NotifyMasterySpellCastNotice");
        Add(shapes, reason: viewKey, type: "Aow.Game.Magic.Spells.SpellCasterView", "None", "UnitTargets", "Disjunction", "CosmagicSurgery");
        Add(shapes, reason: live, type: "Aow.Game.Saves.FileBoundary", "LastFailure", "Previews");
        Add(shapes, reason: catalog, type: "Aow.Game.Session.DiplomaticProposal", "s_kinds");
        Add(shapes, reason: notice, type: "Aow.Game.Session.IPlayerListObserver", "PlayersChangedNotice");
        Add(shapes, reason: notice, type: "Aow.Game.Session.ISeatedPlayerView", "ForgetRememberedUnfogNotice", "UpdateForSeatedPlayerNotice", "UpdateVisibilityNotice", "UpdateVisibleForSeatedPlayerNotice");
        Add(shapes, reason: notice, type: "Aow.Game.Session.ITurnCycle", "StartDayNotice", "StartTurnNotice", "CompleteTurnStartNotice", "EndTurnNotice", "StartCombatTurnNotice");
        Add(shapes, reason: viewKey, type: "Aow.Game.Session.ProposalView", "None", "Notice", "Threat", "Offer", "Message");
        Add(shapes, reason: live, type: "Aow.Game.UI.Controls.UIComponent", "s_wheelLinks");
        Add(shapes, reason: catalog, type: "Aow.Game.UI.Dialogs.InfoWindow", "StructurePanels", "StructureButtons");
        Add(shapes, reason: catalog, type: "Aow.Game.UI.Dialogs.MapEvents", "StructureScreens", "SpellCasterScreens", "EventRenderers");
        Add(shapes, reason: generic, type: "Aow.Game.World.Map.FootprintCell`1", "Outside", "Keep");
        Add(shapes, reason: live, type: "Aow.Game.World.Map.GamePack", "Current");
        Add(shapes, reason: notice, type: "Aow.Game.World.Map.IEditorDropTarget", "EditDropNotice");
        Add(shapes, reason: notice, type: "Aow.Game.World.Map.IMapRelease", "ReleaseMapNotice");
        Add(shapes, reason: notice, type: "Aow.Game.World.Map.IMapValidation", "ValidateMapNotice");
        Add(shapes, reason: live, type: "Aow.Game.World.Map.MapField", "s_loadedList");
        Add(shapes, reason: live, type: "Aow.Game.World.Map.StrategicMap", "Current");
        Add(shapes, reason: live, type: "Aow.Game.World.Structures.City", "s_sortingCity");
        Add(shapes, reason: catalog, type: "Aow.Game.World.Structures.ProductionOrder", "s_kinds");
        Add(shapes, reason: viewKey, type: "Aow.Game.World.Structures.StructureView", "None", "CityScreen", "ProductionScreen", "Generic", "Building", "Razed", "OtherPlayer", "City", "WarCity", "Production", "ProductionIncome", "Mine", "PowerNode", "Farm", "WatchTower", "Altar", "Sign", "Cave", "Teleport", "ExplorationSite", "WizardsTower", "Arena");
        return shapes.ToFrozenDictionary(StringComparer.Ordinal);

        static void Add(Dictionary<string, string> shapes, string reason, string type, params string[] members)
        {
            foreach (string member in members)
            {
                shapes.Add(type + "." + member, value: reason);
            }
        }
    }

    // A view exemption cannot outlive its field: each field a view names is a pin, an
    // exemption that is not a view, or a member the walk reads.
    [Fact]
    public void EachViewNamesACoveredField()
    {
        HashSet<string> read = [.. Collect(GameRoots(), readValues: true).Where(member => member.ValueRead).Select(member => member.Name)];
        List<string> failures = [];
        int views = 0;
        foreach ((string member, string reason) in s_unknownShapes)
        {
            if (!reason.StartsWith(ViewPrefix, comparisonType: StringComparison.Ordinal))
            {
                continue;
            }

            views++;
            string field = reason[ViewPrefix.Length..reason.IndexOf(". ", startIndex: ViewPrefix.Length, comparisonType: StringComparison.Ordinal)];
            bool exempt = s_unknownShapes.TryGetValue(field, out string? fieldReason) && !fieldReason.StartsWith(ViewPrefix, comparisonType: StringComparison.Ordinal);
            if (!s_originalTexts.ContainsKey(field) && !s_workingStorage.ContainsKey(field) && !exempt && !read.Contains(field))
            {
                failures.Add($"{member} is a view over {field}, which no pin, exemption or read covers.");
            }
        }

        Assert.True(views > 0, userMessage: "No view exemption.");
        Assert.True(failures.Count == 0, userMessage: string.Join(separator: "\n", values: failures));
    }

    [Fact]
    public void NoStringTableHoldsAnEmptyEntry()
    {
        List<string> failures = Failures(GameRoots(), exemptions: s_emptyByDesign);
        Assert.True(failures.Count == 0, userMessage: string.Join(separator: "\n", values: failures));
    }

    [Fact]
    public void GuardRejectsEachBadShape()
    {
        List<string> failures = Failures([typeof(MissedShapes), typeof(EmptyStringShapes), typeof(EveryShape)], exemptions: s_emptyByDesign);
        string[] required =
        [
            "MissedShapes.NullTexts is null",
            "MissedShapes.DefaultTexts is default",
            "MissedShapes.EmptyTexts is empty",
            "MissedShapes.EmptyImmutableTexts is empty",
            "MissedShapes.WhitespaceTexts[0] is whitespace",
            "MissedShapes.BlankImmutableTexts[0] is whitespace",
            "MissedShapes.ReadOnlyTexts[0] is empty",
            "MissedShapes.CollectionExpressionTexts[0] is empty",
            "MissedShapes.SpacedTexts[0] is whitespace",
            "MissedShapes+Nested.WhitespaceTexts[0] is whitespace",
            "MissedShapes+Nested.EmptyTexts is empty",
            "MissedShapes+Nested.FrozenTexts[1] is empty",
            "MissedShapes+Nested.EmptyFrozen is empty",
            "EmptyStringShapes.Texts[0] is empty",
            "EmptyStringShapes.ImmutableTexts[0] is empty",
            "EmptyStringShapes+Nested.Texts[0] is empty",
            "EveryShape.NullImmutableList is null",
            "EveryShape.EmptyFrozenSet is empty",
            "EveryShape.BlankReadOnly[0] is empty",
            "EveryShape.WhitespaceCollection[0] is whitespace",
            "EveryShape.NullSet is null",
            "EveryShape.EmptyImmutableMap is empty",
            "EveryShape.NullList is null",
            "EveryShape.EmptyDictionary is empty",
            "EveryShape.BlankGrid[0] is empty",
            "EveryShape.WhitespaceDelphi is an unknown shape",
            "EveryShape.NullReadOnlyMap is null",
            "EveryShape.EmptyHash is empty",
            "EveryShape.BlankSorted[0] is whitespace",
            "EveryShape.EmptyEntrySortedMap[2] is empty",
            "EveryShape.EmptySequence is empty",
            "EveryShape.WhitespaceList[0] is whitespace",
            "EveryShape.BadJagged[0][0] is empty",
            "EveryShape.BadTuple[0] is empty",
            "EveryShape.BadNestedTuple[1][0] is empty",
            "EveryShape.BadSystemTuple[0] is empty",
            "EveryShape.BadLazy[0] is empty",
            "EveryShape.BadKeyDict[\"\"].Key is empty",
            "EveryShape.BadFrozenKey[\"\"].Key is empty",
            "EveryShape.BadNestedImmutable[0][0] is empty",
            "EveryShape.BadStringCollection[0] is empty",
            "EveryShape.BadTupleArray[0][0] is empty",
            "EveryShape.BadListOfLists[0][0] is empty",
            "EveryShape.BadPrivate[0]._t is empty",
            "EveryShape.BadMemory[0] is empty",
            "EveryShape.BadReadOnlyMemory[0] is empty",
            "EveryShape.BadPair.Key is empty",
            "EveryShape.BadPairs[0].Key is empty",
            "EveryShape.BadStringDictionary[\"\"].Key is empty",
            "EveryShape.BadNameValues[\"\"].Key is empty",
            "EveryShape.BadRecordInterface[0].Text is empty",
            "EveryShape.BadAbstractRecord[0].Text is empty",
        ];
        Assert.True(failures.Count == required.Length, userMessage: string.Join(separator: "\n", values: failures));
        foreach (string ending in required)
        {
            bool matched = false;
            foreach (string failure in failures)
            {
                if (failure.EndsWith(ending, comparisonType: StringComparison.Ordinal))
                {
                    matched = true;
                    break;
                }
            }

            Assert.True(matched, userMessage: ending + "\n" + string.Join(separator: "\n", values: failures));
        }
    }

    [Fact]
    public void ANamedExemptionAllowsOnlyThatEmptyEntry()
    {
        string tableName = typeof(ExemptShapes).FullName + ".Texts";
        List<string> failuresWithoutExemption = Failures([typeof(ExemptShapes)], exemptions: s_emptyByDesign);
        string failure = Assert.Single(failuresWithoutExemption);
        Assert.EndsWith("Texts[0] is empty", failure, comparisonType: StringComparison.Ordinal);

        FrozenDictionary<string, string> exemptions = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [$"{tableName}[0]"] = "Test-only exemption. No product entry is empty by design, so this one cites no original line.",
        }.ToFrozenDictionary(StringComparer.Ordinal);
        Assert.Empty(Failures([typeof(ExemptShapes)], exemptions: exemptions));

        FrozenDictionary<string, string> filledExemption = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [$"{tableName}[0]"] = "The empty entry stays exempt.",
            [$"{typeof(ExemptShapes).FullName}.Filled[0]"] = "A non-empty exemption fails.",
        }.ToFrozenDictionary(StringComparer.Ordinal);
        string filledFailure = Assert.Single(Failures([typeof(ExemptShapes)], exemptions: filledExemption));
        Assert.EndsWith("Filled[0] exemption entry is not empty", filledFailure, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void ReflectionWalkMatchesThePinnedTables()
    {
        string[] found = [.. Declared(GameRoots()).Select(member => member.Name).Order(StringComparer.Ordinal)];
        string[] classified =
        [
            .. s_originalTexts.Keys.Concat(s_workingStorage.Keys).Concat(s_unknownShapes.Keys).Order(StringComparer.Ordinal),
        ];
        Assert.Equal(classified, found);
    }

    [Fact]
    public void UnlistedShapesFailTheWalkUntilPinnedOrExempt()
    {
        string shape = typeof(UnlistedShapes).FullName ?? "";
        string[] expected =
        [
            .. new[]
            {
                typeof(UnlistedShapes.Generated).FullName + ".Texts",
                typeof(UnlistedShapes.Open<>).FullName + ".Texts",
                shape + ".DelphiTexts",
                shape + ".Grid",
                shape + ".HashTexts",
                shape + ".Indexed",
                shape + ".Listed",
                shape + ".Mapped",
                shape + ".DeferredTexts",
                shape + ".JaggedTexts",
                shape + ".KeyedTexts",
                shape + ".NestedImmutableTexts",
                shape + ".ReadOnlyMap",
                shape + ".RowTexts",
                shape + ".Sequence",
                shape + ".SortedMap",
                shape + ".SortedTexts",
                shape + ".StringCollectionTexts",
                shape + ".TupleTexts",
                shape + ".ReadOnlyMemoryTexts",
                shape + ".MemoryTexts",
                shape + ".SystemTupleTexts",
                shape + ".PairTexts",
                shape + ".PairValue",
                shape + ".StringDictionaryTexts",
                shape + ".NameValueTexts",
                shape + ".InterfaceTexts",
                shape + ".AbstractTexts",
                shape + ".NestedTupleTexts",
                shape + ".StringKeyTexts",
                shape + ".TupleArrayTexts",
                shape + ".ListOfLists",
                shape + ".PrivateTexts",
                typeof(UnlistedShapes.Open<>).FullName + ".GenericTexts",
                typeof(UnlistedShapes.Open<>).FullName + ".ArrayTexts",
            }.Order(StringComparer.Ordinal),
        ];
        string[] found = [.. Declared([typeof(UnlistedShapes)]).Select(member => member.Name).Order(StringComparer.Ordinal)];
        string[] unclassified =
        [
            .. found.Where(name => !s_originalTexts.ContainsKey(name) && !s_workingStorage.ContainsKey(name) && !s_unknownShapes.ContainsKey(name)).Order(StringComparer.Ordinal),
        ];
        Assert.Equal(expected, unclassified);
    }

    [Fact]
    public void DictionaryPinSortsByTheKeyValue()
    {
        Dictionary<int, string> table = new() { [10] = "ten", [2] = "two" };
        Assert.Equal(["two", "ten"], TextsOf(table, declared: table.GetType()));
    }

    [Fact]
    public void SetPinChecksTheTextSet()
    {
        // A set pin checks the text set, not an order.
        ImmutableHashSet<string> first = ImmutableHashSet.Create("zeta", "alpha");
        ImmutableHashSet<string> second = ImmutableHashSet.Create("alpha", "zeta");
        Assert.Equal(TextsOf(first, declared: first.GetType()), TextsOf(second, declared: second.GetType()));
        Assert.Equal(["alpha", "zeta"], TextsOf(first, declared: first.GetType()));
    }

    [Fact]
    public void GamePlayDialogListsTheOriginalCombatResolveTextsInEnumOrder()
    {
        RtlHost.Settings = new MemorySettingsStore();
        EngineFixture.Engine.Registry = new GameSettings();
        EngineFixture.Engine.Registry.SetCombatResolveMode(GameSettings.CombatResolveMode.AlwaysTacticalBattle);
        using IDisposable mapScope = EngineFixture.UseMap(StrategicMap.Current);
        EngineFixture.SetMap(MapWithOnePlayer());
        WithModule(ui => new GamePlayDialog(ui), body: dialog =>
        {
            dialog.WindowShow();

            List<string> items = [];
            List<int> modes = [];
            for (int i = 0; i < dialog.CombatResolveModeComboBox.Items.Count; i++)
            {
                items.Add(dialog.CombatResolveModeComboBox.Items[i]);
                modes.Add(IntegerObjects.ObjectToInt(dialog.CombatResolveModeComboBox.Items.Objects[i]));
            }

            Assert.Equal(["Choose", "Always fast combat", "Always tactical combat"], items);
            Assert.Equal(
                [(int)GameSettings.CombatResolveMode.Choose, (int)GameSettings.CombatResolveMode.AlwaysFastBattle, (int)GameSettings.CombatResolveMode.AlwaysTacticalBattle],
                modes);
            Assert.Equal(2, dialog.CombatResolveModeComboBox.Selected);
        });
    }

    // The world map's create handler registers the three campaign classes on the shared engine,
    // and a second registration of a class already there raises. The test records which of the
    // three are present, unregisters that subset so the handler runs as at startup, and in the
    // finally unregisters the three and registers the recorded subset back.
    [Fact]
    public void ScenarioInfoEndsTheObjectiveAndGameTypeLinesWithText()
    {
        (StrategicMapVictoryCondition Condition, PlayerConnectionType Connection, bool IsHotSeat, string ObjectiveLine, string GameTypeLine)[] cases =
        [
            (StrategicMapVictoryCondition.CaptureLocations, PlayerConnectionType.Local, false, "Objective: Conquer locations", "Game type: Single Computer"),
            (StrategicMapVictoryCondition.AccumulateGold, PlayerConnectionType.Local, true, "Objective: Accumulate gold", "Game type: Single Computer/Hot Seat"),
            (StrategicMapVictoryCondition.AccumulateMana, PlayerConnectionType.Network, false, "Objective: Accumulate mana", "Game type: Internet/Lan"),
            (StrategicMapVictoryCondition.None, PlayerConnectionType.Email, false, "Objective: Conquer the map", "Game type: Play by email"),
        ];
        using IDisposable mapScope = EngineFixture.UseMap(StrategicMap.Current);
        GameEngine engine = EngineFixture.Engine;
        EngineClass[] hostClasses =
        [
            EngineClass.Of<CampaignScenarioPage>(),
            EngineClass.Of<WorldMapCampaignScenario>(),
            EngineClass.Of<WorldMapCampaign>(),
        ];
        List<EngineClass> presentClasses = [];
        foreach (EngineClass hostClass in hostClasses)
        {
            if (engine.ClassTable.ContainsKey(hostClass.ClassId))
            {
                presentClasses.Add(hostClass);
            }
        }

        try
        {
            if (presentClasses.Count != 0)
            {
                engine.UnregisterEngineClasses([.. presentClasses]);
            }

            WithModule(ui => new WorldMap(ui), body: dialog =>
            {
                foreach ((StrategicMapVictoryCondition condition, PlayerConnectionType connection, bool isHotSeat, string objectiveLine, string gameTypeLine) in cases)
                {
                    StrategicMap map = MapWithOnePlayer();
                    map.ConnectionType = connection;
                    map.RequestCombatType = isHotSeat;
                    typeof(StrategicMap).GetProperty(nameof(StrategicMap.VictoryCondition))!.SetValue(map, value: condition);
                    EngineFixture.SetMap(map);

                    PopupWindows.ShowInformationBook(dialog, eventValue: null, done: null);

                    List<string> lines = [];
                    for (int i = 0; i < dialog.RightPageMemo.Items.Count; i++)
                    {
                        lines.Add(dialog.RightPageMemo.Items[i]);
                    }

                    Assert.Contains(objectiveLine, collection: lines);
                    Assert.Contains(gameTypeLine, collection: lines);
                }
            });
        }
        finally
        {
            engine.UnregisterEngineClasses(hostClasses);
            if (presentClasses.Count != 0)
            {
                engine.RegisterEngineClasses([.. presentClasses]);
            }
        }
    }

    [Fact]
    public void AbilityInfoShowsTheCombatModeAndDamageTypeTexts()
    {
        Ability strikeAbility = EngineFixture.Engine.GamePack.AbilityControl.GetAbility<StrikeAbility>(AbilityId.Strike);
        DelphiStringList stringList = [];

        strikeAbility.ListInfo(stringList, mode: AbilityInfoModes.Statistics);

        List<string> lines = [];
        for (int i = 0; i < stringList.Count; i++)
        {
            lines.Add(stringList[i]);
        }

        Assert.Contains("Combat mode: Melee", collection: lines);
        Assert.Contains("Damage Types: Physical", collection: lines);
        Assert.Equal(CombatMode.Melee, strikeAbility.GetCombatMode(null));
    }

    // The shapes the guard of issue 530 does not reject. Each one is a static table on a
    // test-only type, nested types included.
    private static class MissedShapes
    {
        internal static string[]? NullTexts = null;

        internal static ImmutableArray<string> DefaultTexts = default;

        internal static string[] EmptyTexts = [];

        internal static ImmutableArray<string> EmptyImmutableTexts = [];

        internal static string[] WhitespaceTexts = [" "];

        internal static ImmutableArray<string> BlankImmutableTexts = ["\t"];

        internal static IReadOnlyList<string> ReadOnlyTexts = new List<string> { "" };

        // A collection expression under an interface type builds a wrapper of the compiler, read
        // as the array it holds.
        internal static IReadOnlyList<string> CollectionExpressionTexts = [""];

        internal static IReadOnlyDictionary<int, string> SpacedTexts { get; } = new Dictionary<int, string> { [0] = " " };

        internal static class Nested
        {
            internal static string[] WhitespaceTexts = [" \t"];

            internal static IReadOnlyList<string> EmptyTexts = [];

            internal static FrozenDictionary<int, string> FrozenTexts { get; } = new Dictionary<int, string> { [1] = "" }.ToFrozenDictionary();

            internal static FrozenDictionary<int, string> EmptyFrozen { get; } = [];
        }
    }

    // An empty string in a string array or an ImmutableArray, including inside a nested type.
    // The previous guard already rejects these.
    private static class EmptyStringShapes
    {
        internal static string[] Texts = [""];

        internal static ImmutableArray<string> ImmutableTexts = [""];

        internal static class Nested
        {
            internal static string[] Texts = [""];
        }
    }

    private static class ExemptShapes
    {
        internal static string[] Texts = ["", "Kept"];

        internal static string[] Filled = ["text"];
    }

    // One bad table for every shape the walk accepts. Null, empty, an empty entry and a
    // whitespace entry are spread across the set. The walk reads the fields by reflection.
#pragma warning disable CS0649
    private static class EveryShape
    {
        internal static ImmutableList<string>? NullImmutableList;

        internal static FrozenSet<string> EmptyFrozenSet = [];

        internal static ReadOnlyCollection<string> BlankReadOnly = new([""]);

        internal static IReadOnlyCollection<string> WhitespaceCollection = new ReadOnlyCollection<string>([" "]);

        internal static IReadOnlySet<string>? NullSet;

        internal static ImmutableDictionary<int, string> EmptyImmutableMap = [];

        internal static List<string>? NullList;

        internal static Dictionary<int, string> EmptyDictionary = [];

        internal static string[,]? BlankGrid = new string[1, 1];

        internal static DelphiStringList WhitespaceDelphi = SpacedDelphiList();

        internal static ReadOnlyDictionary<int, string>? NullReadOnlyMap;

        internal static ImmutableHashSet<string> EmptyHash = [];

        internal static ImmutableSortedSet<string> BlankSorted = [" "];

        internal static ImmutableSortedDictionary<int, string> EmptyEntrySortedMap = new Dictionary<int, string> { [2] = "" }.ToImmutableSortedDictionary();

        internal static IEnumerable<string> EmptySequence = [];

        internal static IList<string> WhitespaceList = ["\t"];

        internal static string[][] BadJagged = [[""]];

        internal static (string Left, string Right) BadTuple = ("", "kept");

        internal static (int Left, (string Text, int Number)) BadNestedTuple = (1, ("", 2));

        internal static Tuple<string, string> BadSystemTuple = Tuple.Create("", "kept");

        internal static Lazy<IReadOnlyList<string>> BadLazy = new(() => new List<string> { "" });

        internal static Dictionary<string, int> BadKeyDict = new() { [""] = 1 };

        internal static FrozenDictionary<string, int> BadFrozenKey = new Dictionary<string, int> { [""] = 1 }.ToFrozenDictionary();

        internal static ImmutableArray<ImmutableArray<string>> BadNestedImmutable = [[""]];

        internal static StringCollection BadStringCollection = [""];

        internal static (string Text, int Number)[] BadTupleArray = [("", 1)];

        internal static List<List<string>> BadListOfLists = [[""]];

        internal static List<UnlistedShapes.HiddenRow> BadPrivate = [new("")];

        internal static Memory<string> BadMemory = new([""]);

        internal static ReadOnlyMemory<string> BadReadOnlyMemory = new([""]);

        internal static KeyValuePair<string, int> BadPair = new("", 1);

        internal static List<KeyValuePair<string, int>> BadPairs = [new("", 1)];

        internal static StringDictionary BadStringDictionary = new() { { "", "kept" } };

        internal static NameValueCollection BadNameValues = new() { { "", "kept" } };

        internal static List<UnlistedShapes.IRowContract> BadRecordInterface = [new UnlistedShapes.RowContract("")];

        internal static List<UnlistedShapes.RowBase> BadAbstractRecord = [new UnlistedShapes.RowDerived("")];

        private static DelphiStringList SpacedDelphiList()
        {
            DelphiStringList list = [];
            _ = list.Add(" ");
            return list;
        }
    }

    // Members of shapes the product walk did not name. The test lists each one, so a new member
    // fails until it is pinned or exempt. The walk reads the fields by reflection.
    private static class UnlistedShapes
    {
        internal static List<string>? Listed;

        internal static Dictionary<int, string>? Mapped;

        internal static string[,]? Grid;

        internal static DelphiStringList? DelphiTexts;

        internal static ReadOnlyDictionary<int, string>? ReadOnlyMap;

        internal static ImmutableHashSet<string>? HashTexts;

        internal static ImmutableSortedSet<string>? SortedTexts;

        internal static ImmutableSortedDictionary<int, string>? SortedMap;

        internal static IEnumerable<string>? Sequence;

        internal static IList<string>? Indexed;

        // Nested and indirect shapes. The walk names each one from the strings it contains.
        internal static string[][]? JaggedTexts;

        internal static ImmutableArray<ImmutableArray<string>> NestedImmutableTexts;

        internal static FrozenDictionary<string, int>? KeyedTexts;

        internal static List<TextRow>? RowTexts;

        internal static Lazy<IReadOnlyList<string>>? DeferredTexts;

        internal static (string Left, string Right) TupleTexts;

        internal static StringCollection? StringCollectionTexts;

        internal static ReadOnlyMemory<string> ReadOnlyMemoryTexts;

        internal static Memory<string> MemoryTexts;

        internal static Tuple<string, string>? SystemTupleTexts;

        internal static List<KeyValuePair<string, int>>? PairTexts;

        internal static KeyValuePair<string, int> PairValue;

        internal static StringDictionary? StringDictionaryTexts;

        internal static NameValueCollection? NameValueTexts;

        internal static List<IRowContract>? InterfaceTexts;

        internal static List<RowBase>? AbstractTexts;

        internal static (string Left, (string Text, int Number)) NestedTupleTexts;

        internal static Dictionary<string, int>? StringKeyTexts;

        internal static (string Text, int Number)[]? TupleArrayTexts;

        internal static List<List<string>>? ListOfLists;

        internal static List<HiddenRow>? PrivateTexts;

        internal readonly record struct TextRow(string Text);

        internal interface IRowContract
        {
            string Text { get; }
        }

        internal sealed record RowContract(string Text) : IRowContract;

        internal abstract record RowBase;

        internal sealed record RowDerived(string Text) : RowBase;

        internal sealed record HiddenRow
        {
            internal HiddenRow(string text) => _t = text;

            private readonly string _t;

            internal int TextLength => _t.Length;
        }

        internal static class Open<T>
        {
            internal static List<string>? Texts;

            internal static List<T>? GenericTexts;

            internal static T[]? ArrayTexts;
        }

        [CompilerGenerated]
        internal static class Generated
        {
            internal static IList<string> Texts => throw new InvalidOperationException("The walk read a compiler-generated value.");
        }
    }

#pragma warning restore CS0649

    private readonly record struct TextMember(string Name, Type Declared, object? Raw, bool ValueRead, TextVerdict Verdict);

    private sealed class KeyOrder : IComparer<object?>
    {
        public static KeyOrder Instance { get; } = new();

        public int Compare(object? left, object? right) => left is null
            ? right is null ? 0 : -1
            : right is null
                ? 1
                : left.GetType() == right.GetType() && left is IComparable comparable
                    ? comparable.CompareTo(right)
                    : string.Compare(left.ToString(), right.ToString(), comparisonType: StringComparison.Ordinal);
    }

    private static Type[] GameRoots()
    {
        List<Type> roots = [];
        foreach (Type type in typeof(GameEngine).Assembly.GetTypes())
        {
            if (type.DeclaringType is null)
            {
                roots.Add(type);
            }
        }

        return [.. roots];
    }

    private static List<TextMember> Declared(IEnumerable<Type> roots) => Collect(roots, readValues: false);

    private static List<TextMember> Collect(IEnumerable<Type> roots, bool readValues)
    {
        List<TextMember> members = [];
        foreach (Type root in roots)
        {
            CollectMembers(root, members: members, readValues: readValues);
        }

        return members;
    }

    private static void CollectMembers(Type type, List<TextMember> members, bool readValues)
    {
        bool skipValue = !readValues || SkipsValue(type);
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        foreach (FieldInfo field in type.GetFields(flags))
        {
            if (field.IsLiteral)
            {
                continue;
            }

            StaticShape shape = ClassifyStatic(type, memberName: field.Name, memberType: field.FieldType);
            if (shape.Verdict == TextVerdict.None && IsClosed(field.FieldType))
            {
                continue;
            }

            // A static auto-property is walked as the property, not as its backing field. Any other
            // storage is walked as its own field.
            if (IsVerifiedBacking(type, field: field))
            {
                continue;
            }

            if (shape.Verdict == TextVerdict.None)
            {
                AddOpenMember(type, shape: shape, declared: field.FieldType, valueField: field, members: members, readValues: readValues);
                continue;
            }

            bool valueRead = !skipValue && shape.Verdict == TextVerdict.Text;
            object? raw = valueRead ? field.GetValue(null) : null;
            members.Add(new TextMember(shape.ReportedName, Declared: field.FieldType, Raw: raw, ValueRead: valueRead, Verdict: UnreadVerdict(type, shape: shape, readValues: readValues)));
        }

        foreach (PropertyInfo property in type.GetProperties(flags))
        {
            if (property.GetMethod is not { IsStatic: true, IsAbstract: false } || property.GetIndexParameters().Length != 0)
            {
                continue;
            }

            StaticShape shape = ClassifyStatic(type, memberName: property.Name, memberType: property.PropertyType);
            if (shape.Verdict == TextVerdict.None)
            {
                if (!IsClosed(property.PropertyType))
                {
                    // An auto-property is read through its backing field. No getter runs, so a
                    // property with any other getter is unknown.
                    AddOpenMember(type, shape: shape, declared: property.PropertyType, valueField: VerifiedBacking(property), members: members, readValues: readValues);
                }

                continue;
            }

            object? raw = null;
            bool valueRead = !skipValue && shape.Verdict == TextVerdict.Text;
            if (valueRead)
            {
                try
                {
                    raw = property.GetValue(null);
                }
                catch (TargetInvocationException exception)
                {
                    throw new InvalidOperationException($"Reading {shape.ReportedName} failed.", innerException: exception);
                }
            }

            members.Add(new TextMember(shape.ReportedName, Declared: property.PropertyType, Raw: raw, ValueRead: valueRead, Verdict: UnreadVerdict(type, shape: shape, readValues: readValues)));
        }

        foreach (Type nested in type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
        {
            CollectMembers(nested, members: members, readValues: readValues);
        }
    }

    // The backing field of a static property whose getter the compiler generated as the load of
    // that field: a generated static field of the same type on the same type, and a generated
    // getter whose whole body is ldsfld of that field and ret.
    private static FieldInfo? VerifiedBacking(PropertyInfo property)
    {
        const byte loadStaticField = 0x7E;
        const byte returnOpcode = 0x2A;
        MethodInfo? getter = property.GetMethod;
        Type? type = property.DeclaringType;
        if (getter is null || type is null || !getter.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
        {
            return null;
        }

        byte[]? body = getter.GetMethodBody()?.GetILAsByteArray();
        if (body is not [loadStaticField, _, _, _, _, returnOpcode])
        {
            return null;
        }

        int token = BitConverter.ToInt32(body, startIndex: 1);
        FieldInfo? field;
        try
        {
            field = getter.Module.ResolveField(token, genericTypeArguments: type.IsGenericType ? type.GetGenericArguments() : null, genericMethodArguments: null);
        }
        catch (ArgumentException)
        {
            return null;
        }

        return field is { IsStatic: true }
            && field.DeclaringType == type
            && field.FieldType == property.PropertyType
            && field.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false)
            ? type.GetField(field.Name, bindingAttr: BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            : null;
    }

    // A field that a static property of its type is verified to read.
    private static bool IsVerifiedBacking(Type type, FieldInfo field)
    {
        if (!field.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
        {
            return false;
        }

        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        foreach (PropertyInfo property in type.GetProperties(flags))
        {
            if (property.GetIndexParameters().Length == 0 && VerifiedBacking(property) is FieldInfo backing && backing.MetadataToken == field.MetadataToken)
            {
                return true;
            }
        }

        return false;
    }

    // A member that answers no text under an open type holds no text only if its value does.
    // The value is read from a static field, never from a getter. A member whose value the census
    // cannot read so is unknown.
    private static void AddOpenMember(Type type, StaticShape shape, Type declared, FieldInfo? valueField, List<TextMember> members, bool readValues)
    {
        if (valueField is null || SkipsValue(type))
        {
            members.Add(new TextMember(shape.ReportedName, Declared: declared, Raw: null, ValueRead: false, Verdict: TextVerdict.Unknown));
        }
        else if (readValues)
        {
            members.Add(new TextMember(shape.ReportedName, Declared: declared, Raw: valueField.GetValue(null), ValueRead: true, Verdict: TextVerdict.None));
        }
    }

    // A text member in a type whose values the census does not read, a generic definition or a
    // compiler-generated type, is unknown when the census reads values, by the same rule as an
    // open member with no field to read. Its declaration still counts when only names are read.
    private static TextVerdict UnreadVerdict(Type type, StaticShape shape, bool readValues)
        => readValues && shape.Verdict == TextVerdict.Text && SkipsValue(type) ? TextVerdict.Unknown : shape.Verdict;

    private static bool SkipsValue(Type type)
        => type.ContainsGenericParameters || type.Name.StartsWith('<') || type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false);

    private static List<string> Failures(IEnumerable<Type> roots, FrozenDictionary<string, string> exemptions)
    {
        List<string> failures = [];
        foreach (TextMember member in Collect(roots, readValues: true))
        {
            AddFailures(member, exemptions: exemptions, failures: failures);
        }

        return failures;
    }

    private static void AddFailures(TextMember member, FrozenDictionary<string, string> exemptions, List<string> failures)
    {
        if (s_workingStorage.ContainsKey(member.Name) || s_unknownShapes.ContainsKey(member.Name))
        {
            return;
        }

        if (member.Verdict == TextVerdict.Unknown)
        {
            if (!s_originalTexts.ContainsKey(member.Name))
            {
                failures.Add($"{member.Name} is an unknown shape");
            }

            return;
        }

        if (!member.ValueRead)
        {
            return;
        }

        if (member.Verdict == TextVerdict.None)
        {
            try
            {
                CheckNoText(member.Raw, declared: member.Declared, slot: "", path: []);
            }
            catch (UnknownValueException exception)
            {
                failures.Add($"{member.Name}{exception.Slot} is an unknown shape");
            }

            return;
        }

        object? value = member.Raw;
        if (value is null)
        {
            failures.Add($"{member.Name} is null");
            return;
        }

        if (IsDefaultImmutableArray(value))
        {
            failures.Add($"{member.Name} is default");
            return;
        }

        List<TextPiece> pieces = [];
        try
        {
            ReadPieces(value, declared: member.Declared, slot: "", pieces: pieces, path: []);
        }
        catch (UnknownValueException exception)
        {
            failures.Add($"{member.Name}{exception.Slot} is an unknown shape");
            return;
        }

        if (pieces.Count == 0)
        {
            failures.Add($"{member.Name} is empty");
            return;
        }

        foreach (TextPiece piece in pieces)
        {
            AddOneEntry(member.Name, slot: piece.Slot, text: piece.Text, exemptions: exemptions, failures: failures);
        }
    }

    private static void AddOneEntry(string tableName, string slot, string? text, FrozenDictionary<string, string> exemptions, List<string> failures)
    {
        string entryName = tableName + slot;
        if (exemptions.ContainsKey(entryName))
        {
            if (!string.IsNullOrEmpty(text))
            {
                failures.Add($"{entryName} exemption entry is not empty");
            }

            return;
        }

        if (string.IsNullOrEmpty(text))
        {
            failures.Add($"{entryName} is empty");
        }
        else if (string.IsNullOrWhiteSpace(text))
        {
            failures.Add($"{entryName} is whitespace");
        }
    }

    private static string[] TextsOf(object? value, Type declared)
    {
        List<TextPiece> pieces = [];
        ReadPieces(value, declared: declared, slot: "", pieces: pieces, path: []);
        return [.. pieces.Select(piece => piece.Text)];
    }

    private static bool IsFrameworkAssembly(Assembly assembly)
    {
        string? name = assembly.GetName().Name;
        return name is null
            || name.Equals("System", comparisonType: StringComparison.Ordinal)
            || name.Equals("netstandard", comparisonType: StringComparison.Ordinal)
            || name.Equals("mscorlib", comparisonType: StringComparison.Ordinal)
            || name.StartsWith("System.", comparisonType: StringComparison.Ordinal)
            || name.StartsWith("Microsoft.", comparisonType: StringComparison.Ordinal);
    }

    private static Type UnwrapNullable(Type type)
        => type.IsGenericType && !type.ContainsGenericParameters && type.GetGenericTypeDefinition() == typeof(Nullable<>)
            ? type.GenericTypeArguments[0]
            : type;

    private static string TableName(Type type, string memberName) => $"{type.FullName}.{memberName}";

    private static string[] TextsOf(string tableName)
    {
        foreach (TextMember member in Collect(GameRoots(), readValues: true))
        {
            if (member.Name == tableName)
            {
                return TextsOf(member.Raw, declared: member.Declared);
            }
        }

        throw new InvalidOperationException($"The census has no table {tableName}.");
    }

    // A map whose seated player, the independent slot 0, exists, so the dialogs can read its settings.
    private static StrategicMap MapWithOnePlayer()
    {
        PlayerCollection players = new(null) { Holder = EngineFixture.Engine };
        players.ClearChildren();
        _ = players.AddChild(new Player(null) { Holder = EngineFixture.Engine, Status = PlayerStatus.Playing });
        _ = players.AddChild(new Player(null) { Holder = EngineFixture.Engine, Status = PlayerStatus.Playing });
        return new StrategicMap(null, holder: EngineFixture.Engine) { Players = players };
    }

    // Loads the module with its layout over the interface graphics, the fonts and General, as the
    // game does. Image libraries resolve under the engine fixture root, and a missing library shows no message.
    private static void WithModule<T>(Func<UIContext, T> create, Action<T> body) where T : DataModule, ILayoutModule
    {
        string previousImagePath = ImageLibraries.BaseImageLibraryPath;
        Action<string> previousMessage = LegacyApplication.MessageHandler;
        UIContext ui = new(EngineFixture.Engine);
        T? module = null;
        try
        {
            LegacyApplication.MessageHandler = _ => { };
            ImageLibraries.BaseImageLibraryPath = EngineFixture.Root + Path.DirectorySeparatorChar;
            LayoutSession session = new();
            _ = ui.Load(session, module: new UIGraphics());
            _ = ui.Load(session, module: new UIFonts());
            _ = ui.Load(session, module: new General(ui));
            // The world map's layout reads the title window's main window. A title window without
            // its layout gives it none, which the scenario info page does not need.
            _ = ui.Add(new TitleWindow(ui));
            module = ui.Load(session, module: create(ui));
            body(module);
        }
        finally
        {
            module?.Dispose();
            ui.Find<General>()?.Dispose();
            ui.Dispose();
            ImageLibraries.BaseImageLibraryPath = previousImagePath;
            LegacyApplication.MessageHandler = previousMessage;
        }
    }
}
