using System.Reflection;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Json;
using Aow.Formats.Schema;
using Aow.Formats.Tree;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Hexes;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

// Issue 573. A builder walk lays a road on every hex CanConstructRoad accepts, including a forest,
// skips the hexes it refuses, charges 10 gold per road, and the road is drawn and survives both
// save formats. Validate refuses the path when the player is one gold short of that cost.
[Collection("Engine")]
[EngineState]
public sealed class BuildRoadTests
{
    private const int StartGold = 1_000;
    private const int RoadGold = 10;

    private enum HexKind
    {
        Grass,
        Water,
        Structure,
        Claim,
        Underground,
        Mountain,
        Hill,
        Bridge,
        Road,
        Forest,
    }

    private sealed class MinimalUnit() : Unit(null)
    {
        public override int Moves => 40;

        public override int GetMovePoints() => 40;

        public override int GetHitPoints() => 10;

        public override int GetHits() => 10;

        public override int GetDefense() => 2;

        public override int GetResistance() => 2;

        public override int GetObtainValue() => 50;

        public override int UnitGraphicsResourceIndex => 0;

        public override bool GetTransporter() => false;

        public override int GetTransportCapacity() => 0;

        public override UnitType GetUnitType() => default;

        public override UnitSize UnitSize => default;

        public override Alignment GetAlignment() => default;

        public override string GetName() => "MinimalUnit";

        public override MoveTypes GetMoveTypes() => MoveTypes.Walking;

        public override int GetAbilityLevel(AbilityId abilityId) => 0;

        public override DamageTypes GetImmunityTypes() => DamageTypes.None;

        public override int GetRace() => -1;

        public override int GetUnitMoraleValue(PlayerId? player, int independentRelation) => 0;
    }

    // Above the army, so GetPlayer stays the other player while the builder stands on the hex.
    private sealed class OtherPlayerClaim(PlayerId player) : HexSprite(null), IFieldOwner
    {
        public override int GetShowPriority() => 2_000_000_000;

        public PlayerId? GetFieldPlayer(MapFieldVisit visit) => player;
    }

    // A structure whose terrain is covered, so CanConstructRoad refuses the hex. Show priority and
    // the army notices do not read a resource.
    private sealed class BlockingStructure() : Structure(null)
    {
        public override int GetShowPriority() => 100;

        public override FootprintCell<TerrainType> GetTerrain(int index) => FootprintCell<TerrainType>.Of(World.Map.TerrainType.Grass);

        public override void UpdateMapField(in HexSpriteMapFieldInfo info) => info.MapField.FieldFlags |= MapField.AITargetFlag;

        public override void ArmyPlaced(ArmyHexSprite sprite, MapFieldVisit visit)
        {
        }

        public override void ArmyRemoved(ArmyHexSprite sprite, MapFieldVisit visit)
        {
        }

        public override void ArmyChanged(ArmyHexSprite sprite, MapFieldVisit visit)
        {
        }
    }

    private sealed class RecordingImage() : LibraryImage(null!)
    {
        public List<(int X, int Y)> Calls { get; } = [];

        public override void Show(int x, int y, in LockedSurface surface) => Calls.Add((x, y));
    }

