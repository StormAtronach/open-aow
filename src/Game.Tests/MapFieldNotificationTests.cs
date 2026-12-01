using System.Reflection;
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Draw.Animations;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Hexes;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Game.World.Terrain;

namespace Aow.Game.Tests;

// Issue 349 pass P3: pins every converted map field notification and hazard query across
// groups M1 (0x10, 0x11), M3 (0x1102, 0x1103, 0x1124, 0x1140, 0x1142), and M4 (0x1105,
// 0x1120, 0x1132, 0x1150, 0x1151), including virtual/override chains and preset continuation.
[Collection("Engine")]
[EngineState]
public sealed class MapFieldNotificationTests
{
    private sealed class MinimalUnit(CustomNode? owner, DamageTypes immunities = DamageTypes.None) : Unit(owner)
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

        public override DamageTypes GetImmunityTypes() => immunities;

        public override int GetRace() => -1;

        public override int GetUnitMoraleValue(PlayerId? player, int independentRelation) => 0;
    }

    private sealed class SpyPresenceObserver(int priority, List<string> log, string label) : HexSprite(null!), IArmyPresenceObserver
    {
        public override int GetShowPriority() => priority;

        public void ArmyPlaced(ArmyHexSprite sprite, MapFieldVisit visit) => log.Add($"{label}:placed:{visit.HexNumber}");

        public void ArmyRemoved(ArmyHexSprite sprite, MapFieldVisit visit) => log.Add($"{label}:removed:{visit.HexNumber}");

        public void ArmyChanged(ArmyHexSprite sprite, MapFieldVisit visit) => log.Add($"{label}:changed:{visit.HexNumber}");

        public void ArmyMoving(ArmyHexSprite sprite, MapField destination, MapFieldVisit visit) => log.Add($"{label}:moving:{destination.HexX},{destination.HexY}");

        public void ArmyArrived(ArmyHexSprite sprite, MapFieldVisit visit) => log.Add($"{label}:arrived:{visit.HexNumber}");
    }

    private sealed class SpyFireTarget(int priority, List<string> log, string label) : HexSprite(null!), IFireTarget
    {
        public override int GetShowPriority() => priority;

        public void Burn(Fire fire, MapFieldVisit visit) => log.Add($"{label}:{visit.HexNumber}");
    }

    private sealed class SpyStormTarget(int priority, List<string> log, string label) : HexSprite(null!), IStormTarget
    {
        public override int GetShowPriority() => priority;

        public void TakeStorm(StormType storm, int distance, PlayerId? player, MapFieldVisit visit)
            => log.Add($"{label}:{storm}:{distance}:{PlayerIdExtensions.ToOriginal(player)}:{visit.HexNumber}");
    }

    private sealed class MagicShieldSprite(int priority) : HexSprite(null!)
    {
        public override int GetShowPriority() => priority;

        public override void MapFieldMessageProc(ref MapFieldMessage message)
        {
            if (message.MessageId == 4393)
            {
                MapFieldMessageParameters param = message.Param;
                param[0] = 1;
                message.Param = param;
            }
        }
    }

    private sealed class PrioritizedImageLibraryTerrain(int priority) : ImageLibraryTerrainMapObject(null!)
    {
        public override int GetShowPriority() => priority;
    }

    private sealed class PrioritizedTerrainMapObject(int priority) : TerrainMapObject(null)
    {
        public override int GetShowPriority() => priority;
    }

    private sealed class TestTerrainResource : TerrainMapObjectResource
    {
        public TestTerrainResource(int decorationType) : base(null!)
        {
            Holder = EngineFixture.Engine;
            DecorationType = decorationType;
            TerrainList.SetTerrain(0, value: 1);
            EngineMessage.InitializeMessage(out EngineMessage attach, messageId: 0x2000_0008, sender: this);
            attach.Payload = EngineFixture.Engine;
            MessageProc(ref attach, sender: this);
        }
    }

    private sealed class TestImageLibraryResource : ImageLibraryTerrainMapObjectResource
    {
        public TestImageLibraryResource() : base(null!)
        {
            Holder = EngineFixture.Engine;
            TerrainList.SetTerrain(0, value: 1);
            EngineMessage.InitializeMessage(out EngineMessage attach, messageId: 0x2000_0008, sender: this);
            attach.Payload = EngineFixture.Engine;
            MessageProc(ref attach, sender: this);
        }
    }

    private sealed class TestMultiHexResource : MultiHexMapObjectResource
    {
        public TestMultiHexResource(bool setHex0 = true, bool setHex1 = false) : base(null!)
        {
            Holder = EngineFixture.Engine;
            if (setHex0)
            {
                TerrainList.SetTerrain(0, value: 1);
            }

            if (setHex1)
            {
                TerrainList.SetTerrain(1, value: 1);
            }

            EngineMessage.InitializeMessage(out EngineMessage attach, messageId: 0x2000_0008, sender: this);
            attach.Payload = EngineFixture.Engine;
            MessageProc(ref attach, sender: this);
        }
    }

    private sealed class TestTeleportResource : Teleport.Resource
    {
        public TestTeleportResource() : base(null!)
        {
            Holder = EngineFixture.Engine;
            TerrainList.SetTerrain(0, value: 1);
            EngineMessage.InitializeMessage(out EngineMessage attach, messageId: 0x2000_0008, sender: this);
            attach.Payload = EngineFixture.Engine;
            MessageProc(ref attach, sender: this);
        }
    }

    private static (StrategicMap Map, MapLevel Level) CreateStrategicMap(int width = 5, int height = 5, bool withPlayers = false)
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine) { Day = 2 };
        MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = map };
        MapLevel level = new(container);
        level.CreateMapFieldList(width, height);
        container.Width = width;
        container.Height = height;
        container.LevelCount = 1;
        map.MapContainer = container;
        EngineMessage.InitializeMessage(out EngineMessage attach, messageId: 0x2000_0008, sender: map);
        attach.Payload = EngineFixture.Engine;
        level.MessageProc(ref attach, sender: map);

        if (withPlayers)
        {
            while (map.Players.Count < 3)
            {
                Player added = new(null) { Holder = EngineFixture.Engine };
                added.SetOwner(map.Players);
            }

            for (int slot = 0; slot < 3; slot++)
            {
                Player player = map.Players[slot];
                player.PlayerIndex = PlayerId.FromInt32(slot);
                player.Status = PlayerStatus.Playing;
                player.PlayerType = slot == 0 ? PlayerType.Independent : PlayerType.Human;
            }
        }

        return (map, level);
    }

    private static ArmyHexSprite CreateArmyOnField(MapField field, PlayerId player, DamageTypes immunities = DamageTypes.None)
    {
        ArmyHexSprite sprite = new(null) { Holder = EngineFixture.Engine };
        sprite.SetOwner(field);
        sprite.Connect();
        sprite.Army!.Player = player;
        MinimalUnit unit = new(null, immunities: immunities) { Holder = EngineFixture.Engine, Player = player };
        _ = sprite.Army.AddChild(unit);
        unit.SetOwnerWithoutNotify(sprite.Army);
        return sprite;
    }

    private sealed class TrackedMapObject(int priority = 100) : MapObject(null)
    {
        public bool IsDisposed { get; private set; }

        public override int GetShowPriority() => priority;

        public override void Dispose()
        {
            IsDisposed = true;
            base.Dispose();
        }
    }

    private sealed class TrackedAbstractHexagon(int priority = 110) : AbstractHexagon(null!)
    {
        public bool IsDisposed { get; private set; }

        public override int GetShowPriority() => priority;

        public override void Dispose()
        {
            IsDisposed = true;
            base.Dispose();
        }
    }

    private sealed class TrackedUnitHexSprite(int priority = 120) : UnitHexSprite(null)
    {
        public bool IsDisposed { get; private set; }

        public override int GetShowPriority() => priority;

        public override void Dispose()
        {
            IsDisposed = true;
            base.Dispose();
        }
    }

    private sealed class TrackedFire(int priority = 130) : Fire(null!)
    {
        public bool IsDisposed { get; private set; }

        public override int GetShowPriority() => priority;

        public override void Dispose()
        {
            IsDisposed = true;
            base.Dispose();
        }
    }

    private sealed class TrackedCrop(int priority = 140) : Crop(null)
    {
        public bool IsDisposed { get; private set; }

        public override int GetShowPriority() => priority;

        public override void Dispose()
        {
            IsDisposed = true;
            base.Dispose();
        }
    }

    private sealed class TrackedPoisonCloud(int priority = 150) : PoisonCloud(null!)
    {
        public bool IsDisposed { get; private set; }

        public override int GetShowPriority() => priority;

        public override void Dispose()
        {
            IsDisposed = true;
            base.Dispose();
        }
    }

    private sealed class TrackedSmokeCloud(CustomNode owner, int priority = 160) : SmokeCloud(owner)
    {
        public bool IsDisposed { get; private set; }

        public override int GetShowPriority() => priority;

        public override void Dispose()
        {
            IsDisposed = true;
            base.Dispose();
        }
    }

    private sealed class TrackedTerrainMapObject(int priority = 170) : TerrainMapObject(null)
    {
        public int ClearTerrainCalls { get; private set; }
        public int LastClearedHexNumber { get; private set; } = -1;
        public bool IsDisposed { get; private set; }

        public override int GetShowPriority() => priority;

        public override void ClearTerrain(MapField? mapField, int hexNumber)
        {
            ClearTerrainCalls++;
            LastClearedHexNumber = hexNumber;
            base.ClearTerrain(mapField, hexNumber);
        }

        public override void Dispose()
        {
            IsDisposed = true;
            base.Dispose();
        }
    }

    private sealed class TrackedHolyGround(int priority = 180) : HolyGround(null)
    {
        public bool IsDisposed { get; private set; }

        public override int GetShowPriority() => priority;

        public override void Dispose()
        {
            IsDisposed = true;
            base.Dispose();
        }
    }

    private sealed class TrackedPoisonPlant(int priority = 190) : PoisonPlant(null)
    {
        public bool IsDisposed { get; private set; }

        public override int GetShowPriority() => priority;

        public override void Dispose()
        {
            IsDisposed = true;
            base.Dispose();
        }
    }

    // M1 0x10 pin (item 7): exercises real TerrainMapObject.ClearTerrain, Crop, PoisonCloud,
    // SmokeCloud, Fire, AbstractHexagon, UnitHexSprite, and separates MapObject's terrain test
    // from its hex 0 test.
    [Fact]
    public void ClearTerrainDisposesMapObjectKeepsAbstractHexagonAndGatesEditorSprites()
    {
        (StrategicMap map, MapLevel level) = CreateStrategicMap();
        using StrategicMap ownedMap = map;
        using IDisposable scope = EngineFixture.UseMap(map);
        using TestMultiHexResource hex0TerrainResource = new(setHex0: true, setHex1: false);
        using TestMultiHexResource noTerrainResource = new(setHex0: false, setHex1: false);
        using TestMultiHexResource hex1OnlyTerrainResource = new(setHex0: false, setHex1: true);
        using TestTerrainResource terrainMapObjectResource = new(decorationType: 2);
        using TestImageLibraryResource cropResource = new();

        MapField field = level.GetField(2, 2);

        // Separate MapObject's hex == 0 test from its terrain != null test.
        TrackedMapObject mapObjectHexZeroNoTerrain = new(priority: 100) { Holder = EngineFixture.Engine };
        mapObjectHexZeroNoTerrain.SetResource(noTerrainResource);
        TrackedMapObject mapObjectHexOneWithTerrain = new(priority: 101) { Holder = EngineFixture.Engine };
        mapObjectHexOneWithTerrain.SetResource(hex1OnlyTerrainResource);
        TrackedMapObject mapObjectHexOneNoTerrain = new(priority: 102) { Holder = EngineFixture.Engine };
        mapObjectHexOneNoTerrain.SetResource(noTerrainResource);

        TrackedTerrainMapObject terrainObject = new() { Holder = EngineFixture.Engine };
        terrainObject.SetResource(terrainMapObjectResource);
        TrackedAbstractHexagon hexagon = new() { Holder = EngineFixture.Engine };
        hexagon.SetResource(hex0TerrainResource);
        TrackedCrop crop = new() { Holder = EngineFixture.Engine };
        crop.SetResource(cropResource);
        TrackedUnitHexSprite unitSprite = new() { Holder = EngineFixture.Engine };
        TrackedFire fire = new() { Holder = EngineFixture.Engine };
        fire.SetResource(hex0TerrainResource);
        TrackedPoisonCloud poisonCloud = new() { Holder = EngineFixture.Engine };
        poisonCloud.SetResource(hex0TerrainResource);
        TrackedSmokeCloud smokeCloud = new(null!) { Holder = EngineFixture.Engine };
        smokeCloud.SetResource(hex0TerrainResource);

        _ = field.AddHexSprite(mapObjectHexZeroNoTerrain, hexNumber: 0);
        _ = field.AddHexSprite(mapObjectHexOneWithTerrain, hexNumber: 1);
        _ = field.AddHexSprite(mapObjectHexOneNoTerrain, hexNumber: 1);
        _ = field.AddHexSprite(terrainObject, hexNumber: 0);
        _ = field.AddHexSprite(hexagon, hexNumber: 0);
        _ = field.AddHexSprite(crop, hexNumber: 0);
        _ = field.AddHexSprite(unitSprite, hexNumber: 0);
        _ = field.AddHexSprite(fire, hexNumber: 0);
        _ = field.AddHexSprite(poisonCloud, hexNumber: 0);
        _ = field.AddHexSprite(smokeCloud, hexNumber: 0);

        map.ClearTerrain(2, 2, L: 0, radius: 0, terrainType: -1);

        Assert.True(mapObjectHexZeroNoTerrain.IsDisposed);
        Assert.True(mapObjectHexOneWithTerrain.IsDisposed);
        Assert.False(mapObjectHexOneNoTerrain.IsDisposed);
        Assert.Equal(1, terrainObject.ClearTerrainCalls);
        Assert.Equal(0, terrainObject.LastClearedHexNumber);
        Assert.True(terrainObject.IsDisposed);
        Assert.False(hexagon.IsDisposed);
        Assert.False(crop.IsDisposed);
        Assert.False(unitSprite.IsDisposed);
        Assert.False(fire.IsDisposed);
        Assert.False(poisonCloud.IsDisposed);
        Assert.False(smokeCloud.IsDisposed);

        // In editor mode, UnitHexSprite, Fire, PoisonCloud, and SmokeCloud clear while AbstractHexagon and Crop stay.
        map.Status |= HexSpriteMapStatuses.Editting;
        map.ClearTerrain(2, 2, L: 0, radius: 0, terrainType: -1);

        Assert.False(mapObjectHexOneNoTerrain.IsDisposed);
        Assert.False(hexagon.IsDisposed);
        Assert.False(crop.IsDisposed);
        Assert.True(unitSprite.IsDisposed);
        Assert.True(fire.IsDisposed);
        Assert.True(poisonCloud.IsDisposed);
        Assert.True(smokeCloud.IsDisposed);
    }

    // M1 0x11 pin: GetDecorationType returns -1 on empty field, continues past -1 preset, and stops on first non-negative answer.
    [Fact]
    public void GetDecorationTypeContinuesPastMinusOneAndStopsOnFirstAnswer()
    {
        using TestTerrainResource noneResource = new(decorationType: -1);
        using TestTerrainResource forestResource = new(decorationType: 4);
        using TestTerrainResource hillResource = new(decorationType: 7);

        MapField field = new(null) { Holder = EngineFixture.Engine };
        Assert.Equal(-1, field.GetDecorationType());

        PrioritizedTerrainMapObject topNone = new(priority: 300) { Holder = EngineFixture.Engine };
        topNone.SetResource(noneResource);
        PrioritizedTerrainMapObject middleForest = new(priority: 200) { Holder = EngineFixture.Engine };
        middleForest.SetResource(forestResource);
        PrioritizedTerrainMapObject bottomHill = new(priority: 100) { Holder = EngineFixture.Engine };
        bottomHill.SetResource(hillResource);

        _ = field.AddHexSprite(bottomHill, hexNumber: 0);
        _ = field.AddHexSprite(middleForest, hexNumber: 0);
        _ = field.AddHexSprite(topNone, hexNumber: 0);

        Assert.Equal(4, field.GetDecorationType());
    }

    // M3 0x1102, 0x1103, 0x1124, 0x1140, 0x1142 pin (item 7): exercises real PlaceOnMap,
    // ArmyUpdated, MoveTo (past a real Teleport), and RemoveFromMap senders.
    [Fact]
    public void ArmyPresenceNotificationsRunRealSendersAndTeleportArmyMoving()
    {
        using GamePack pack = GamePack.Create(null!, holder: EngineFixture.Engine);
        using IDisposable packScope = EngineFixture.UsePack(pack);
        _ = new UnitGraphicsResource(pack.UnitGraphicsResources) { Holder = EngineFixture.Engine };

        (StrategicMap map, MapLevel level) = CreateStrategicMap(withPlayers: true);
        using StrategicMap ownedMap = map;
        using IDisposable scope = EngineFixture.UseMap(map);
        using TestTeleportResource teleportResource = new();

        MapField origin = level.GetField(1, 1);
        MapField nonTeleportTarget = level.GetField(2, 1);
        MapField teleportDestination = level.GetField(3, 2);
        origin.SetTerrain(TerrainType.Grass);
        nonTeleportTarget.SetTerrain(TerrainType.Grass);
        teleportDestination.SetTerrain(TerrainType.Grass);

        Teleport teleport = new(null) { Holder = EngineFixture.Engine, EditMode = true };
        teleport.SetResource(teleportResource);
        typeof(Teleport)
            .GetProperty("Destination", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(teleport, value: new MapCoordinate(3, 2, 0));
        Assert.True(teleport.PlaceHex(map.MapContainer!, hexX: 1, hexY: 1, hexLevel: 0));
        teleport.EditMode = false;

        List<string> log = [];
        SpyPresenceObserver originBottom = new(priority: 100, log: log, label: "origin-bottom");
        SpyPresenceObserver originTop = new(priority: 200, log: log, label: "origin-top");
        SpyPresenceObserver destObserver = new(priority: 150, log: log, label: "dest");
        _ = origin.AddHexSprite(originBottom, hexNumber: 0);
        _ = origin.AddHexSprite(originTop, hexNumber: 0);
        _ = teleportDestination.AddHexSprite(destObserver, hexNumber: 0);

        ArmyHexSprite armySprite = CreateArmyOnField(origin, player: PlayerId.Player1);
        _ = armySprite.PlaceOnMap();
        armySprite.ArmyUpdated(sender: armySprite);

        // Moving to a non-matching hex invokes ArmyMoving without firing Teleport's destination animation.
        _ = armySprite.MoveTo(nonTeleportTarget, moveCost: 0);
        Assert.Null(origin.FindHexSprite(typeof(ImageSequenceAnimation)));
        Assert.Null(nonTeleportTarget.FindHexSprite(typeof(ImageSequenceAnimation)));

        // Move back to origin, then move to the Teleport's exact Destination: Teleport.ArmyMoving fires real animations.
        _ = armySprite.MoveTo(origin, moveCost: 0);
        _ = armySprite.MoveTo(teleportDestination, moveCost: 0);
        Assert.NotNull(origin.FindHexSprite(typeof(ImageSequenceAnimation)));
        Assert.NotNull(teleportDestination.FindHexSprite(typeof(ImageSequenceAnimation)));

        armySprite.RemoveFromMap();

        Assert.Contains("origin-top:placed:0", collection: log);
        Assert.Contains("origin-bottom:placed:0", collection: log);
        Assert.True(log.IndexOf("origin-top:placed:0") < log.IndexOf("origin-bottom:placed:0"));
        Assert.Contains("origin-top:changed:0", collection: log);
        Assert.Contains("origin-bottom:changed:0", collection: log);
        Assert.Contains("origin-top:moving:3,2", collection: log);
        Assert.Contains("origin-bottom:moving:3,2", collection: log);
        Assert.Contains("dest:arrived:0", collection: log);
        Assert.Contains("dest:removed:0", collection: log);
    }

    // M4 0x1105 pin: Fire.TriggerDamage visits every IFireTarget and burns Crop on the same field.
    [Fact]
    public void FireTriggerDamageDisposesCropAndVisitsFireTargetsInPriorityOrder()
    {
        (StrategicMap map, MapLevel level) = CreateStrategicMap();
        using StrategicMap ownedMap = map;
        using IDisposable scope = EngineFixture.UseMap(map);
        using TestImageLibraryResource resource = new();

        MapField field = level.GetField(2, 2);
        Fire fire = new(null!) { Holder = EngineFixture.Engine };
        fire.SetResource(resource);
        fire.SetOwner(field);
        TrackedCrop crop = new() { Holder = EngineFixture.Engine };
        crop.SetResource(resource);

        List<string> log = [];
        SpyFireTarget bottom = new(priority: 100, log: log, label: "bottom");
        SpyFireTarget top = new(priority: 200, log: log, label: "top");

        _ = field.AddHexSprite(bottom, hexNumber: 0);
        _ = field.AddHexSprite(crop, hexNumber: 0);
        _ = field.AddHexSprite(top, hexNumber: 0);

        fire.TriggerDamage();

        Assert.True(crop.IsDisposed);
        Assert.Equal(["top:0", "bottom:0"], actual: log);
    }

    // M4 0x1120 pin: Endangers continues past a hazard the army is immune to and stops on the first harmful hazard.
    [Fact]
    public void EndangersContinuesPastImmuneHazardAndStopsOnHarmfulHazard()
    {
        (StrategicMap map, MapLevel level) = CreateStrategicMap();
        using StrategicMap ownedMap = map;
        using IDisposable scope = EngineFixture.UseMap(map);
        using TestImageLibraryResource fireResource = new();
        using TestMultiHexResource cloudResource = new();

        MapField field = level.GetField(2, 2);
        Fire fire = new(null!) { Holder = EngineFixture.Engine };
        fire.SetResource(fireResource);
        PoisonCloud poisonCloud = new(null!) { Holder = EngineFixture.Engine };
        poisonCloud.SetResource(cloudResource);

        _ = field.AddHexSprite(poisonCloud, hexNumber: 0);
        _ = field.AddHexSprite(fire, hexNumber: 0);

        ArmyHexSprite fireImmuneArmy = CreateArmyOnField(level.GetField(1, 1), player: PlayerId.Player1, immunities: DamageTypes.Fire);
        ArmyHexSprite bothImmuneArmy = CreateArmyOnField(level.GetField(1, 2), player: PlayerId.Player1, immunities: DamageTypes.Fire | DamageTypes.Poison);

        // Fire returns null for a fire-immune army, so Ask continues to PoisonCloud which answers true.
        Assert.True(field.Ask<IFieldHazard, bool>((hazard, visit) => hazard.Endangers(fireImmuneArmy, visit: visit)));

        // Both Fire and PoisonCloud return null when the army is immune to both.
        Assert.Null(field.Ask<IFieldHazard, bool>((hazard, visit) => hazard.Endangers(bothImmuneArmy, visit: visit)));
    }

    // M4 0x1132 pin (item 7): MapField.RestoreTerrain runs real HolyGround and PoisonPlant
    // restoration with player and duration guards in both passing and failing states.
    [Fact]
    public void RestoreTerrainRunsRealHolyGroundAndPoisonPlantWithGuardsInBothStates()
    {
        (StrategicMap map, MapLevel level) = CreateStrategicMap();
        using StrategicMap ownedMap = map;
        using IDisposable scope = EngineFixture.UseMap(map);
        using TestImageLibraryResource terrainResource = new();

        MapField field = level.GetField(2, 2);
        PrioritizedImageLibraryTerrain plain = new(priority: 100) { Holder = EngineFixture.Engine };
        plain.SetResource(terrainResource);

        TrackedHolyGround holyGround = new()
        {
            Holder = EngineFixture.Engine,
            Player = PlayerId.Independent,
            Duration = 3,
            OriginalOverlay = -1,
        };
        holyGround.SetResource(terrainResource);
        holyGround.SetOwner(field);

        TrackedPoisonPlant poisonPlant = new()
        {
            Holder = EngineFixture.Engine,
            CasterPlayer = PlayerId.Independent,
            DaysRemaining = 2,
            OriginalOverlay = -1,
        };
        poisonPlant.SetResource(terrainResource);
        poisonPlant.SetOwner(field);

        _ = field.AddHexSprite(plain, hexNumber: 0);
        _ = field.AddHexSprite(holyGround, hexNumber: 0);
        _ = field.AddHexSprite(poisonPlant, hexNumber: 0);

        // Player <= 0 fails the player guard on both real receivers.
        field.RestoreTerrain();
        Assert.False(holyGround.IsDisposed);
        Assert.False(poisonPlant.IsDisposed);

        // Player > 0 with duration == 0 fails the duration guard on both real receivers.
        holyGround.Player = PlayerId.Player1;
        holyGround.Duration = 0;
        poisonPlant.CasterPlayer = PlayerId.Player1;
        poisonPlant.DaysRemaining = 0;
        field.RestoreTerrain();
        Assert.False(holyGround.IsDisposed);
        Assert.False(poisonPlant.IsDisposed);

        // Player > 0 and duration > 0 pass both guards and run real RestoreTerrain().
        holyGround.Duration = 3;
        poisonPlant.DaysRemaining = 2;
        field.RestoreTerrain();
        Assert.True(holyGround.IsDisposed);
        Assert.True(poisonPlant.IsDisposed);
    }

    // M4 0x1150 pin: TriggerStormDamage passes storm, distance and player, and PoisonCloud disposes only on Fire at distance 0.
    [Fact]
    public void TakeStormPassesDistanceAndDisposesPoisonCloudOnlyOnDirectFire()
    {
        (StrategicMap map, MapLevel level) = CreateStrategicMap();
        using StrategicMap ownedMap = map;
        using IDisposable scope = EngineFixture.UseMap(map);
        using TestMultiHexResource cloudResource = new();

        MapField center = level.GetField(2, 2);
        TrackedPoisonCloud cloud = new() { Holder = EngineFixture.Engine };
        cloud.SetResource(cloudResource);
        _ = center.AddHexSprite(cloud, hexNumber: 0);

        List<string> log = [];
        SpyStormTarget spy = new(priority: 300, log: log, label: "spy");
        _ = center.AddHexSprite(spy, hexNumber: 0);

        // Pestilence at distance 0 keeps the poison cloud alive.
        AbilityRules.TriggerStormDamage(StormType.Pestilence, x: 2, y: 2, mapLevel: 0, innerRadius: 0, outerRadius: 0, player: PlayerId.Player1, engine: EngineFixture.Engine);
        Assert.False(cloud.IsDisposed);
        Assert.Equal(["spy:Pestilence:0:1:0"], actual: log);

        // Fire centered one hex away hits center at distance 1, which keeps the cloud alive.
        log.Clear();
        AbilityRules.TriggerStormDamage(StormType.Fire, x: 2, y: 1, mapLevel: 0, innerRadius: 1, outerRadius: 1, player: PlayerId.Player2, engine: EngineFixture.Engine);
        Assert.False(cloud.IsDisposed);
        Assert.Equal(["spy:Fire:1:2:0"], actual: log);

        // Fire centered directly on the cloud (distance 0, hex 0) disposes the cloud.
        AbilityRules.TriggerStormDamage(StormType.Fire, x: 2, y: 2, mapLevel: 0, innerRadius: 0, outerRadius: 0, player: PlayerId.Player2, engine: EngineFixture.Engine);
        Assert.True(cloud.IsDisposed);
    }

    // M4 0x1151 pin (item 7): RetrieveStormDamageInfo folds real ArmyHexSprite.GetStormDamage
    // across unshielded fields and skips a real army on a magic-shielded field.
    [Fact]
    public void RetrieveStormDamageInfoFoldsStormDamageAcrossFieldsAndHonorsMagicShield()
    {
        (StrategicMap map, MapLevel level) = CreateStrategicMap(withPlayers: true);
        using StrategicMap ownedMap = map;
        using IDisposable scope = EngineFixture.UseMap(map);

        map.Players[PlayerId.Player1].DiplomaticRelations.ValidateHistory();
        map.Players[PlayerId.Player2].DiplomaticRelations.ValidateHistory();
        map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);

        // Real unshielded enemy army on (2, 1) and real shielded enemy army on (2, 3).
        MapField unshieldedField = level.GetField(2, 1);
        ArmyHexSprite realUnshieldedArmy = CreateArmyOnField(unshieldedField, player: PlayerId.Player2);
        _ = unshieldedField.AddHexSprite(realUnshieldedArmy, hexNumber: 0);

        MapField shieldedField = level.GetField(2, 3);
        ArmyHexSprite realShieldedArmy = CreateArmyOnField(shieldedField, player: PlayerId.Player2);
        MagicShieldSprite shield = new(priority: 100);
        _ = shieldedField.AddHexSprite(realShieldedArmy, hexNumber: 0);
        _ = shieldedField.AddHexSprite(shield, hexNumber: 0);

        // Real army on center field at non-zero hexNumber must also contribute zero.
        MapField centerField = level.GetField(2, 2);
        ArmyHexSprite nonZeroHexArmy = CreateArmyOnField(level.GetField(4, 4), player: PlayerId.Player2);
        _ = centerField.AddHexSprite(nonZeroHexArmy, hexNumber: 1);

        // Measure the single real unshielded army alone first.
        AbilityRules.RetrieveStormDamageInfo(
            PlayerId.Player1,
            storm: StormType.Fire,
            x: 2,
            y: 1,
            level: 0,
            innerRadius: 0,
            outerRadius: 0,
            info: out StormDamageInfo singleInfo,
            engine: EngineFixture.Engine);
        Assert.True(singleInfo.EnemyDamage > 0, userMessage: "Real ArmyHexSprite.GetStormDamage must produce non-zero enemy damage.");
        Assert.True(singleInfo.EnemyValue > 0, userMessage: "Real ArmyHexSprite.GetStormDamage must produce non-zero enemy value.");

        // Fold across center (2, 2) with outerRadius 1 covering unshielded (2, 1), shielded (2, 3), and non-zero hex on (2, 2).
        AbilityRules.RetrieveStormDamageInfo(
            PlayerId.Player1,
            storm: StormType.Fire,
            x: 2,
            y: 2,
            level: 0,
            innerRadius: 0,
            outerRadius: 1,
            info: out StormDamageInfo shieldedFoldInfo,
            engine: EngineFixture.Engine);

        Assert.Equal(PlayerId.Player1, shieldedFoldInfo.Player);
        Assert.Equal(singleInfo.EnemyValue, shieldedFoldInfo.EnemyValue);
        Assert.Equal(singleInfo.EnemyDamage, shieldedFoldInfo.EnemyDamage);
        Assert.Equal(singleInfo.FriendlyValue, shieldedFoldInfo.FriendlyValue);
        Assert.Equal(singleInfo.FriendlyDamage, shieldedFoldInfo.FriendlyDamage);

        // Removing the magic shield causes the second real army to enter the fold and double the totals.
        _ = shieldedField.RemoveHexSprite(shield);
        AbilityRules.RetrieveStormDamageInfo(
            PlayerId.Player1,
            storm: StormType.Fire,
            x: 2,
            y: 2,
            level: 0,
            innerRadius: 0,
            outerRadius: 1,
            info: out StormDamageInfo unshieldedFoldInfo,
            engine: EngineFixture.Engine);

        Assert.Equal(singleInfo.EnemyValue * 2, unshieldedFoldInfo.EnemyValue);
        Assert.Equal(singleInfo.EnemyDamage * 2, unshieldedFoldInfo.EnemyDamage);

        // Pin StormDamage operator + directly as well.
        StormDamage sum = new StormDamage(FriendlyValue: 1, EnemyValue: 2, FriendlyDamage: 3, EnemyDamage: 4)
            + new StormDamage(FriendlyValue: 10, EnemyValue: 20, FriendlyDamage: 30, EnemyDamage: 40);
        Assert.Equal(new StormDamage(FriendlyValue: 11, EnemyValue: 22, FriendlyDamage: 33, EnemyDamage: 44), actual: sum);
    }
}
