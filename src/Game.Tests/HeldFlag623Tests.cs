using Aow.Engine.Nodes;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using NetworkWorld = Aow.Game.Tests.NetworkTroopHoldTests.NetworkWorld;

namespace Aow.Game.Tests;

// Issue 623 (docs/specs/deviations.md sections 270 to 274). A step sets a flag or takes a value away, and the step
// after it throws. The flag is clear and the value is back, and the next use works.
[Collection("Engine")]
[EngineState]
public sealed class HeldFlag623Tests
{
    private const string Failure = "The step in between failed.";

    [Theory]
    [InlineData(SpriteStep.Change)]
    [InlineData(SpriteStep.Neighbour)]
    [InlineData(SpriteStep.Changed)]
    public void ATerrainChangeThatFailsLeavesItsFieldOpen(SpriteStep failingStep)
    {
        using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1);
        MapField field = world.Field(2, 2);
        ProbeSprite sprite = Place(field, failingStep: failingStep == SpriteStep.Neighbour ? null : failingStep);
        // The neighbour step runs on the field beside the changed one.
        ProbeSprite neighbour = Place(world.Field(2, 1), failingStep: failingStep == SpriteStep.Neighbour ? failingStep : null);

        Assert.Equal(Failure, Assert.Throws<InvalidOperationException>(() => ChangeTerrain(world.Map, terrain: TerrainType.Desert)).Message);

        Assert.False(field.Status.Contains(MapFieldStatuses.TerrainLocked));
        sprite.FailingStep = null;
        neighbour.FailingStep = null;
        sprite.ChangeCount = 0;
        Assert.True(field.CanChangeTerrain(null));
        Assert.Equal(1, ChangeTerrain(world.Map, terrain: TerrainType.Steppe));
        Assert.Equal(1, sprite.ChangeCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATerrainQuestionThatFailsGivesTheFieldsTheirTerrainBack(bool hasCallback)
    {
        using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1);
        MapField field = world.Field(2, 2);
        _ = Place(world.Field(2, 1), failingStep: SpriteStep.Question);

        _ = Assert.Throws<InvalidOperationException>(() => hasCallback
            ? world.Map.ChangeTerrain(mapObject: null, X: 2, Y: 2, L: 0, radius: 1, changeTerrainProc: ToDesert, terrainChangedProc: null)
            : world.Map.ChangeTerrain(mapObject: null, X: 2, Y: 2, L: 0, radius: 1, terrainType: TerrainType.Desert.ToOriginal()));

        Assert.Equal(TerrainType.Grass.ToOriginal(), field.TerrainNumber);
        Assert.Equal(TerrainType.Grass.ToOriginal(), world.Field(2, 1).TerrainNumber);

        static void ToDesert(MapField mapField, ref sbyte terrainType, in sbyte overlayType) => terrainType = TerrainType.Desert.ToOriginal();
    }

    [Fact]
    public void AFootprintQuestionThatFailsGivesTheFieldItsTerrainBack()
    {
        using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1);
        MapField field = world.Field(2, 2);
        ProbeSprite sprite = Place(field, failingStep: SpriteStep.Question);
        TerrainList footprint = new();
        footprint.SetTerrain(0, value: TerrainType.Desert.ToOriginal());
        Mine sender = new(null) { Holder = EngineFixture.Engine };

        _ = Assert.Throws<InvalidOperationException>(() => world.Map.CanChangeTerrain(sender, 2, 2, level: 0, terrain: footprint));
        Assert.Equal(TerrainType.Grass.ToOriginal(), field.TerrainNumber);

        _ = Assert.Throws<InvalidOperationException>(() => field.CanChangeTerrain(sender, terrain: footprint.GetTerrain(0), overlay: footprint.GetOverlay(0)));
        Assert.Equal(TerrainType.Grass.ToOriginal(), field.TerrainNumber);