    [Fact]
    public void BuilderLaysRoadsOnAcceptedHexesAndSkipsRefusedOnes()
    {
        using GamePack pack = GamePack.Create(owner: null, holder: EngineFixture.Engine);
        using IDisposable packScope = EngineFixture.UsePack(pack);
        _ = new UnitGraphicsResource(pack.UnitGraphicsResources) { Holder = EngineFixture.Engine };
        EnsureRoadLists(pack);
        using IDisposable registered = RegisterClasses([EngineClass.Of<Road>(), EngineClass.Of<Road.Resource>(), EngineClass.Of<AbstractHexagon>()]);

        RecordingImage[] images = new RecordingImage[9];
        Road.Resource roadResource = new(owner: null!) { Holder = EngineFixture.Engine, ResourceId = 41 };
        roadResource.TerrainList.SetTerrain(0, value: (int)TerrainType.Grass);
        roadResource.TerrainList.SetOverlay(0, overlayNumber: (int)OverlayType.Road);
        _ = pack.MapObjectResourceList.AddChild(roadResource);
        IEngineAttachment.WalkAttachToEngine(roadResource, engine: EngineFixture.Engine);
        pack.RoadControl.RegisterResource(roadResource);
        for (int index = 0; index < images.Length; index++)
        {
            images[index] = new RecordingImage();
            roadResource.ImageLibrary.SetImage(index, image: images[index]);
        }

        (StrategicMap map, MapLevel level) = CreateStrategicMap(width: 16, height: 16);
        using StrategicMap ownedMap = map;
        using IDisposable mapScope = EngineFixture.UseMap(map);
        List<MapCoordinate> forward = Column(startX: 8, startY: 12, count: 12);
        Dictionary<MapCoordinate, HexKind> kinds = new()
        {
            [forward[0]] = HexKind.Grass,
            [forward[1]] = HexKind.Grass,
            [forward[2]] = HexKind.Water,
            [forward[3]] = HexKind.Structure,
            [forward[4]] = HexKind.Claim,
            [forward[5]] = HexKind.Underground,
            [forward[6]] = HexKind.Mountain,
            [forward[7]] = HexKind.Hill,
            [forward[8]] = HexKind.Bridge,
            [forward[9]] = HexKind.Road,
            [forward[10]] = HexKind.Grass,
            [forward[11]] = HexKind.Forest,
        };
        int resourceId = 50;
        foreach ((MapCoordinate coordinate, HexKind kind) in kinds)
        {
            TerrainType terrain = kind switch
            {
                HexKind.Water => TerrainType.Water,
                HexKind.Underground => TerrainType.UndergroundWater,
                HexKind.Grass or HexKind.Structure or HexKind.Claim or HexKind.Mountain or HexKind.Hill or HexKind.Bridge or HexKind.Road or HexKind.Forest => TerrainType.Grass,
                _ => throw new ArgumentOutOfRangeException(paramName: nameof(kind), actualValue: kind, message: "The hex kind is outside the road cases."),
            };
            OverlayType? overlay = kind switch
            {
                HexKind.Mountain => OverlayType.Mountain,
                HexKind.Hill => OverlayType.Hill,
                HexKind.Bridge => OverlayType.Bridge,
                HexKind.Forest => OverlayType.Vegetation,
                HexKind.Grass or HexKind.Water or HexKind.Structure or HexKind.Claim or HexKind.Underground or HexKind.Road => null,
                _ => throw new ArgumentOutOfRangeException(paramName: nameof(kind), actualValue: kind, message: "The hex kind is outside the road cases."),
            };
            PlaceHexagon(pack, map: map, coordinate: coordinate, terrain: terrain, overlay: overlay, resourceId: resourceId);
            resourceId++;
        }

        // Vegetation is an overlay the original accepts. The forest is one hex, so ClearTerrain
        // disposes it and the road takes the hex.
        TerrainMapObject terrainMapObject = PlaceForest(pack, map: map, coordinate: forward[11], resourceId: resourceId);
        resourceId++;
        MapField forestField = level.GetField(forward[11].X, forward[11].Y);
        Assert.Same(terrainMapObject, forestField.FindOwnedHexSprite<TerrainMapObject>());
        Assert.Equal(OverlayType.Vegetation, forestField.OverlayType);

        MapCoordinate joined = Neighbor(forward[1], hexNumber: 3);
        PlaceHexagon(pack, map: map, coordinate: joined, terrain: TerrainType.Grass, overlay: null, resourceId: resourceId);
        MapObject? sideRoad = pack.RoadControl.Place(map.MapContainer, joined.X, joined.Y, L: joined.MapLevel, terrainType: (int)TerrainType.Grass);
        MapObject? pathRoad = pack.RoadControl.Place(map.MapContainer, forward[9].X, forward[9].Y, L: 0, terrainType: (int)TerrainType.Grass);
        Assert.NotNull(sideRoad);
        Assert.NotNull(pathRoad);
        Road existingSide = Assert.IsType<Road>(sideRoad);
        Road existingPath = Assert.IsType<Road>(pathRoad);

        MapField structureField = level.GetField(forward[3].X, forward[3].Y);
        BlockingStructure structure = new() { Holder = EngineFixture.Engine };
        structure.SetOwner(structureField);
        OtherPlayerClaim claim = new(player: PlayerId.Player2) { Holder = EngineFixture.Engine };
        MapField claimField = level.GetField(forward[4].X, forward[4].Y);
        claim.SetOwner(claimField);
        // GetPlayer asks only when the field records an owner. A placed owner sprite sets that flag.
        claimField.FieldFlags |= MapField.OwnerFlag;

        ArmyHexSprite sprite = CreateArmy(level.GetField(forward[0].X, forward[0].Y));
        Player builder = map.Players.GetPlayers(PlayerId.Player1)!;
        builder.SetGems(StartGold);

        MovePath path = [];
        for (int index = forward.Count - 1; index >= 0; index--)
        {
            _ = path.Add(new PathStep(Location: forward[index], MoveCost: 1));
        }

        MoveArmyTokenEvent tokenEvent = new(owner: null) { Holder = EngineFixture.Engine };
        Assert.True(tokenEvent.Setup(sprite, selection: 1, path: path, mode: ArmyMoveModes.BuildRoads));
        int cost = AbilityRules.RoadConstructionCost(sprite.Army!.Player, path: tokenEvent.Path, movePoints: sprite.Army.MovePoints(selection: 1), engine: EngineFixture.Engine);
        List<int> acceptedY = [];
        for (int index = 0; index < tokenEvent.Path.Count; index++)
        {
            MapField field = level.GetField(tokenEvent.Path[index].Location.X, tokenEvent.Path[index].Location.Y);
            if (AbilityRules.CanConstructRoad(sprite.Army.Player, field))
            {
                acceptedY.Add(tokenEvent.Path[index].Location.Y);
            }
        }

        Assert.True(condition: acceptedY.Count == 4, userMessage: string.Join(separator: ",", values: acceptedY));
        Assert.Contains(forward[11].Y, collection: acceptedY);
        int acceptedCount = acceptedY.Count;
        Assert.Equal(acceptedCount * RoadGold, cost);
        Assert.True(map.SetViewPort(0, pixelY: 0, mapLevel: 0, width: 512, height: 512));
        map.StaticSceneInvalid = false;

        tokenEvent.InitializeMove();
        Assert.Equal(MoveStatus.Done, tokenEvent.DefaultMove());

        Assert.Equal(StartGold - cost, builder.Gems);
        foreach ((MapCoordinate coordinate, HexKind kind) in kinds)
        {
            MapField field = level.GetField(coordinate.X, coordinate.Y);
            Road? road = field.FindOwnedHexSprite<Road>();
            Assert.NotNull(field.FindOwnedHexSprite<AbstractHexagon>());
            if (kind is HexKind.Grass or HexKind.Forest)
            {
                Assert.NotNull(road);
                Assert.Equal(OverlayType.Road, field.OverlayType);
                if (kind is HexKind.Forest)
                {
                    Assert.Null(field.FindOwnedHexSprite<TerrainMapObject>());
                }
            }
            else if (kind is HexKind.Road)
            {
                Assert.Same(pathRoad, road);
                Assert.Equal(OverlayType.Road, field.OverlayType);
            }
            else
            {
                Assert.Null(road);
            }
        }

        Road builtBeside = level.GetField(forward[1].X, forward[1].Y).FindOwnedHexSprite<Road>()!;
        Assert.NotEqual(0, builtBeside.Transitions & Bit(forward[1], to: joined));
        Assert.NotEqual(0, existingSide.Transitions & Bit(joined, to: forward[1]));
        Road builtNextToPath = level.GetField(forward[10].X, forward[10].Y).FindOwnedHexSprite<Road>()!;
        Assert.NotEqual(0, builtNextToPath.Transitions & Bit(forward[10], to: forward[9]));
        Assert.NotEqual(0, existingPath.Transitions & Bit(forward[9], to: forward[10]));
        Assert.True(map.StaticSceneInvalid);
        builtBeside.Show(pixelXSurface: 0, pixelYSurface: 0, lockedSurface: default);
        int shownCount = 0;
        foreach (RecordingImage image in images)
        {
            shownCount += image.Calls.Count;
        }

        Assert.True(shownCount > 0);
        sprite.SetOwner(null);
        structure.SetOwner(null);
        claim.SetOwner(null);
        SaveAndLoad(level, coordinate: forward[1], resourceId: roadResource.ResourceId, transitions: builtBeside.Transitions);
    }

