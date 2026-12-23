using System.Runtime.ExceptionServices;
using Aow.Engine.Nodes;
using Aow.Game.AI.Groups;
using Aow.Game.Audio;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Hexes;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Game.World.Terrain;
using Aow.Rtl;

namespace Aow.Game.Tests;

/// <summary>
/// The bugs of the original that issues 521 and 519 fix (deviations.md sections 119 to 129). A fix that
/// changes a computed result is pinned with the emulation switch on and off.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class OriginalBugs521Tests
{
    // Every map of the original has a border six hexes wide, so no piece stands beside its edge. These maps
    // are grass up to the edge.
    private sealed class GrassMap : IDisposable
    {
        private readonly IDisposable _mapScope;
        private readonly SoundSystem? _sound = AudioHost.SoundSystem;

        public GrassMap(int width, int height, int levels = 1)
        {
            AudioHost.SoundSystem = null;
            Map = new StrategicMap(null, holder: EngineFixture.Engine);
            _mapScope = EngineFixture.UseMap(Map);
            Map.SynchronizeBegin();
            Map.DefendersSeed = 1;
            Container = new MapContainer(null) { Holder = EngineFixture.Engine, Map = Map };
            for (int index = 0; index < levels; index++)
            {
                MapLevel level = new(Container) { HexLevel = index };
                level.CreateMapFieldList(width, height);
                IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);
                for (int x = 0; x < width; x++)
                {
                    for (int y = 0; y < height; y++)
                    {
                        level.GetField(x, y).SetTerrain(TerrainType.Grass);
                    }
                }
            }

            Container.Width = width;
            Container.Height = height;
            Container.LevelCount = levels;
            Map.MapContainer = Container;
        }

        public StrategicMap Map { get; }

        public MapContainer Container { get; }

        public MapField Field(int x, int y, int level = 0) => Container.GetField(x, y, level: level);

        public void Dispose()
        {
            _mapScope.Dispose();
            AudioHost.SoundSystem = _sound;
        }
    }

    private sealed class MovesOverAnything(CustomNode? owner) : Troop(owner)
    {
        public override int Moves => 40;

        public override int GetMovePoints() => 40;

        public override int GetHitPoints() => 10;

        public override int GetHits() => 10;

        public override int UnitGraphicsResourceIndex => 0;

        public override MoveTypes GetMoveTypes() => MoveTypes.Walking;

        public override int GetAbilityLevel(AbilityId abilityId) => 0;

        public override int GetUnitMoraleValue(PlayerId? player, int independentRelation) => 0;
    }

    private sealed class PaidEnchantment(int upkeep) : GlobalEnchantment(null)
    {
        public override int GetUpkeep() => upkeep;

        public override string GetName() => $"Upkeep {upkeep}";
    }

    // A walk that never ends fails the test after the bound. Its thread is a background thread, so it does
    // not hold the process.
    private static void EndsWithinBound(Action action)
    {
        ExceptionDispatchInfo? failure = null;
        Thread thread = new(() =>
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                failure = ExceptionDispatchInfo.Capture(exception);
            }
        })
        { IsBackground = true };
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)), userMessage: "The call did not end.");
        failure?.Throw();
    }

    private static T PlaceTerrain<T>(T terrain, MapField field) where T : ImageLibraryTerrainMapObject
    {
        ImageLibraryTerrainMapObjectResource resource = new(null) { Holder = EngineFixture.Engine };
        resource.TerrainList.SetTerrain(0, value: 1);
        IEngineAttachment.WalkAttachToEngine(resource, engine: EngineFixture.Engine);
        terrain.SetResource(resource);
        terrain.SetOwner(field);
        _ = field.AddHexSprite(terrain, hexNumber: 0);
        return terrain;
    }

    // A piece is valid on a terrain that its resource has an image for.
    private static ImageSequenceList AnImageForEveryTerrain()
    {
        ImageSequenceList sequences = new(null, imageLibrary: null) { Count = 60 };
        for (int index = 0; index < sequences.Count; index++)
        {
            sequences[index] = new ImageSequence(sequences);
        }

        return sequences;
    }

    private static Cave PlaceCave(MapField field, CaveEntrance entrance)
    {
        Cave cave = new(null!) { Holder = EngineFixture.Engine };
        typeof(Cave).GetProperty(nameof(Cave.Entrance))!.SetValue(cave, value: entrance);
        cave.SetOwnerWithoutNotify(field);
        return cave;
    }

    [Fact]
    public void ABridgeOnTheEdgeOfTheMapConnectsAndDisconnects()
    {
        using GrassMap map = new(width: 3, height: 3);
        map.Field(1, 0).SetTerrain(TerrainType.Water);
        HexBridge bridge = new(null!) { Holder = EngineFixture.Engine };
        bridge.SetOwnerWithoutNotify(map.Field(0, 1));
        MapField[] neighbours = [map.Field(0, 0), map.Field(1, 0), map.Field(1, 1), map.Field(0, 2)];

        EndsWithinBound(bridge.Connect);
        bridge.UpdateTransitions();

        // The bridge leads north to south. The water is on its open side, and the west is off the map.
        Assert.Equal(0, bridge.Direction);
        Assert.Equal<byte>([2], (List<byte>)MemberNames.Field(typeof(HexBridge), name: "_sideB")!.GetValue(bridge)!);
        Assert.Empty((List<byte>)MemberNames.Field(typeof(HexBridge), name: "_sideA")!.GetValue(bridge)!);
        Assert.All(neighbours, field => Assert.Same(bridge, field.FindHexSprite(typeof(HexBridge))));

        EndsWithinBound(bridge.Disconnect);

        Assert.All(neighbours, field => Assert.Null(field.FindHexSprite(typeof(HexBridge))));
    }

    [Theory]
    [InlineData(CaveEntrance.Up, 0)]
    [InlineData(CaveEntrance.Down, 1)]
    [InlineData(CaveEntrance.Idle, 0)]
    public void ACaveThatLeadsNowhereIsNoWayAndNoError(CaveEntrance entrance, int level)
    {
        using GrassMap map = new(width: 3, height: 3, levels: 2);
        MapField field = map.Field(1, 1, level: level);
        Cave cave = PlaceCave(field, entrance);
        using MoveControl control = new(map.Map);
        MapCoordinate destination = new(2, 2, 1);
        control.Destination = destination;

        cave.MoveExclusive(new HexSpriteSenderInfo { Sender = control, MapField = field, HexNumber = 0 });
        Assert.Equal(destination, control.Destination);

        ArmyHexSprite sprite = new(null) { Holder = EngineFixture.Engine };
        sprite.SetOwnerWithoutNotify(field);
        Army army = sprite.Army;
        Assert.True(army.AddUnit(new MovesOverAnything(null) { Holder = EngineFixture.Engine }));
        Assert.Equal(0, cave.CanEnterSelection(army.Units));
        Assert.Equal(-1, cave.EnterMovePoints(army, selection: 1));
        cave.ArmyPlaced(sprite);
    }

    [Theory]
    [InlineData(CaveEntrance.Up, 0, true, true)]
    [InlineData(CaveEntrance.Up, 0, false, false)]
    [InlineData(CaveEntrance.Up, 1, false, true)]
    [InlineData(CaveEntrance.Down, 0, false, true)]
    [InlineData(CaveEntrance.Down, 1, false, false)]
    public void ACaveNeedsALevelToLeadTo(CaveEntrance entrance, int level, bool emulatesOriginalBugs, bool canPlace)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using GrassMap map = new(width: 3, height: 3, levels: 2);
        Cave.Resource resource = new(null) { Holder = EngineFixture.Engine, ImageSequenceList = AnImageForEveryTerrain() };
        resource.TerrainList.SetTerrain(0, value: 1);
        Cave cave = PlaceCave(map.Field(1, 1), entrance);
        cave.SetResourceWithoutOverrides(resource);

        Assert.Equal(canPlace, actual: cave.CanPlace(map.Container, 1, 1, hexLevel: level));
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, true)]
    public void OnlyAHeroWhoCastsHasACastingToCancel(bool isCasting, bool emulatesOriginalBugs, bool queues)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using GrassMap map = new(width: 1, height: 1);
        LocalPlayerCommunicationControl communication = new(EngineFixture.Engine);
        communication.Setup(map.Map.Players.Count);
        for (int player = 0; player < map.Map.Players.Count; player++)
        {
            communication.SetConnectionMode(mode: ConnectionMode.Global, index: PlayerId.FromInt32(player));
        }

        _ = map.Map.PlayerCommunicator.ActivatePlayerCommunicationControl(communication);
        communication.Release();
        map.Map.TokenManager!.Initialize(map.Map.PlayerCommunicator);
        map.Map.CurrentPlayer = PlayerId.Player1;
        Hero hero = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        typeof(Hero).GetProperty(nameof(Hero.CastingSpellId))!.SetValue(hero, value: isCasting ? SpellId.Flood : null);
        Assert.False(map.Map.Players.GetPlayers(PlayerId.Player1)!.GetBusy());

        Assert.Equal(queues, actual: hero.CancelCasting());
        Assert.Equal(queues ? 1 : 0, map.Map.TokenManager!.GetTokenControl(PlayerId.Player1)!.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AManaDeficitLeavesTheEnchantmentsOfOthersAlone(bool emulatesOriginalBugs)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using GrassMap map = new(width: 1, height: 1);
        PaidEnchantment other = Activate(new PaidEnchantment(upkeep: 5), player: PlayerId.Player2);

        map.Map.GlobalMagicControl.OutOfMana(PlayerId.Player1, mana: 20);

        Assert.Equal(!emulatesOriginalBugs, actual: other.EnchantmentStatus.Contains(GlobalEnchantmentStatuses.Activated));
    }

    [Fact]
    public void AManaDeficitTakesTheOwnCheapestEnchantmentsUntilItIsCovered()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using GrassMap map = new(width: 1, height: 1);
        PaidEnchantment dear = Activate(new PaidEnchantment(upkeep: 10), player: PlayerId.Player1);
        PaidEnchantment cheapest = Activate(new PaidEnchantment(upkeep: 4), player: PlayerId.Player1);
        PaidEnchantment middle = Activate(new PaidEnchantment(upkeep: 7), player: PlayerId.Player1);
        PaidEnchantment other = Activate(new PaidEnchantment(upkeep: 1), player: PlayerId.Player2);

        map.Map.GlobalMagicControl.OutOfMana(PlayerId.Player1, mana: 9);

        Assert.False(cheapest.EnchantmentStatus.Contains(GlobalEnchantmentStatuses.Activated));
        Assert.False(middle.EnchantmentStatus.Contains(GlobalEnchantmentStatuses.Activated));
        Assert.True(dear.EnchantmentStatus.Contains(GlobalEnchantmentStatuses.Activated));
        Assert.True(other.EnchantmentStatus.Contains(GlobalEnchantmentStatuses.Activated));
    }

    // A flood that ends stays in the list without upkeep until its water has gone. The original picks it
    // again and again. Both switch states come to an end (deviations.md section 123).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AManaDeficitThatEndsAFloodComesToAnEnd(bool emulatesOriginalBugs)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using GrassMap map = new(width: 3, height: 3);
        FloodEnchantment flood = new(null, holder: EngineFixture.Engine) { EnchantmentManaUpkeep = 10 };
        Assert.True(flood.Activate(PlayerId.Player1));

        EndsWithinBound(() => map.Map.GlobalMagicControl.OutOfMana(PlayerId.Player1, mana: 25));

        Assert.True(flood.Removed);
        Assert.Equal(1, map.Map.GlobalMagicControl.Enchantments.Count);
    }

    // A leader in column 0 is on the map. The original centers the view only when X is above 0.
    [Theory]
    [InlineData(0, false, true)]
    [InlineData(0, true, false)]
    [InlineData(1, false, true)]
    [InlineData(1, true, true)]
    public void ALeaderInColumnZeroCentersTheView(int column, bool emulatesOriginalBugs, bool centers)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using GrassMap map = new(width: 3, height: 3);
        using Army army = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        Leader leader = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        leader.SetOwner(army);
        army.Location = new MapCoordinate((sbyte)column, 1, 0);
        army.Status |= ArmyStatuses.Activated;
        map.Map.Players.GetPlayers(PlayerId.Player1).Leader = leader;
        int centered = 0;
        map.Map.SetCenterViewHandler((_, _, _) => centered += 1);

        map.Map.CenterOnLeader(PlayerId.Player1, select: false, animate: false);

        Assert.Equal(centers ? 1 : 0, centered);
    }

    private static T Activate<T>(T enchantment, PlayerId player) where T : GlobalEnchantment
    {
        enchantment.Holder = EngineFixture.Engine;
        Assert.True(enchantment.Activate(player));
        return enchantment;
    }

    // Only the row 0 hex north of the fire can burn. It takes fire in 80 of 1,000 turns, so 500 turns miss
    // it with a chance below 1e-18, and the seed of the map fixes the sequence.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFireSpreadsIntoRowZero(bool emulatesOriginalBugs)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using ImageLibraryManager images = new(null);
        using IDisposable packScope = EngineFixture.UsePack(EngineFixture.CreateGamePack(images));
        using GrassMap map = new(width: 3, height: 3);
        for (int x = 0; x < 3; x++)
        {
            for (int y = 0; y < 3; y++)
            {
                map.Field(x, y).SetTerrain(TerrainType.Border);
            }
        }

        map.Field(1, 1).SetTerrain(TerrainType.Grass);
        MapField north = map.Field(1, 0);
        north.SetTerrain(TerrainType.Desert);
        north.OverlayType = OverlayType.DenseVegetation;
        Fire.Resource resource = new(null!) { Holder = EngineFixture.Engine, ImageSequenceList = AnImageForEveryTerrain() };
        typeof(Fire.Resource).GetProperty(nameof(Fire.Resource.FireType))!.SetValue(resource, value: FireType.Large);
        resource.TerrainList.SetTerrain(0, value: 1);
        IEngineAttachment.WalkAttachToEngine(resource, engine: EngineFixture.Engine);
        Fire fire = PlaceTerrain(new Fire(null!) { Holder = EngineFixture.Engine }, field: map.Field(1, 1));
        fire.Age = 1;
        // Without a day count the fire burns until something ends it.
        fire.TurnsLeft = 0;

        for (int turn = 0; turn < 500 && north.FindOwnedChild(Fire.ClassId) is null; turn++)
        {
            fire.NewTurnDone();
        }

        Assert.Equal(!emulatesOriginalBugs, actual: north.FindOwnedChild(Fire.ClassId) is not null);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AGroundEffectOfTheIndependentsEndsEarlyToo(bool emulatesOriginalBugs)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using GrassMap map = new(width: 3, height: 1);
        HolyGround holyGround = PlaceTerrain(
            new HolyGround(null) { Holder = EngineFixture.Engine, Player = PlayerId.Independent, Duration = 3, OriginalOverlay = -1 },
            field: map.Field(0, 0));
        UnholyGround unholyGround = PlaceTerrain(
            new UnholyGround(null) { Holder = EngineFixture.Engine, Player = PlayerId.Independent, Duration = 3, OriginalOverlay = -1 },
            field: map.Field(1, 0));
        PoisonPlant poisonPlant = PlaceTerrain(
            new PoisonPlant(null) { Holder = EngineFixture.Engine, CasterPlayer = PlayerId.Independent, DaysRemaining = 2, OriginalOverlay = -1 },
            field: map.Field(2, 0));

        for (int x = 0; x < 3; x++)
        {
            map.Field(x, 0).RestoreTerrain();
        }

        ImageLibraryTerrainMapObject[] effects = [holyGround, unholyGround, poisonPlant];
        Assert.All(effects, effect => Assert.Equal(emulatesOriginalBugs, actual: effect.Owner is not null));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AMoveStartsInARowPastTheMapWidth(bool emulatesOriginalBugs)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using GrassMap map = new(width: 3, height: 6);
        using MoveControl control = new(map.Map);
        MoveControlSettings settings = new(null) { Holder = EngineFixture.Engine, MovePointsMax = 10 };
        MapCoordinate start = new(1, 4, 0);
        settings.SetSourcePosition(start);
        settings.SetDestinationPosition(start);
        Assert.True(control.Activate(settings));

        if (emulatesOriginalBugs)
        {
            _ = Assert.Throws<AssertionFailedException>(() => control.SetupMove());
        }
        else
        {
            Assert.True(control.SetupMove());
            Assert.Equal(0, settings.GetMovePoints(start.X, start.Y, start.MapLevel));
        }
    }

    [Theory]
    [InlineData(true, 4)]
    [InlineData(false, 2)]
    public void ATerrainChangeAtTheRightEdgeReportsItsHexes(bool emulatesOriginalBugs, int left)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using GrassMap map = new(width: 4, height: 4);
        List<Rect> changes = [];
        map.Map.TerrainChanged += (_, e) => changes.Add(e.Info.Rectangle);

        Assert.Equal(5, map.Map.ChangeTerrain(null, 3, 1, L: 0, radius: 1, terrainType: TerrainType.Desert.ToOriginal()));
        _ = map.Map.ChangeTerrain(
            null, 3, 1, L: 0, radius: 1,
            changeTerrainProc: static (_, ref terrain, in _) => terrain = TerrainType.Grass.ToOriginal(),
            terrainChangedProc: null);
        map.Map.ClearTerrain(3, 1, L: 0, radius: 1, terrainType: -1);

        Assert.Equal(3, changes.Count);
        Assert.All(changes, change => Assert.Equal((left, 0, emulatesOriginalBugs ? 5 : 4, 3), (change.Left, change.Top, change.Right, change.Bottom)));
    }

    [Fact]
    public void TheDefendersOfACornerAreSoughtOnTheMapOnly()
    {
        using GrassMap map = new(width: 3, height: 3);
        PassiveAIGroup group = new(null!) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        _ = group.AddChild(new MovesOverAnything(null) { Holder = EngineFixture.Engine });
        using GroupDefenseSelector selector = new(group);

        Assert.True(selector.Execute(group, 0, 0, mapLevel: 0, units: null));
        Assert.Equal(0, selector.Defenders.Count);
    }

    [Fact]
    public void AWidePieceOverTheEdgeSortsAndChangesTheFieldsOnTheMapOnly()
    {
        using GrassMap map = new(width: 3, height: 3);
        MultiHexMapObjectResource resource = new(null) { Holder = EngineFixture.Engine };
        for (int hexNumber = 0; hexNumber <= 6; hexNumber++)
        {
            resource.TerrainList.SetTerrain(hexNumber, value: TerrainType.Desert.ToOriginal());
        }

        IEngineAttachment.WalkAttachToEngine(resource, engine: EngineFixture.Engine);
        MultiHexMapObject piece = new(null) { Holder = EngineFixture.Engine };
        piece.SetResourceWithoutOverrides(resource);
        piece.SetOwnerWithoutNotify(map.Field(0, 0));
        piece.Connect();

        piece.SortMapFields();
        piece.OverrideTerrain();

        Assert.Equal(TerrainType.Desert, map.Field(0, 0).Terrain);
        Assert.Equal(TerrainType.Desert, map.Field(0, 1).Terrain);
        Assert.Equal(TerrainType.Grass, map.Field(2, 0).Terrain);
    }
}
