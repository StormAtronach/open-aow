using System.Text;
using Aow.Engine;
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Formats.Schema;
using Aow.Formats.Tree;
using Aow.Game.AI.Groups;
using Aow.Game.Combat;
using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

[Collection("Engine")]
[EngineState]
public sealed class NarrowModelLoadTests
{
    [Fact]
    public void ACombatPositionOutsideTheModelByteIsRefusedByName()
    {
        ObjectNode tree = new(null, slot: null);
        tree.Add("Position", new IntegerNode(1, signed: false, value: 300));
        using CombatObject combatObject = new(null) { Holder = EngineFixture.Engine };
        ConversionException error = Assert.Throws<ConversionException>(() => TreeReader.Read(tree, objectValue: combatObject, factory: new EnginePersistableFactory(EngineFixture.Engine)));
        Assert.Equal("root.Position", error.Diagnostic.Path);
        Assert.Equal("300", error.Diagnostic.Value);
        Assert.Contains("Position", error.Message, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void AnEnumOutsideItsUnderlyingTypeIsRefusedByName()
    {
        ObjectNode tree = TreeWriter.Write(new EnumProbe(), factory: new EnginePersistableFactory(EngineFixture.Engine));
        EnumNode stored = Assert.IsType<EnumNode>(tree.Find("Value"));
        tree = new(null, slot: null);
        tree.Add("Value", new EnumNode(stored.TypeName, width: 1, signed: false, value: 300));
        ConversionException error = Assert.Throws<ConversionException>(() => TreeReader.Read(tree, objectValue: new EnumProbe(), factory: new EnginePersistableFactory(EngineFixture.Engine)));
        Assert.Equal("root.Value", error.Diagnostic.Path);
        Assert.Equal("300", error.Diagnostic.Value);
    }

    [Fact]
    public void AnArrayElementOutsideUInt16IsRefusedByName()
    {
        ListNode list = new();
        list.Items.Add(new IntegerNode(2, signed: false, value: 65_536));
        ObjectNode tree = new(null, slot: null);
        tree.Add("Value", list);
        ConversionException error = Assert.Throws<ConversionException>(() => TreeReader.Read(tree, objectValue: new UInt16ArrayProbe(), factory: new EnginePersistableFactory(EngineFixture.Engine)));
        Assert.Equal("root.Value[0]", error.Diagnostic.Path);
        Assert.Equal("65536", error.Diagnostic.Value);
    }

    [Fact]
    public void AVersion11DocumentNamesItsVersion()
    {
        byte[] bytes = Encoding.UTF8.GetBytes("""{"$format":"OpenAoW","$version":11}""");
        ConversionException error = Assert.Throws<ConversionException>(() => GameFiles.Read(bytes, fileName: "old.oasg"));
        Assert.Contains("version 11", error.Message, comparisonType: StringComparison.Ordinal);
        Assert.Contains("version 12", error.Message, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void FieldFlagsOutsideTheStoredWordAreRefusedByName()
    {
        ObjectNode tree = new(null, slot: null);
        tree.Add("FieldFlags", new IntegerNode(2, signed: false, value: 65_697));
        using MapField field = new(null) { Holder = EngineFixture.Engine };
        ConversionException error = Assert.Throws<ConversionException>(() => TreeReader.Read(tree, objectValue: field, factory: new EnginePersistableFactory(EngineFixture.Engine)));
        Assert.Equal(Codes.Range, error.Diagnostic.Code);
        Assert.Equal("65697", error.Diagnostic.Value);
    }

    [Fact]
    public void APackedCoordinateWithAFourthByteIsRefusedByName()
    {
        ObjectNode tree = new(null, slot: null);
        tree.Add("PatrolFrom", new IntegerNode(4, signed: true, value: 16_777_217));
        using PatrolAIGroup group = new(null) { Holder = EngineFixture.Engine };
        ConversionException error = Assert.Throws<ConversionException>(() => TreeReader.Read(tree, objectValue: group, factory: new EnginePersistableFactory(EngineFixture.Engine) { OwnDocument = true }));
        Assert.Equal(Codes.Range, error.Diagnostic.Code);
        Assert.Equal("PatrolFrom", error.Diagnostic.Path);
        Assert.Equal("16777217", error.Diagnostic.Value);
    }

    [Fact]
    public void AWideViewRoundTripsInOwnFormatAndOriginalExportRefusesIt()
    {
        using StrategicMap map = new(null, holder: EngineFixture.Engine) { Status = HexSpriteMapStatuses.Destroying, SeatedPlayer = PlayerId.Player2 };
        SetViewCenter(map);
        using IDisposable scope = EngineFixture.UseMap(map);
        EnginePersistableFactory factory = new(EngineFixture.Engine);
        using Player player = new(null) { Holder = EngineFixture.Engine, View = new MapCoordinate(200, 5, 0) };
        player.SetPlayerIndex(PlayerId.Player2);
        ObjectNode tree = TreeWriter.Write(player, factory);
        JsonObject document = DocumentBackend.Write(tree, classValue: FormatSchema.Current.Get("Player"), schema: FormatSchema.Current, engine: "game");
        Assert.Equal(200L, ((JsonInteger)((JsonObject)document["View"]!)["X"]!).Value);
        ObjectNode read = DocumentBackend.Read(document, classValue: FormatSchema.Current.Get("Player"), schema: FormatSchema.Current, engine: "game");
        using Player loaded = new(null) { Holder = EngineFixture.Engine };
        TreeReader.Read(read, objectValue: loaded, factory);
        Assert.Equal(200, loaded.View.X);
        ConversionException error = Assert.Throws<ConversionException>(() => OriginalBackend.Write(tree, classValue: FormatSchema.Current.Get("Player"), schema: FormatSchema.Current, engine: "game"));
        Assert.Equal(Codes.Unrepresentable, error.Diagnostic.Code);
    }

    [Fact]
    public void AWideViewWritesAndLoadsTheSameBytesThroughTheGameBoundary()
    {
        ImportResult imported = GameFiles.Import(File.ReadAllBytes(InstalledSave.Save), GameProfile.WorldMap.Profile, kind: "save", fileName: "wide.oasg");
        JsonObject root = (JsonObject)imported.Document["root"]!;
        JsonObject player = (JsonObject)((JsonArray)((JsonObject)root["Players"]!)["Children"]!).Items[0];
        JsonObject view = new JsonObject().Add("X", new JsonInteger(200)).Add("Y", new JsonInteger(5)).Add("MapLevel", new JsonInteger(0));
        if (player.Find("View") is { } storedView)
        {
            storedView.Value = view;
        }
        else
        {
            _ = player.Add("View", view);
        }
        byte[] bytes = GameFiles.Write(imported.Document);

        GameFileResult loaded = GameBoundary.PrepareLoad(bytes, fileName: "wide.oasg", use: GameProfile.WorldMap, validators: FormatMapping.Validators);
        Assert.True(loaded.Succeeded);
        Assert.True(loaded.Own);
        Assert.False(loaded.HasImage);
        GameFileTree tree = GameBoundary.ReadTree(loaded, use: GameProfile.WorldMap);
        GameFileResult saved = GameBoundary.PrepareSave(tree.Root, tree.ClassName, fileName: "wide.oasg", use: GameProfile.WorldMap, validators: FormatMapping.Validators);
        Assert.True(saved.Succeeded);
        GameFileResult reloaded = GameBoundary.PrepareLoad(saved.Bytes!, fileName: "wide.oasg", use: GameProfile.WorldMap, validators: FormatMapping.Validators);
        Assert.True(reloaded.Succeeded);
        Assert.False(reloaded.HasImage);
    }

    [Fact]
    public void MoraleValuesOutsideTheModelByteAreRefusedByName()
    {
        using StrategicMap map = new(null, holder: EngineFixture.Engine) { Status = HexSpriteMapStatuses.Destroying };
        using IDisposable scope = EngineFixture.UseMap(map);
        using ArmyView view = new(null) { Holder = EngineFixture.Engine };
        UnitResource resource = new(EngineFixture.Engine.GamePack.UnitResources) { Level = 1, Race = -1 };
        Unit unit = new(null) { Holder = EngineFixture.Engine };
        unit.SetUnitResource(resource);
        Assert.True(view.Units.AddUnit(unit));
        ObjectNode tree = TreeWriter.Write(view, factory: new EnginePersistableFactory(EngineFixture.Engine));
        ListNode morale = (ListNode)tree.Find("MoraleValues")!;
        morale.Items[0] = new IntegerNode(4, signed: true, value: 300);
        ConversionException error = Assert.Throws<ConversionException>(() => TreeReader.Read(tree, objectValue: view, factory: new EnginePersistableFactory(EngineFixture.Engine)));
        Assert.Equal(Codes.Range, error.Diagnostic.Code);
        Assert.Equal("300", error.Diagnostic.Value);
    }

    [Fact]
    public void PlayerCollectionBeginUpdateToleratesAnEmptySlot()
    {
        using PlayerCollection players = new(null) { Holder = EngineFixture.Engine };
        players.SetChild(0, child: null);
        Assert.Null(Record.Exception(players.BeginUpdate));
    }

    private static void SetViewCenter(StrategicMap map)
    {
        HexGeometry.HexToPixel(200, 5, out int pixelX, out int pixelY);
        typeof(StrategicMap).GetProperty(nameof(StrategicMap.ViewPixelX))!.SetValue(map, value: pixelX);
        typeof(StrategicMap).GetProperty(nameof(StrategicMap.ViewPixelY))!.SetValue(map, value: pixelY);
        typeof(StrategicMap).GetProperty(nameof(StrategicMap.ViewMapLevel))!.SetValue(map, value: 0);
    }

    private sealed class UInt16ArrayProbe : IPersistable
    {
        private readonly ushort[] _values = new ushort[1];

        public void Persist(IPersister persister) => persister.UInt16Array("Value", _values);
    }

    private sealed class EnumProbe : IPersistable
    {
        public GroupBehavior Value { get; private set; }

        public void Persist(IPersister persister) => Value = persister.Enum("Value", Value);
    }
}