    [Fact]
    public void BuildRoadFailureIsThrownWhenPlaceReturnsNothing()
    {
        using GamePack pack = GamePack.Create(owner: null, holder: EngineFixture.Engine);
        using IDisposable packScope = EngineFixture.UsePack(pack);
        _ = new UnitGraphicsResource(pack.UnitGraphicsResources) { Holder = EngineFixture.Engine };
        EnsureRoadLists(pack);

        (StrategicMap map, MapLevel level) = CreateStrategicMap(width: 8, height: 8);
        using StrategicMap ownedMap = map;
        using IDisposable mapScope = EngineFixture.UseMap(map);
        List<MapCoordinate> forward = Column(startX: 2, startY: 4, count: 2);
        PlaceHexagon(pack, map: map, coordinate: forward[0], terrain: TerrainType.Grass, overlay: null, resourceId: 70);
        PlaceHexagon(pack, map: map, coordinate: forward[1], terrain: TerrainType.Grass, overlay: null, resourceId: 71);
        ArmyHexSprite sprite = CreateArmy(level.GetField(forward[0].X, forward[0].Y));
        map.Players.GetPlayers(PlayerId.Player1).SetGems(StartGold);
        MovePath path = [];
        _ = path.Add(new PathStep(Location: forward[1], MoveCost: 1));
        _ = path.Add(new PathStep(Location: forward[0], MoveCost: 1));
        MoveArmyTokenEvent tokenEvent = new(owner: null) { Holder = EngineFixture.Engine };
        Assert.True(tokenEvent.Setup(sprite, selection: 1, path: path, mode: ArmyMoveModes.BuildRoads));
        tokenEvent.InitializeMove();
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => tokenEvent.DefaultMove());
        Assert.Equal("Build Road Failure", exception.Message);
    }

    [Fact]
    public void BuildRoadsRefusesOneGoldShortAndAcceptsTheExactCost()
    {
        using GamePack pack = GamePack.Create(owner: null, holder: EngineFixture.Engine);
        using IDisposable packScope = EngineFixture.UsePack(pack);
        _ = new UnitGraphicsResource(pack.UnitGraphicsResources) { Holder = EngineFixture.Engine };

        (StrategicMap map, MapLevel level) = CreateStrategicMap(width: 8, height: 8);
        using StrategicMap ownedMap = map;
        using IDisposable mapScope = EngineFixture.UseMap(map);
        List<MapCoordinate> forward = Column(startX: 2, startY: 4, count: 2);
        PlaceHexagon(pack, map: map, coordinate: forward[0], terrain: TerrainType.Grass, overlay: null, resourceId: 80);
        PlaceHexagon(pack, map: map, coordinate: forward[1], terrain: TerrainType.Grass, overlay: null, resourceId: 81);
        ArmyHexSprite sprite = CreateArmy(level.GetField(forward[0].X, forward[0].Y));
        Player builder = map.Players.GetPlayers(PlayerId.Player1);
        MovePath path = [];
        _ = path.Add(new PathStep(Location: forward[1], MoveCost: 1));
        _ = path.Add(new PathStep(Location: forward[0], MoveCost: 1));
        MoveArmyTokenEvent tokenEvent = new(owner: null) { Holder = EngineFixture.Engine };
        Assert.True(tokenEvent.Setup(sprite, selection: 1, path: path, mode: ArmyMoveModes.BuildRoads));
        int cost = AbilityRules.RoadConstructionCost(sprite.Army.Player, path: tokenEvent.Path, movePoints: sprite.Army.MovePoints(selection: 1), engine: EngineFixture.Engine);
        Assert.Equal(20, cost);

        // The installed control reports a valid path, so the gold comparison is the refusal.
        using AcceptingMoveControl accepting = new(map);
        MoveControl previous = InstallMoveControl(map, replacement: accepting);
        try
        {
            builder.SetGems(19);
            Assert.False(tokenEvent.Validate());
            builder.SetGems(20);
            Assert.True(tokenEvent.Validate());
        }
        finally
        {
            _ = InstallMoveControl(map, replacement: previous);
        }
    }

    private static void SaveAndLoad(MapLevel level, MapCoordinate coordinate, int resourceId, int transitions)
    {
        FormatSchema schema = FormatSchema.Current;
        SchemaClass classValue = schema.Get("MapLevel");
        EnginePersistableFactory factory = new(EngineFixture.Engine);
        ObjectNode node = TreeWriter.Write(level, factory: factory);
        byte[] image = OriginalBackend.Write(node, classValue: classValue, schema: schema, engine: "game");
        JsonObject document = DocumentBackend.Write(node, classValue: classValue, schema: schema, engine: "game");
        Load(OriginalBackend.Read(image, classValue: classValue, schema: schema, engine: "game"), coordinate: coordinate, resourceId: resourceId, transitions: transitions);
        Load(DocumentBackend.Read(document, classValue: classValue, schema: schema, engine: "game"), coordinate: coordinate, resourceId: resourceId, transitions: transitions);
    }

    private static void Load(ObjectNode node, MapCoordinate coordinate, int resourceId, int transitions)
    {
        StrategicMap map = new(owner: null, holder: EngineFixture.Engine);
        MapContainer container = new(owner: map) { Holder = EngineFixture.Engine, Map = map };
        map.MapContainer = container;
        MapLevel level = new(container);
        try
        {
            TreeReader.Read(node, objectValue: level, factory: new EnginePersistableFactory(EngineFixture.Engine));
            level.Loaded();
            level.UpdateTerrain();
            level.Activate();
            MapField field = level.GetField(coordinate.X, coordinate.Y);
            Road? road = field.FindOwnedHexSprite<Road>();
            Assert.NotNull(road);
            Assert.Equal(OverlayType.Road, field.OverlayType);
            Assert.Equal(resourceId, road.ResourceId);
            Assert.Equal(transitions, road.Transitions);
            Assert.NotNull(field.FindOwnedHexSprite<AbstractHexagon>());
        }
        finally
        {
            level.Dispose();
            map.Dispose();
        }
    }

    private static IDisposable RegisterClasses(EngineClass[] classes)
    {
        List<EngineClass> added = [];
        foreach (EngineClass engineClass in classes)
        {
            if (!EngineFixture.Engine.ClassTable.ContainsKey(engineClass.ClassId))
            {
                added.Add(engineClass);
            }
        }

        if (added.Count != 0)
        {
            EngineFixture.Engine.RegisterEngineClasses(added.ToArray());
        }

        return new ClassRegistration(added);
    }

    private sealed class ClassRegistration(List<EngineClass> added) : IDisposable
    {
        public void Dispose()
        {
            if (added.Count != 0)
            {
                EngineFixture.Engine.UnregisterEngineClasses(added.ToArray());
            }
        }
    }

    private static void EnsureRoadLists(GamePack pack)
    {
        if (pack.RoadControl.ResourcesOrNull is null || pack.RoadControl.Resources.Count == 0)
        {
            IEngineAttachment.WalkAttachToEngine(pack.RoadControl, engine: EngineFixture.Engine);
        }
    }

    private static void PlaceHexagon(GamePack pack, StrategicMap map, MapCoordinate coordinate, TerrainType terrain, OverlayType? overlay, int resourceId)
    {
        AbstractHexagonResource resource = new(owner: null) { Holder = EngineFixture.Engine, ResourceId = resourceId };
        resource.TerrainList.SetTerrain(0, value: (int)terrain);
        if (overlay is not null)
        {
            resource.TerrainList.SetOverlay(0, overlayNumber: (int)overlay);
        }

        _ = pack.MapObjectResourceList.AddChild(resource);
        AbstractHexagon hexagon = new(owner: null) { Holder = EngineFixture.Engine };
        hexagon.SetResource(resource);
        hexagon.ResourceLinked = true;
        Assert.True(map.PlaceHex(hexagon, hexX: coordinate.X, hexY: coordinate.Y, L: coordinate.MapLevel));
    }

    private static TerrainMapObject PlaceForest(GamePack pack, StrategicMap map, MapCoordinate coordinate, int resourceId)
    {
        TerrainMapObjectResource resource = new(owner: null) { Holder = EngineFixture.Engine, ResourceId = resourceId };
        resource.TerrainList.SetTerrain(0, value: (int)TerrainType.Grass);
        resource.TerrainList.SetOverlay(0, overlayNumber: (int)OverlayType.Vegetation);
        _ = pack.MapObjectResourceList.AddChild(resource);
        TerrainMapObject terrainMapObject = new(owner: null) { Holder = EngineFixture.Engine };
        terrainMapObject.SetResource(resource);
        Assert.True(map.PlaceHex(terrainMapObject, hexX: coordinate.X, hexY: coordinate.Y, L: coordinate.MapLevel));
        return terrainMapObject;
    }

    private static MoveControl InstallMoveControl(StrategicMap map, MoveControl replacement)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        FieldInfo? field = null;
        foreach (FieldInfo candidate in map.GetType().GetFields(flags))
        {
            if (candidate.FieldType == typeof(MoveControl))
            {
                field = candidate;
                break;
            }
        }

        if (field is null)
        {
            throw new InvalidOperationException("The move control field is missing.");
        }

        MoveControl previous = (MoveControl)(field.GetValue(map) ?? throw new InvalidOperationException("The move control is missing."));
        field.SetValue(map, value: replacement);
        return previous;
    }

    private sealed class AcceptingMoveControl(GameMap owner) : MoveControl(owner)
    {
        public override void ProcessMove(MoveControlSettings settings) => settings.SetupMovePointData(4, 4, levelCount: 1);
    }

    private static ArmyHexSprite CreateArmy(MapField field)
    {
        ArmyHexSprite sprite = new(owner: null) { Holder = EngineFixture.Engine };
        sprite.SetOwner(field);
        sprite.Connect();
        sprite.Army.Player = PlayerId.Player1;
        MinimalUnit unit = new() { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        _ = sprite.Army.AddChild(unit);
        unit.SetOwnerWithoutNotify(sprite.Army);
        _ = sprite.PlaceOnMap();
        sprite.ArmyUpdated(sender: sprite);
        return sprite;
    }

    private static (StrategicMap Map, MapLevel Level) CreateStrategicMap(int width, int height)
    {
        StrategicMap map = new(owner: null, holder: EngineFixture.Engine) { Day = 2 };
        MapContainer container = new(owner: null) { Holder = EngineFixture.Engine, Map = map };
        MapLevel level = new(container);
        level.CreateMapFieldList(width, height);
        container.Width = width;
        container.Height = height;
        container.LevelCount = 1;
        map.MapContainer = container;
        IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);
        while (map.Players.Count < 3)
        {
            Player added = new(owner: null) { Holder = EngineFixture.Engine };
            added.SetOwner(map.Players);
        }

        for (int slot = 0; slot < 3; slot++)
        {
            Player player = map.Players[slot];
            player.PlayerIndex = PlayerId.FromInt32(slot);
            player.Status = PlayerStatus.Playing;
            player.PlayerType = slot == 0 ? PlayerType.Independent : PlayerType.Human;
        }

        return (map, level);
    }

    private static List<MapCoordinate> Column(int startX, int startY, int count)
    {
        List<MapCoordinate> coordinates = [new MapCoordinate((sbyte)startX, (sbyte)startY, MapLevel: 0)];
        for (int index = 1; index < count; index++)
        {
            coordinates.Add(Neighbor(coordinates[index - 1], hexNumber: 1));
        }

        return coordinates;
    }

    private static MapCoordinate Neighbor(MapCoordinate origin, int hexNumber)
    {
        int offsetX = 0;
        int offsetY = 0;
        HexGeometry.HexNumberToHex(hexNumber, ref offsetX, ref offsetY);
        HexGeometry.TranslateHex(0, fromHexY: 0, toHexX: origin.X, toHexY: origin.Y, hexX: offsetX, hexY: offsetY, newHexX: out int x, newHexY: out int y);
        return new MapCoordinate((sbyte)x, (sbyte)y, MapLevel: origin.MapLevel);
    }

    private static int Bit(MapCoordinate from, MapCoordinate to)
    {
        int direction = 0;
        for (int hexNumber = 1; hexNumber <= 6; hexNumber++)
        {
            if (Neighbor(from, hexNumber) == to)
            {
                direction = hexNumber;
            }
        }

        Assert.InRange(direction, low: 1, high: 6);
        return 1 << (direction - 1);
    }
}
