using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Animations;
using Aow.Game.Host;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Hexes;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Xunit.Abstractions;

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
    // A battle that ends takes a few thousand frames. The cap stops a stalled battle.
    private const int FrameLimit = 200_000;

    private const string MapName = "Land of Merhal v1.2.hsm";

    private const int Underground = 1;

    // The bridge that was a wall in the owner's save.
    private static readonly MapCoordinate s_ownersBridge = new(80, 44, Underground);

    private static readonly MapCoordinate s_secondBridge = new(70, 29, Underground);

    // A bridge of the third direction, whose battle map is the third one.
    private static readonly MapCoordinate s_thirdBridge = new(19, 37, Underground);

    private readonly ITestOutputHelper _output;

    public FrozenBridge655Tests(PublishedMapInstallGuard guard, ITestOutputHelper output)
    {
        _ = guard;
        _output = output;
    }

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
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);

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
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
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
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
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

    // In the original no army can stand on the ice of an underground bridge, so the hex keeps its water.
    [InstalledManifestTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnArmyOnTheBridgeStaysWhenItFreezesAndThaws(bool emulatesOriginalBugs)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using PublishedMapSession session = new(MapName);
        session.Map.Activate();
        Assert.NotEqual(0, session.Map.Day);
        ArmyHexSprite army = PlaceArmy(session, ability: AbilityId.Walking, at: s_secondBridge);
        Troop unit = army.Army.Units[0];

        Freeze(session, frost: Frost.PathOfFrost, location: s_secondBridge);
        RequireBridge(session, location: s_secondBridge, isIce: !emulatesOriginalBugs, hasTimer: !emulatesOriginalBugs);
        Assert.Equal(!emulatesOriginalBugs, actual: IsIce(PictureTerrain(session, location: s_secondBridge)));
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
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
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

    // No army of the original stood on an underground bridge over ice, so no battle opened its three maps,
    // TCMaps/BrUIA000.HSM, BrUIB000.HSM and BrUIC000.HSM. The direction of the bridge names the map.
    [InstalledManifestTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(0)]
    public void ATacticalBattleOnAnUndergroundBridgeOverIceIsPlayedToItsEnd(int direction)
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using PublishedMapSession session = new(MapName);
        using BattleHost host = new(session, isTactical: true);
        (Unit[] attackers, Unit[] defenders) = StartBattle(session, direction: direction);

        TacticalBattle battle = Assert.IsType<TacticalBattle>(session.Map.Combat);
        CombatMap combatMap = Assert.IsType<CombatMap>(session.Map.CombatMap);
        TacticalBattleUnit[] units = [.. Enumerable.Range(0, count: battle.CombatData.GetCount()).Select(battle.CombatData.GetObjects).OfType<TacticalBattleUnit>()];
        Assert.Equal(attackers.Concat(defenders).Cast<Troop>().OrderBy(static unit => unit.UnitId), units.Select(static unit => unit.Troop).OrderBy(static unit => unit.UnitId));
        MapLevel level = combatMap.MapContainer.MapLevels[0];
        foreach (TacticalBattleUnit unit in units)
        {
            TacticalBattleUnitHexSprite sprite = unit.UnitHexSprite;
            MapField field = level.GetField(sprite.HexX, sprite.HexY);
            Assert.Same(sprite, field.FindOwnedHexSprite(typeof(TacticalBattleUnitHexSprite)));
            _output.WriteLine($"{unit.Side} at ({sprite.HexX}, {sprite.HexY}) on {field.Terrain}/{field.OverlayType}");
        }

        foreach (TacticalBattleUnit unit in units)
        {
            Assert.Contains(units, other => other.Side != unit.Side && Reaches(session, combatMap, unit: unit, target: other));
        }

        int frames = 0;
        for (; session.Map.CombatMap is not null && frames < FrameLimit; frames++)
        {
            session.Map.NewFrame();
        }

        session.Map.SynchronizeEnd();
        _output.WriteLine($"{battle.CombatResult} after {frames} frames");
        Assert.Null(session.Map.CombatMap);
        RequireOneSideLeft(attackers, defenders: defenders);
    }

    [InstalledManifestTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(0)]
    public void AFastBattleOnAnUndergroundBridgeOverIceEnds(int direction)
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using PublishedMapSession session = new(MapName);
        using BattleHost host = new(session, isTactical: false);
        (Unit[] attackers, Unit[] defenders) = StartBattle(session, direction: direction);
        session.Map.SynchronizeEnd();

        Assert.Null(session.Map.CombatMap);
        RequireOneSideLeft(attackers, defenders: defenders);
    }

    // Path of Frost freezes the bridge under the defenders, and the attackers come from a head of the bridge.
    private static (Unit[] Attackers, Unit[] Defenders) StartBattle(PublishedMapSession session, int direction)
    {
        StrategicMap map = session.Map;
        MapCoordinate location = direction switch
        {
            1 => s_ownersBridge,
            2 => s_secondBridge,
            _ => s_thirdBridge,
        };
        Assert.Equal(direction, BridgeAt(session, location: location).Direction);
        map.Players.GetPlayers(PlayerId.Player1)!.Status = PlayerStatus.Playing;
        map.Players.GetPlayers(PlayerId.Player2)!.Status = PlayerStatus.Playing;
        map.Players.SetDiplomaticRelation(PlayerId.Player1, otherPlayer: PlayerId.Player2, relation: DiplomaticRelation.War);
        ArmyHexSprite defending = PlaceArmy(session, ability: AbilityId.Walking, at: location, player: PlayerId.Player2, count: 2);
        Freeze(session, frost: Frost.PathOfFrost, location: location);
        RequireBridge(session, location: location, isIce: true, hasTimer: true);
        MapCoordinate head = Heads(session, location: location).Start;
        ArmyHexSprite attacking = PlaceArmy(session, ability: AbilityId.Walking, at: head, player: PlayerId.Player1, count: 4);
        Unit[] attackers = [.. attacking.Army.Units.Cast<Unit>()];
        Unit[] defenders = [.. defending.Army.Units.Cast<Unit>()];

        MovePath path = [];
        _ = path.AddMapCoordinate(location.X, location.Y, mapLevel: location.MapLevel);
        _ = path.AddMapCoordinate(head.X, head.Y, mapLevel: head.MapLevel);
        ArmyCombatMoveTokenEvent tokenEvent = new(null) { Holder = session.Engine };
        Assert.True(tokenEvent.Setup(attacking, selection: (1 << attackers.Length) - 1, path: path, mode: ArmyMoveModes.None));
        MemberNames.Field(typeof(ArmyCombatMoveTokenEvent), name: "_combatType")!.SetValue(tokenEvent, value: CombatType.Fast);
        // A played turn is synchronized. The combat log refuses an event on a map that is not.
        map.SynchronizeBegin();
        tokenEvent.ExecuteCombat();
        return (attackers, defenders);
    }

    // The path that the battle AI looks for, up to a hex beside the target.
    private static bool Reaches(PublishedMapSession session, CombatMap combatMap, TacticalBattleUnit unit, TacticalBattleUnit target)
    {
        for (int hexNumber = 1; hexNumber <= 6; hexNumber++)
        {
            int x = 0;
            int y = 0;
            HexGeometry.CenterHexNumberToHex(target.UnitHexSprite.HexX, target.UnitHexSprite.HexY, hexNumber: hexNumber, ref x, ref y);
            CombatMoveControlSettings settings = new(null!) { Holder = session.Engine, ArmyHexSprite = unit.UnitHexSprite, MoveFlags = CombatMoveModes.Move, Player = unit.GetPlayer(), MovePointsMax = 200 };
            settings.SetSourcePosition(unit.UnitHexSprite.HexX, unit.UnitHexSprite.HexY, 0);
            settings.SetDestinationPosition(x, y, 0);
            unit.Troop.CreateMovePointTable(out MovePointTable table);
            settings.MovePointTable = table;
            combatMap.MoveControl.ProcessMove(settings);
            if (settings.Path.Count > 0)
            {
                return true;
            }
        }

        return false;
    }

    private static void RequireOneSideLeft(Unit[] attackers, Unit[] defenders)
        => Assert.NotEqual(attackers.Any(IsInPlay), actual: defenders.Any(IsInPlay));

    private static bool IsInPlay(Unit unit) => !unit.IsDisposed && !unit.IsRetired && unit.GetHitPoints() > 0;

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
        => PlaceArmy(session, ability: ability, at: at, player: PlayerId.Player1, count: 1);

    private static ArmyHexSprite PlaceArmy(PublishedMapSession session, AbilityId ability, MapCoordinate at, PlayerId player, int count)
    {
        UnitResourceList resources = session.Engine.GamePack.UnitResources;
        for (int i = 0; i < resources.Count; i++)
        {
            if (resources.GetUnitResourceOrNull(i) is not { } resource)
            {
                continue;
            }

            Unit candidate = NewUnit();
            if (!candidate.GetAbilityEnabled(ability) || (ability == AbilityId.Walking && candidate.GetMoveTypes() != MoveTypes.Walking))
            {
                continue;
            }

            ArmyHexSprite army = new(null) { Holder = session.Engine };
            army.Army.SetPlayer(player);
            for (int unitIndex = 0; unitIndex < count; unitIndex++)
            {
                Unit unit = NewUnit();
                Assert.True(army.Army.AddUnit(unit));
                unit.SetMovePoints(unit.Moves);
            }

            Assert.True(session.Map.PlaceHex(army, at.X, at.Y, L: at.MapLevel));
            return army;

            Unit NewUnit()
            {
                Unit unit = new(null) { Holder = session.Engine, Player = player };
                unit.SetUnitResource(resource);
                return unit;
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

    // The hooks of the headless host. The viewer shows the battle, the turn banner ends at once and the battle
    // AI plays both sides.
    private sealed class BattleHost : IDisposable
    {
        private readonly HexSpriteMapViewer _viewer;
        private readonly bool _wasTactical = HeadlessHooks.Tactical;
        private readonly int _tacticalBattles = HeadlessHooks.TacticalBattles;
        private readonly int _tacticalSelections = HeadlessHooks.TacticalSelections;
        private readonly int _tacticalExecutions = HeadlessHooks.TacticalExecutions;
        private readonly bool _wasDrivingHumanSeats = HeadlessHooks.DriveHumanSeats;

        public BattleHost(PublishedMapSession session, bool isTactical)
        {
            StrategicMap map = session.Map;
            _viewer = new HexSpriteMapViewer(null) { HexSpriteMap = map, SceneWidth = 1_024, SceneHeight = 768 };
            HeadlessHooks.Tactical = isTactical;
            HeadlessHooks.TacticalBattles = 0;
            HeadlessHooks.TacticalSelections = 0;
            HeadlessHooks.TacticalExecutions = 0;
            HeadlessHooks.DriveHumanSeats = true;
            map.CombatMapCreated += (_, _) =>
            {
                CombatMap combatMap = map.CombatMap!;
                _viewer.HexSpriteMap = combatMap;
                combatMap.TurnChanged += (_, _) => combatMap.EndTurnPending = true;
            };
            map.CombatMapDestroyed += (_, _) => _viewer.HexSpriteMap = map;
            map.Activate();
        }

        public void Dispose()
        {
            _viewer.Dispose();
            HeadlessHooks.Tactical = _wasTactical;
            HeadlessHooks.TacticalBattles = _tacticalBattles;
            HeadlessHooks.TacticalSelections = _tacticalSelections;
            HeadlessHooks.TacticalExecutions = _tacticalExecutions;
            HeadlessHooks.DriveHumanSeats = _wasDrivingHumanSeats;
        }
    }
}