        sprite.FailingStep = null;
        Assert.True(world.Map.CanChangeTerrain(sender, 2, 2, level: 0, terrain: footprint));
        Assert.Equal(TerrainType.Grass.ToOriginal(), field.TerrainNumber);
    }

    [Fact]
    public void ADayThatFailsKeepsTheSeatOfAHotSeatGame()
    {
        using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1);
        StrategicMap map = world.Map;
        using HeldLock synchronized = map.Synchronize();
        map.RequestCombatType = true;
        map.DayLimit = map.Day + 1;
        map.ExecutingEventLog += Fail;

        Assert.Equal(Failure, Assert.Throws<InvalidOperationException>(map.PlayerControl.NewDay).Message);

        Assert.Equal(PlayerId.Player1, map.SeatedPlayer);
        map.ExecutingEventLog -= Fail;
        map.DayLimit = 0;
        map.PlayerControl.NewDay();
        Assert.Equal(PlayerId.Player1, map.SeatedPlayer);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AReleaseThatFailsInsideACatchBlockLeaves(bool isBatch)
    {
        ProbeNode node = new() { Holder = EngineFixture.Engine };
        node.CollectionChanged += static (_, _) => throw new NotSupportedException("The release failed.");

        _ = Assert.Throws<NotSupportedException>(Handle);

        void Handle()
        {
            try
            {
                throw new InvalidOperationException(Failure);
            }
            catch (InvalidOperationException)
            {
                using IDisposable held = isBatch ? node.BeginUpdate() : new HeldLock("test", release: static () => throw new NotSupportedException("The release failed."));
            }
        }
    }

    [Fact]
    public void AReleaseInsideACatchBlockDoesNotHideTheErrorOfItsScope()
    {
        Assert.Equal(Failure, Assert.Throws<InvalidOperationException>(Handle).Message);

        static void Handle()
        {
            try
            {
                throw new NotSupportedException("The first step failed.");
            }
            catch (NotSupportedException)
            {
                using HeldLock held = new("test", release: static () => throw new NotSupportedException("The release failed."));
                throw new InvalidOperationException(Failure);
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARelationStepReportsTheRelationsOnlyWhenItFails(bool isFailing)
    {
        using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1);
        StrategicMap map = world.Map;
        int reportCount = 0;
        map.PlayerChanged += (_, _) => reportCount += 1;
        // The map reports only while it is activated.
        map.Status |= HexSpriteMapStatuses.Activated;

        Exception? error = Record.Exception(Run);

        map.Status &= ~HexSpriteMapStatuses.Activated;
        Assert.Equal(isFailing ? Failure : null, error?.Message);
        Assert.Equal(isFailing ? 1 : 0, reportCount);

        void Run()
        {
            using HeldLock relationsLock = map.LockRelationsChanged();
            if (isFailing)
            {
                throw new InvalidOperationException(Failure);
            }
        }
    }

    [Fact]
    public void ACropChangeThatFailsLetsTheNextOneRun()
    {
        using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1);
        PlayerCropStructureResource resource = new(null) { Holder = EngineFixture.Engine };
        resource.TerrainList.SetTerrain(0, value: 1);
        IEngineAttachment.WalkAttachToEngine(resource, engine: EngineFixture.Engine);
        ProbeFarm farm = new() { Holder = EngineFixture.Engine, IsFailing = true };
        farm.SetResource(resource);
        MemberNames.Field(typeof(MultiHexMapObject), name: "StoredHexX")!.SetValue(farm, value: 2);
        MemberNames.Field(typeof(MultiHexMapObject), name: "StoredHexY")!.SetValue(farm, value: 2);
        farm.SetOwnerWithoutNotify(world.Field(2, 2));
        typeof(MapObject).GetProperty(nameof(MapObject.Status))!.SetValue(farm, value: MapObjectStatuses.PlacedOnMap);

        Assert.Equal(Failure, Assert.Throws<InvalidOperationException>(() => farm.SetCropCount(1)).Message);
        Assert.Equal(0, farm.ChangeCount);

        farm.IsFailing = false;
        farm.SetCropCount(0);
        Assert.Equal(1, farm.ChangeCount);
        farm.SetOwnerWithoutNotify(null);
        typeof(MapObject).GetProperty(nameof(MapObject.Status))!.SetValue(farm, value: default(MapObjectStatuses));
    }

    [Fact]
    public void AComparisonOfHeroesThatFailsGivesTheGroupsBack()
    {
        Hero hero = new(null) { Holder = EngineFixture.Engine, GroupId = 3 };
        ProbeHero other = new() { Holder = EngineFixture.Engine, GroupId = 5 };

        Assert.Equal(Failure, Assert.Throws<InvalidOperationException>(() => hero.CompatibleHero(other)).Message);

        Assert.Equal(3, hero.GroupId);
        Assert.Equal(5, other.GroupId);
    }

    [Fact]
    public void ACityWithoutItsRaceEndsTheAnarchyAndGivesTheSeedBack()
    {
        using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1);
        City city = world.PlaceCity(2, 2, player: PlayerId.Player1);
        // No race has this number, so the civil status and the list of the rebels fail.
        typeof(City).GetProperty(nameof(City.Race))!.SetValue(city, value: 100);
        int seed = EngineFixture.Engine.Random.Seed;

        Assert.NotNull(Record.Exception(city.ExecuteAnarchy));
        Assert.NotNull(Record.Exception(() => city.GenerateRebelUnits(new UnitList(null) { Holder = EngineFixture.Engine })));

        Assert.False(city.Mode.Contains(City.Modes.Anarchy));
        Assert.Equal(seed, EngineFixture.Engine.Random.Seed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnImageThatFailsToSaveKeepsItsPlaceInTheFile(bool hasDataStream)
    {
        using LibraryImage image = new(null!);
        MemberNames.Field(typeof(LibraryImage), name: "_dataPosition")!.SetValue(image, value: 77);
        using MemoryStream full = new([], writable: false);

        Assert.NotNull(Record.Exception(() =>
        {
            if (hasDataStream)
            {
                image.SaveToStream(full, dataStream: new MemoryStream());
            }
            else
            {
                image.SaveToStream(full);
            }
        }));

        Assert.Equal(77, MemberNames.Field(typeof(LibraryImage), name: "_dataPosition")!.GetValue(image));
    }

    [Fact]
    public void AnImageLibraryThatFailsToLoadIsNoLongerLoading()
    {
        using CustomImageLibrary library = new(null);

        _ = Assert.Throws<EndOfStreamException>(() => library.LoadFromStream(new MemoryStream()));

        Assert.False(library.Status.Contains(ImageLibraryStatuses.Loading));
    }

    [Fact]
    public void ASelectorThatFailsToStartGivesTheMouseBack()
    {
        using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1);
        StrategicMap map = world.Map;
        using ProbeSelector selector = new() { IsFailing = true };

        Assert.Equal(Failure, Assert.Throws<InvalidOperationException>(() => selector.Activate(map)).Message);

        Assert.Null(map.Mouse.Capture);
        Assert.False(selector.Status.Contains(MoveSelectorStatuses.Activated));
        selector.IsFailing = false;
        selector.Activate(map);
        Assert.Same(selector, map.Mouse.Capture);
        // Each handler is there once.
        selector.CursorCount = 0;
        map.Mouse.Move(default, viewX: 40, viewY: 40);
        Assert.Equal(1, selector.CursorCount);
        selector.Deactivate();
        Assert.Null(map.Mouse.Capture);
    }

    [Fact]
    public void AnEffectThatFailsToEndLeavesNoOtherEffectBehind()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        WorldEffectHexSprite first = new(null) { Holder = EngineFixture.Engine };
        WorldEffectHexSprite last = new(null) { Holder = EngineFixture.Engine };
        foreach (WorldEffectHexSprite effect in new[] { first, last })
        {
            _ = map.DynamicVisibleHexSprite.AddChild(effect);
            map.Effects.Add(effect);
        }

        // The last effect goes first, and the end of its path fails.
        MemberNames.Field(typeof(Point3DList), name: "_list")!.SetValue(last.Path, value: null);

        _ = Assert.Throws<NullReferenceException>(map.Dispose);

        Assert.Empty(map.Effects);
        Assert.Equal(-1, map.DynamicVisibleHexSprite.FindChildIndex(first));
    }

    private static void Fail(object? sender, EventArgs arguments) => throw new InvalidOperationException(Failure);

    private static int ChangeTerrain(StrategicMap map, TerrainType terrain)
        => map.ChangeTerrain(mapObject: null, X: 2, Y: 2, L: 0, radius: 0, terrainType: terrain.ToOriginal());

    private static ProbeSprite Place(MapField field, SpriteStep? failingStep)
    {
        ProbeSprite sprite = new() { Holder = EngineFixture.Engine, FailingStep = failingStep };
        sprite.SetOwnerWithoutNotify(field);
        _ = field.AddHexSprite(sprite, hexNumber: 0);
        return sprite;
    }

    public enum SpriteStep
    {
        Question,
        Change,
        Changed,
        Neighbour,
    }

    private sealed class ProbeSprite() : HexSprite(null!)
    {
        public SpriteStep? FailingStep { get; set; }

        public int ChangeCount { get; set; }

        public override bool CanChangeTerrain(in HexSpriteSenderInfo info)
        {
            Run(SpriteStep.Question);
            return true;
        }

        public override void ChangeTerrain(in HexSpriteTerrainInfo info)
        {
            ChangeCount += 1;
            Run(SpriteStep.Change);
        }

        public override void TerrainChanged(in HexSpriteTerrainInfo info) => Run(SpriteStep.Changed);

        public override void NeighbourTerrainChanged(int hexNumber, in HexSpriteTerrainInfo info) => Run(SpriteStep.Neighbour);

        private void Run(SpriteStep step)
        {
            if (FailingStep == step)
            {
                throw new InvalidOperationException(Failure);
            }
        }
    }

    private sealed class ProbeNode() : ObservableNode(null);

    private sealed class ProbeFarm() : PlayerCropStructure(null)
    {
        public bool IsFailing { get; set; }

        public int ChangeCount { get; private set; }

        public override bool CanPlaceCrop(MapField field) => IsFailing ? throw new InvalidOperationException(Failure) : false;

        public override void CropsChanged() => ChangeCount += 1;
    }

    private sealed class ProbeHero() : Hero(null)
    {
        public override bool Compare(EngineObject objectValue, GameEngine? engine) => throw new InvalidOperationException(Failure);
    }

    private sealed class ProbeSelector() : MoveSelector(EngineFixture.Engine)
    {
        public bool IsFailing { get; set; }

        public int CursorCount { get; set; }

        public override void UpdateMoveCursor()
        {
            CursorCount += 1;
            if (IsFailing)
            {
                throw new InvalidOperationException(Failure);
            }
        }
    }
}
