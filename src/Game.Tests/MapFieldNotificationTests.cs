using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw;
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

    private sealed class StubStormArmySprite(int priority, StormDamage part) : ArmyHexSprite(null)
    {
        public int StormDamageCalls { get; private set; }
        public int TakeStormCalls { get; private set; }

        public override int GetShowPriority() => priority;

        public override StormDamage GetStormDamage(StormType storm, int distance, in StormDamageInfo context, MapFieldVisit visit)
        {
            StormDamageCalls++;
            return visit.Field.GetMagicShieldActive() ? default : part;
        }

        public override void TakeStorm(StormType storm, int distance, PlayerId? player, MapFieldVisit visit)
        {
            if (visit.HexNumber == 0 && !visit.Field.GetMagicShieldActive())
            {
                TakeStormCalls++;
            }
        }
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

    private sealed class SpyRestoreTerrain(int priority) : ImageLibraryTerrainMapObject(null!)
    {
        public int RestoreCalls { get; private set; }

        public override int GetShowPriority() => priority;

        public override void RestoreTerrain(MapFieldVisit visit) => RestoreCalls++;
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
        public TestMultiHexResource() : base(null!)
        {
            Holder = EngineFixture.Engine;
            TerrainList.SetTerrain(0, value: 1);
            EngineMessage.InitializeMessage(out EngineMessage attach, messageId: 0x2000_0008, sender: this);
            attach.Payload = EngineFixture.Engine;
            MessageProc(ref attach, sender: this);
        }
    }

    private static (StrategicMap Map, MapLevel Level) CreateStrategicMap(int width = 5, int height = 5)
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

    // M1 0x10 pin: ClearTerrain disposes plain MapObject, keeps AbstractHexagon, and gates UnitHexSprite and Fire on Editting.
    [Fact]
    public void ClearTerrainDisposesMapObjectKeepsAbstractHexagonAndGatesEditorSprites()
    {
        (StrategicMap map, MapLevel level) = CreateStrategicMap();
        using StrategicMap ownedMap = map;
        using IDisposable scope = EngineFixture.UseMap(map);
        using TestMultiHexResource resource = new();

        MapField field = level.GetField(2, 2);
        TrackedMapObject plainObject = new() { Holder = EngineFixture.Engine };
        plainObject.SetResource(resource);
        TrackedAbstractHexagon hexagon = new() { Holder = EngineFixture.Engine };
        hexagon.SetResource(resource);
        TrackedUnitHexSprite unitSprite = new() { Holder = EngineFixture.Engine };
        TrackedFire fire = new() { Holder = EngineFixture.Engine };
        fire.SetResource(resource);

        _ = field.AddHexSprite(plainObject, hexNumber: 0);
        _ = field.AddHexSprite(hexagon, hexNumber: 0);
        _ = field.AddHexSprite(unitSprite, hexNumber: 0);
        _ = field.AddHexSprite(fire, hexNumber: 0);

        map.ClearTerrain(2, 2, L: 0, radius: 0, terrainType: -1);

        Assert.True(plainObject.IsDisposed);
        Assert.False(hexagon.IsDisposed);
        Assert.False(unitSprite.IsDisposed);
        Assert.False(fire.IsDisposed);

        // In editor mode, UnitHexSprite and Fire both clear while AbstractHexagon still keeps its sprite.
        map.Status |= HexSpriteMapStatuses.Editting;
        map.ClearTerrain(2, 2, L: 0, radius: 0, terrainType: -1);

        Assert.False(hexagon.IsDisposed);
        Assert.True(unitSprite.IsDisposed);
        Assert.True(fire.IsDisposed);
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

    // M3 0x1102, 0x1103, 0x1124, 0x1140, 0x1142 pin: all five army presence events dispatch in reverse sprite order.
    [Fact]
    public void ArmyPresenceNotificationsVisitObserversInPriorityOrderAndTeleportOverridesStructure()
    {
        (StrategicMap map, MapLevel level) = CreateStrategicMap();
        using StrategicMap ownedMap = map;
        using IDisposable scope = EngineFixture.UseMap(map);

        MapField field = level.GetField(1, 1);
        MapField destination = level.GetField(3, 2);
        List<string> log = [];

        SpyPresenceObserver bottom = new(priority: 100, log: log, label: "bottom");
        SpyPresenceObserver top = new(priority: 200, log: log, label: "top");
        _ = field.AddHexSprite(bottom, hexNumber: 0);
        _ = field.AddHexSprite(top, hexNumber: 0);

        ArmyHexSprite armySprite = CreateArmyOnField(field, player: PlayerId.Player1);

        field.Visit<IArmyPresenceObserver>((observer, visit) => observer.ArmyPlaced(armySprite, visit: visit));
        field.Visit<IArmyPresenceObserver>((observer, visit) => observer.ArmyChanged(armySprite, visit: visit));
        field.Visit<IArmyPresenceObserver>((observer, visit) => observer.ArmyMoving(armySprite, destination: destination, visit: visit));
        field.Visit<IArmyPresenceObserver>((observer, visit) => observer.ArmyArrived(armySprite, visit: visit));
        field.Visit<IArmyPresenceObserver>((observer, visit) => observer.ArmyRemoved(armySprite, visit: visit));

        Assert.Equal(
            [
                "top:placed:0", "bottom:placed:0",
                "top:changed:0", "bottom:changed:0",
                "top:moving:3,2", "bottom:moving:3,2",
                "top:arrived:0", "bottom:arrived:0",
                "top:removed:0", "bottom:removed:0",
            ],
            actual: log);

        // Pin virtual/override dispatch on Structure and Teleport: Teleport.ArmyMoving overrides Structure.ArmyMoving.
        System.Reflection.MethodInfo structureMethod = typeof(Structure).GetMethod(nameof(IArmyPresenceObserver.ArmyMoving))!;
        System.Reflection.MethodInfo teleportMethod = typeof(Teleport).GetMethod(nameof(IArmyPresenceObserver.ArmyMoving))!;
        Assert.True(structureMethod.IsVirtual);
        Assert.Equal(typeof(Structure), structureMethod.DeclaringType);
        Assert.Equal(typeof(Teleport), teleportMethod.DeclaringType);
        Assert.Equal(structureMethod, teleportMethod.GetBaseDefinition());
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

    // M4 0x1132 pin: MapField.RestoreTerrain visits ImageLibraryTerrainMapObject overrides.
    [Fact]
    public void RestoreTerrainVisitsImageLibraryTerrainOverrides()
    {
        MapField field = new(null) { Holder = EngineFixture.Engine };
        SpyRestoreTerrain spy = new(priority: 200) { Holder = EngineFixture.Engine };
        PrioritizedImageLibraryTerrain plain = new(priority: 100) { Holder = EngineFixture.Engine };

        _ = field.AddHexSprite(plain, hexNumber: 0);
        _ = field.AddHexSprite(spy, hexNumber: 0);

        field.RestoreTerrain();

        Assert.Equal(1, spy.RestoreCalls);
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

    // M4 0x1151 pin: RetrieveStormDamageInfo folds StormDamage across fields and skips magic-shielded fields.
    [Fact]
    public void RetrieveStormDamageInfoFoldsStormDamageAcrossFieldsAndHonorsMagicShield()
    {
        (StrategicMap map, MapLevel level) = CreateStrategicMap();
        using StrategicMap ownedMap = map;
        using IDisposable scope = EngineFixture.UseMap(map);

        StubStormArmySprite centerArmy = new(
            priority: 200,
            part: new StormDamage(FriendlyValue: 10, EnemyValue: 20, FriendlyDamage: 3, EnemyDamage: 7))
        {
            Holder = EngineFixture.Engine,
        };
        StubStormArmySprite neighborArmy = new(
            priority: 200,
            part: new StormDamage(FriendlyValue: 5, EnemyValue: 30, FriendlyDamage: 2, EnemyDamage: 11))
        {
            Holder = EngineFixture.Engine,
        };
        StubStormArmySprite shieldedArmy = new(
            priority: 200,
            part: new StormDamage(FriendlyValue: 100, EnemyValue: 200, FriendlyDamage: 50, EnemyDamage: 60))
        {
            Holder = EngineFixture.Engine,
        };

        _ = level.GetField(2, 2).AddHexSprite(centerArmy, hexNumber: 0);
        _ = level.GetField(2, 1).AddHexSprite(neighborArmy, hexNumber: 0);
        MapField shieldedField = level.GetField(2, 3);
        _ = shieldedField.AddHexSprite(shieldedArmy, hexNumber: 0);
        _ = shieldedField.AddHexSprite(new MagicShieldSprite(priority: 100), hexNumber: 0);

        AbilityRules.RetrieveStormDamageInfo(
            PlayerId.Player1,
            storm: StormType.Fire,
            x: 2,
            y: 2,
            level: 0,
            innerRadius: 0,
            outerRadius: 1,
            info: out StormDamageInfo info,
            engine: EngineFixture.Engine);

        Assert.Equal(PlayerId.Player1, info.Player);
        Assert.Equal(15, info.FriendlyValue);
        Assert.Equal(50, info.EnemyValue);
        Assert.Equal(5, info.FriendlyDamage);
        Assert.Equal(18, info.EnemyDamage);
        Assert.Equal(1, centerArmy.StormDamageCalls);
        Assert.Equal(1, neighborArmy.StormDamageCalls);
        Assert.Equal(1, shieldedArmy.StormDamageCalls);

        // Pin StormDamage operator + directly as well.
        StormDamage sum = new StormDamage(FriendlyValue: 1, EnemyValue: 2, FriendlyDamage: 3, EnemyDamage: 4)
            + new StormDamage(FriendlyValue: 10, EnemyValue: 20, FriendlyDamage: 30, EnemyDamage: 40);
        Assert.Equal(new StormDamage(FriendlyValue: 11, EnemyValue: 22, FriendlyDamage: 33, EnemyDamage: 44), actual: sum);
    }
}
