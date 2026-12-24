using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Animations;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Hexes;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;

namespace Aow.Game.Tests;

/// <summary>
/// Bridges over ice (issue 655). An underground bridge that froze was a wall (deviations.md section 145),
/// and the ice under it had no timer after a load (section 146). The map is Land of Merhal, where the owner
/// found both. Its underground bridges stand over plain water.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class FrozenBridge655Tests : IClassFixture<PublishedMapInstallGuard>
{
    private const string MapName = "Land of Merhal v1.2.hsm";

    private const int Underground = 1;

    // The bridge that was a wall in the owner's save.
    private static readonly MapCoordinate s_ownersBridge = new(80, 44, Underground);

    private static readonly MapCoordinate s_secondBridge = new(70, 29, Underground);

    public FrozenBridge655Tests(PublishedMapInstallGuard guard) => _ = guard;

    public enum Frost
    {
        PathOfFrost,
        FreezeWater,
        IceStorm,
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UndergroundIceCostsWhatSurfaceIceCostsUnderARoadAndABridge(bool emulatesOriginalBugs)
    {
        using MovementTableState tables = new(emulatesOriginalBugs);

        for (int mask = 0; mask < MovementTables.MovePointTables.Length; mask++)
        {
            foreach (OverlayType overlay in new[] { OverlayType.Road, OverlayType.Bridge })
            {
                int surface = Cost(mask, terrain: TerrainType.Ice, overlay: overlay);
                int underground = Cost(mask, terrain: TerrainType.UndergroundIce, overlay: overlay);
                Assert.Equal(emulatesOriginalBugs ? -1 : surface, underground);
            }
        }

        Assert.Equal(3, Cost((int)MoveTypes.Walking, terrain: TerrainType.Ice, overlay: OverlayType.Bridge));
        Assert.Equal(4, Cost((int)MoveTypes.Flying, terrain: TerrainType.Ice, overlay: OverlayType.Bridge));
        Assert.Equal(4, Cost((int)MoveTypes.Walking, terrain: TerrainType.UndergroundIce, overlay: null));
    }

    [InstalledManifestTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnArmyCrossesAnUndergroundBridgeOverIce(bool emulatesOriginalBugs)
    {
        using MovementTableState tables = new(emulatesOriginalBugs);
        using PublishedMapSession session = new(MapName);
        session.Map.Activate();
        // The save of the owner: the ice stands under the bridge and has no timer.
        _ = session.Map.ChangeTerrain(null, s_ownersBridge.X, s_ownersBridge.Y, L: Underground, radius: 0, terrainType: TerrainType.UndergroundIce.ToOriginal());
        session.SaveAndReload();
        MapField bridge = FieldAt(session, location: s_ownersBridge);
        Assert.Equal((TerrainType.UndergroundIce, OverlayType.Bridge), (bridge.Terrain, bridge.OverlayType));
        (MapCoordinate start, MapCoordinate end) = Heads(session, location: s_ownersBridge);

        foreach ((AbilityId ability, int cost) in new[] { (AbilityId.Walking, 3), (AbilityId.Flying, 4), (AbilityId.Tunneling, 3) })
        {
            ArmyHexSprite army = PlaceArmy(session, ability: ability, at: start);
            MovePath path = PathOf(session, army: army, destination: end);
            bool crosses = path.Count == 3 && path[1].Location == s_ownersBridge;
            Assert.Equal(!emulatesOriginalBugs, actual: crosses);
            Assert.Equal(!emulatesOriginalBugs, actual: PathOf(session, army: army, destination: s_ownersBridge).Count == 2);
            Assert.Equal(!emulatesOriginalBugs, actual: army.Army.ValidTerrain(bridge.TerrainNumber, overlayType: bridge.OverlayType.ToOriginal()));
            if (crosses)
            {
                Assert.Equal(cost, path[1].MoveCost);
            }

            session.Map.Remove(army);
            army.Dispose();
        }
    }

    // One session freezes a bridge in each of the three ways and lets it thaw. It then freezes three more,
    // saves, loads and lets those thaw.
    [InstalledManifestTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABridgeThatFreezesThawsLikeEveryOtherHex(bool emulatesOriginalBugs)
    {
        using MovementTableState tables = new(emulatesOriginalBugs);
        using PublishedMapSession session = new(MapName);
        session.Map.Activate();
        Dictionary<Frost, MapCoordinate> firstBridges = Bridges(session, skip: 0);
        Dictionary<Frost, MapCoordinate> secondBridges = Bridges(session, skip: 1);

        foreach ((Frost frost, MapCoordinate location) in firstBridges)
        {
            Freeze(session, frost: frost, location: location);
            // The original freezes the picture of the bridge only. The field keeps its water.
            RequireBridge(session, location: location, isIce: !emulatesOriginalBugs, hasTimer: !emulatesOriginalBugs);
            Assert.True(IsIce(PictureTerrain(session, location: location)));
        }

        PassTurns(session);
        foreach (MapCoordinate location in firstBridges.Values)
        {
            RequireBridge(session, location: location, isIce: false, hasTimer: false);
        }

        foreach ((Frost frost, MapCoordinate location) in secondBridges)
        {
            Freeze(session, frost: frost, location: location);
        }

        session.SaveAndReload();
        foreach (MapCoordinate location in secondBridges.Values)
        {
            // The load of the original takes the terrain from the picture, and nothing melts that ice.
            RequireBridge(session, location: location, isIce: true, hasTimer: !emulatesOriginalBugs);
        }

        PassTurns(session);
        foreach (MapCoordinate location in secondBridges.Values)
        {
            RequireBridge(session, location: location, isIce: emulatesOriginalBugs, hasTimer: false);
        }

        session.SaveAndReload();
        foreach (MapCoordinate location in firstBridges.Values.Concat(secondBridges.Values.Where(_ => !emulatesOriginalBugs)))
        {
            RequireBridge(session, location: location, isIce: emulatesOriginalBugs, hasTimer: false);
        }
    }

    [InstalledManifestFact]
    public void AnArmyOnTheBridgeStaysWhenItFreezesAndThaws()
    {
        using MovementTableState tables = new(emulatesOriginalBugs: false);
        using PublishedMapSession session = new(MapName);
        session.Map.Activate();
        Assert.NotEqual(0, session.Map.Day);
        ArmyHexSprite army = PlaceArmy(session, ability: AbilityId.Walking, at: s_secondBridge);
        Troop unit = army.Army.Units[0];

        Freeze(session, frost: Frost.PathOfFrost, location: s_secondBridge);
        RequireBridge(session, location: s_secondBridge, isIce: true, hasTimer: true);
        RequireArmy();

        PassTurns(session);
        RequireBridge(session, location: s_secondBridge, isIce: false, hasTimer: false);
        RequireArmy();

        void RequireArmy()
        {
            Assert.Same(army, FieldAt(session, location: s_secondBridge).GetArmyHexSprite());
            Assert.Same(unit, Assert.Single(army.Army.Units));
            Assert.Equal(s_secondBridge, army.Army.Location);
        }
    }

    // A fire storm turns surface ice to water. The original leaves the ice under a bridge.
    [InstalledManifestTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFireStormMeltsTheIceUnderASurfaceBridge(bool emulatesOriginalBugs)
    {
        using MovementTableState tables = new(emulatesOriginalBugs);
        using PublishedMapSession session = new(MapName);
        session.Map.Activate();
        MapCoordinate location = Bridges(session, skip: 0)[Frost.IceStorm];
        Freeze(session, frost: Frost.IceStorm, location: location);
        session.SaveAndReload();
        RequireBridge(session, location: location, isIce: true, hasTimer: !emulatesOriginalBugs);

        FireStorm storm = new(null) { Holder = session.Engine };
        _ = session.Map.ChangeTerrain(storm, location.X, location.Y, L: location.MapLevel, radius: 0, changeTerrainProc: storm.ChangeStormTerrain, terrainChangedProc: null);
        storm.Dispose();

        RequireBridge(session, location: location, isIce: emulatesOriginalBugs, hasTimer: false);
    }

    private static int Cost(int mask, TerrainType terrain, OverlayType? overlay)
        => MovementTables.Cost(mask, terrain: terrain.ToOriginal(), overlay: overlay.ToOriginal());

    private static bool IsIce(TerrainType? terrain) => terrain is TerrainType.Ice or TerrainType.UndergroundIce;

    private static MapField FieldAt(PublishedMapSession session, MapCoordinate location)
        => session.Map.MapContainer.GetField(location.X, location.Y, level: location.MapLevel);

    private static HexBridge BridgeAt(PublishedMapSession session, MapCoordinate location)
        => Assert.IsType<HexBridge>(FieldAt(session, location: location).FindOwnedHexSprite(typeof(HexBridge)));

    // The terrain of the resource that draws the bridge.
    private static TerrainType? PictureTerrain(PublishedMapSession session, MapCoordinate location)
        => ((MapObject)BridgeAt(session, location: location)).Resource.TerrainList.Terrain[0].Value;

    // The field, the bridge and the hexagon under it agree on the ice.
    private static void RequireBridge(PublishedMapSession session, MapCoordinate location, bool isIce, bool hasTimer)
    {
        MapField field = FieldAt(session, location: location);
        Assert.Equal(OverlayType.Bridge, field.OverlayType);
        Assert.Equal(isIce, actual: IsIce(field.Terrain));
        Assert.Equal(hasTimer, actual: field.FindOwnedHexSprite<FrozenWaterHexSprite>() is not null);
        if (!GateSwitches.EmulateOriginalBugs)
        {
            Assert.Equal(field.Terrain, PictureTerrain(session, location: location));
            Assert.Equal(field.Terrain, field.FindOwnedHexSprite<AbstractHexagon>(typeof(AbstractHexagon))!.GetTerrain(0).Value);
        }
    }

    // The bridges for the three ways: two underground ones and one on the surface, where an ice storm strikes.
    private static Dictionary<Frost, MapCoordinate> Bridges(PublishedMapSession session, int skip)
    {
        MapCoordinate[] underground = [s_ownersBridge, s_secondBridge, .. BridgesOver(session, terrain: TerrainType.UndergroundWater, level: Underground).Where(location => location != s_ownersBridge && location != s_secondBridge)];
        MapCoordinate surface = BridgesOver(session, terrain: TerrainType.Water, level: 0).Skip(skip).First();
        return new()
        {
            [Frost.PathOfFrost] = underground[skip * 2],
            [Frost.FreezeWater] = underground[(skip * 2) + 1],
            [Frost.IceStorm] = surface,
        };
    }

    // The bridges of a level that stand clear of each other and of every army.
    private static List<MapCoordinate> BridgesOver(PublishedMapSession session, TerrainType terrain, int level)
    {
        MapContainer container = session.Map.MapContainer;
        List<MapCoordinate> locations = [];
        for (int y = 2; y < container.Height - 2; y++)
        {
            for (int x = 2; x < container.Width - 2; x++)
            {
                MapField field = container.GetField(x, y, level: level);
                if (field.Terrain == terrain
                    && field.FindOwnedHexSprite(typeof(HexBridge)) is not null
                    && field.GetArmyHexSprite() is null
                    && locations.TrueForAll(other => Math.Abs(other.X - x) > 4 || Math.Abs(other.Y - y) > 4))
                {
                    locations.Add(field.Location);
                }
            }
        }

        return locations;
    }

    private static void Freeze(PublishedMapSession session, Frost frost, MapCoordinate location)
    {
        (ChangeTerrainProc change, TerrainChangedProc changed) = frost switch
        {
            Frost.PathOfFrost => PathOfFrost(session),
            Frost.FreezeWater => FreezeWater(session),
            Frost.IceStorm => IceStorm(session),
            _ => throw new ArgumentOutOfRangeException(nameof(frost), actualValue: frost, message: "The frost is one of the three."),
        };
        Assert.NotEqual(0, session.Map.ChangeTerrain(null, location.X, location.Y, L: location.MapLevel, radius: 1, changeTerrainProc: change, terrainChangedProc: changed));
    }

    private static (ChangeTerrainProc Change, TerrainChangedProc Changed) PathOfFrost(PublishedMapSession session)
    {
        Unit unit = new(null) { Holder = session.Engine, Player = PlayerId.Player1 };
        return (unit.PathOfFrostTerrainChange, unit.PathOfFrostTerrainChanged);
    }

    private static (ChangeTerrainProc Change, TerrainChangedProc Changed) FreezeWater(PublishedMapSession session)
    {
        FreezeWaterTokenEvent tokenEvent = new(null) { Holder = session.Engine };
        return (tokenEvent.ChangeTerrain, tokenEvent.TerrainChanged);
    }

    private static (ChangeTerrainProc Change, TerrainChangedProc Changed) IceStorm(PublishedMapSession session)
    {
        IceStorm storm = new(null) { Holder = session.Engine };
        return (storm.ChangeStormTerrain, storm.StormTerrainChanged);
    }

    // Every timer runs down at the turn starts of its caster.
    private static void PassTurns(PublishedMapSession session)
    {
        for (int turn = 0; turn < 5; turn++)
        {
            foreach (FrozenWaterHexSprite ice in Timers(session))
            {
                ice.StartTurnAfterChildren(ice.CasterPlayer);
            }
        }

        Assert.Empty(Timers(session));
    }

    private static List<FrozenWaterHexSprite> Timers(PublishedMapSession session)
    {
        MapContainer container = session.Map.MapContainer;
        List<FrozenWaterHexSprite> timers = [];
        for (int level = 0; level < container.LevelCount; level++)
        {
            for (int y = 0; y < container.Height; y++)
            {
                for (int x = 0; x < container.Width; x++)
                {
                    if (container.GetField(x, y, level: level).FindOwnedHexSprite<FrozenWaterHexSprite>() is { } timer)
                    {
                        timers.Add(timer);
                    }
                }
            }
        }

        return timers;
    }

    // The two land hexes that the bridge joins.
    private static (MapCoordinate Start, MapCoordinate End) Heads(PublishedMapSession session, MapCoordinate location)
    {
        int direction = BridgeAt(session, location: location).Direction;
        return (Neighbor(location, hexNumber: direction + 1), Neighbor(location, hexNumber: direction + 4));
    }

    private static MapCoordinate Neighbor(MapCoordinate location, int hexNumber)
    {
        int x = 0;
        int y = 0;
        HexGeometry.CenterHexNumberToHex(location.X, location.Y, hexNumber: hexNumber, ref x, ref y);
        return new MapCoordinate((sbyte)x, (sbyte)y, location.MapLevel);
    }

    private static ArmyHexSprite PlaceArmy(PublishedMapSession session, AbilityId ability, MapCoordinate at)
    {
        UnitResourceList resources = session.Engine.GamePack.UnitResources;
        for (int i = 0; i < resources.Count; i++)
        {
            if (resources.GetUnitResourceOrNull(i) is not { } resource)
            {
                continue;
            }

            Unit unit = new(null) { Holder = session.Engine, Player = PlayerId.Player1 };
            unit.SetUnitResource(resource);
            MoveTypes moves = unit.GetMoveTypes();
            if (unit.GetAbilityEnabled(ability) && (ability != AbilityId.Walking || moves == MoveTypes.Walking))
            {
                ArmyHexSprite army = new(null) { Holder = session.Engine };
                army.Army.Player = PlayerId.Player1;
                Assert.True(army.Army.AddUnit(unit));
                Assert.True(session.Map.PlaceHex(army, at.X, at.Y, L: at.MapLevel));
                unit.SetMovePoints(unit.Moves);
                return army;
            }
        }

        throw new InvalidOperationException($"No unit has {ability}.");
    }

    private static MovePath PathOf(PublishedMapSession session, ArmyHexSprite army, MapCoordinate destination)
    {
        MoveControlSettings settings = new(null) { Holder = army };
        settings.SetSourcePosition(army.HexX, army.HexY, army.HexLevel);
        settings.Player = army.Army.Player;
        settings.ArmyHexSprite = army;
        settings.Selection = 1;
        settings.SetDestinationPosition(destination.X, destination.Y, destination.MapLevel);
        settings.MovePointTable = army.Army.CreateMovePointTable(selection: 1);
        session.Map.MoveControl.ProcessMove(settings);
        return settings.Path;
    }

    // An engine builds the movement tables under the switch of its start. The tables of the port come back
    // after the test.
    private sealed class MovementTableState : IDisposable
    {
        private readonly EmulatedOriginalBugs _emulation;

        public MovementTableState(bool emulatesOriginalBugs)
        {
            _emulation = new EmulatedOriginalBugs(emulatesOriginalBugs);
            GameEngine.InitializeMovePoints();
        }

        public void Dispose()
        {
            _emulation.Dispose();
            GameEngine.InitializeMovePoints();
        }
    }
}
