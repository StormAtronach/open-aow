using Aow.Engine.Nodes;
using Aow.Game.AI;
using Aow.Game.Audio;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

// Issue 158 part 2: the engine's and the sprite set's children as unions, the owners of the map's
// parts, the children of the sorted lists, the resource lists and the sound lists, and the child
// writes that now go through the checked path.
[Collection("Engine")]
public sealed class OwnershipUnionTests
{
    private sealed class FixedIncome() : IncomeSource(null!)
    {
        public override int Income() => 7;
    }

    private static string Kind(GameEngineChild child) => child switch
    {
        ControlStyleNode => "control",
        GamePack => "set",
        GameMap => "map",
        null => "empty",
    };

    private static string Kind(GamePackChild child) => child switch
    {
        ResourceCollection => "resources",
        MapObjectResourceTerrainControl => "terrain",
        ControlStyleObject => "control",
        null => "empty",
    };

    [Fact]
    public void EngineChildrenAreItsControlNodeItsMapsAndItsSet()
    {
        GameEngine engine = new(null);
        GameMap map = new(engine);
        GamePack set = new(null, holder: EngineFixture.Engine);
        try
        {
            IChildSink<GameEngineChild> sink = engine;
            Assert.Equal(2, sink.AddChild(set));
            Assert.Equal(["control", "map", "set"], Enumerable.Range(0, engine.Count).Select(index => Kind(engine[index])));
            Assert.Same(engine.ControlNode, engine[0].Node);
            Assert.Same(map, engine[1].Node);
            Assert.Same(set, engine[2].Node);
            IOwner<GameEngineChild> owner = engine;
            Assert.Equal(new object[] { engine.ControlNode, map, set }, Enumerable.Range(0, owner.Count).Select(index => owner[index].Value));
        }
        finally
        {
            _ = engine.RemoveChild(set);
            set.Dispose();
            map.Dispose();
            engine.Dispose();
        }
    }

    [Fact]
    public void EngineRefusesAnotherChildAtEveryWrite()
    {
        GameEngine engine = new(null);
        OwningNode stranger = new(null) { Holder = EngineFixture.Engine };
        MapContainer container = new(null) { Holder = EngineFixture.Engine };
        try
        {
            int count = engine.Count;
            ArgumentException error = Assert.Throws<ArgumentException>(() => engine.AddChild(stranger));
            Assert.Contains("GameEngine does not take a child of type OwningNode", error.Message, comparisonType: StringComparison.Ordinal);
            _ = Assert.Throws<ArgumentException>(() => engine.AddChild(container));
            _ = Assert.Throws<ArgumentException>(() => engine.SetChild(count, child: stranger));
            Assert.Equal(count, engine.Count);
        }
        finally
        {
            container.Dispose();
            stranger.Dispose();
            engine.Dispose();
        }
    }

    [Fact]
    public void SetChildrenAreResourceListsTerrainControlsAndControlObjects()
    {
        GamePack set = new(null, holder: EngineFixture.Engine);
        UnitResourceList units = new(null) { Holder = EngineFixture.Engine };
        OwningNode stranger = new(null) { Holder = EngineFixture.Engine };
        TokenEvent tokenEvent = new(null) { Holder = EngineFixture.Engine };
        try
        {
            // The engine part of the constructor makes the hexagon and road controls, the map object
            // resources and the edit settings. The game part (issue 200 folded it into the same
            // constructor) then makes the combat resources, hexagon and road controls, the pad
            // control, the race resources, the flag control and the unit, unit graphics, hero, item
            // graphics and face resources, in that order.
            Assert.Equal(["terrain", "terrain", "resources", "control", "resources", "terrain", "terrain", "control", "resources", "control",
                "resources", "resources", "resources", "resources", "resources"], Enumerable.Range(0, set.Count).Select(index => Kind(set[index])));
            _ = Assert.IsType<HexControl>(set[0].Node);
            _ = Assert.IsType<RoadControl>(set[1].Node);
            _ = Assert.IsType<MapObjectResourceList>(set[2].Node);
            _ = Assert.IsType<ResourceEditSettings>(set[3].Node);
            Assert.Same(set.CombatResources, set[4].Node);
            Assert.Same(set.FaceResources, set[14].Node);
            IChildSink<GamePackChild> sink = set;
            Assert.Equal(15, sink.AddChild(units));
            Assert.Equal("resources", Kind(set[15]));
            Assert.Same(units, set[15].Node);
            _ = Assert.Throws<ArgumentException>(() => set.AddChild(stranger));
            _ = Assert.Throws<ArgumentException>(() => set.AddChild(tokenEvent));
            Assert.Equal(16, set.Count);
        }
        finally
        {
            _ = set.RemoveChild(units);
            units.Dispose();
            tokenEvent.Dispose();
            stranger.Dispose();
            set.Dispose();
        }
    }

    [Fact]
    public void MapPartsTakeTheirOwnTypeOfOwnerOnly()
    {
        GameMap map = new(null) { Holder = EngineFixture.Engine };
        MapContainer container = new(map);
        MapLevel level = new(container);
        OwningNode stranger = new(null) { Holder = EngineFixture.Engine };
        try
        {
            Assert.Same(map, container.Owner);
            Assert.Same(map, container.Map);
            Assert.Same(container, level.Owner);
            Assert.Same(level, container[0]);
            Assert.Same(level, container.GetMapLevel(0));
            Assert.Same(map, map.Selection.Owner);
            Assert.Same(map, map.DynamicFixedVisibleHexSprite.Owner);
            IOwned<MapContainer> owned = level;
            Assert.Same(container, owned.Owner);
            _ = Assert.Throws<ArgumentException>(() => new MapLevel(stranger));
            _ = Assert.Throws<ArgumentException>(() => new MapContainer(stranger));
            _ = Assert.Throws<ArgumentException>(() => new VisibilityList(stranger));
            _ = Assert.Throws<ArgumentException>(() => new HexSpriteSelection(stranger));
            _ = Assert.Throws<ArgumentException>(() => level.SetOwner(stranger));
            Assert.Same(container, level.Owner);
            _ = Assert.Throws<ArgumentException>(() => container.AddChild(stranger));
            Assert.Equal(1, container.Count);
            Assert.Equal(0, stranger.Count);
        }
        finally
        {
            stranger.Dispose();
            level.Dispose();
            container.Dispose();
            map.Dispose();
        }
    }

    [Fact]
    public void SortedListAndSelectionTakeSpritesOnly()
    {
        GameMap map = new(null) { Holder = EngineFixture.Engine };
        OwningNode stranger = new(null) { Holder = EngineFixture.Engine };
        HexSprite first = new(null) { Holder = EngineFixture.Engine };
        HexSprite second = new(null) { Holder = EngineFixture.Engine };
        VisibilityList list = map.DynamicFixedVisibleHexSprite;
        try
        {
            ArgumentException error = Assert.Throws<ArgumentException>(() => list.AddChild(stranger));
            Assert.Contains("VisibilityList does not take a child of type OwningNode", error.Message, comparisonType: StringComparison.Ordinal);
            _ = Assert.Throws<ArgumentException>(() => list.AddSortChild(stranger, sortValue: 3));
            Assert.Equal(0, list.Count);
            _ = list.AddSortChild(first, sortValue: 4);
            _ = list.AddChild(second);
            _ = Assert.Throws<ArgumentException>(() => list.SetChild(1, child: stranger));
            Assert.Same(first, list[0]);
            Assert.Same(second, list[1]);
            Assert.Equal(4, list.GetSortValue(0));
            _ = Assert.Throws<ArgumentException>(() => map.Selection.AddChild(stranger));
            Assert.Equal(0, map.Selection.Count);
        }
        finally
        {
            list.QuickClear();
            second.Dispose();
            first.Dispose();
            stranger.Dispose();
            map.Dispose();
        }
    }

    [Fact]
    public void ResourceAndSoundListsTakeTheirOwnKindOnly()
    {
        UnitResourceList units = new(null!) { Holder = EngineFixture.Engine };
        ResourceCollection resources = new(null!) { Holder = EngineFixture.Engine };
        SfxLibrary library = new(null!) { Holder = EngineFixture.Engine };
        SfxSequence sequence = new(null!) { Holder = EngineFixture.Engine };
        PlayerStructureList pools = new(null!) { Holder = EngineFixture.Engine };
        FaceResource face = new(null!) { Holder = EngineFixture.Engine };
        Sfx sound = new(null!) { Holder = EngineFixture.Engine };
        OwningNode stranger = new(null!) { Holder = EngineFixture.Engine };
        try
        {
            ArgumentException error = Assert.Throws<ArgumentException>(() => units.AddChild(face));
            Assert.Contains("UnitResourceList does not take a child of type FaceResource", error.Message, comparisonType: StringComparison.Ordinal);
            _ = Assert.Throws<ArgumentException>(() => units.AddChild(stranger));
            Assert.Equal(0, resources.AddChild(face));
            Assert.Same(face, resources[0]);
            _ = Assert.Throws<ArgumentException>(() => resources.AddChild(stranger));
            _ = Assert.Throws<ArgumentException>(() => library.AddChild(sound));
            Assert.Equal(0, library.AddChild(sequence));
            Assert.Same(sequence, library[0]);
            Assert.Equal(0, sequence.AddChild(sound));
            Assert.Same(sound, sequence[0]);
            _ = Assert.Throws<ArgumentException>(() => sequence.AddChild(stranger));
            _ = Assert.Throws<ArgumentException>(() => pools.AddChild(stranger));
            Assert.Equal(0, units.Count);
            Assert.Equal(0, pools.Count);
        }
        finally
        {
            resources.QuickClear();
            library.QuickClear();
            sequence.QuickClear();
            stranger.Dispose();
            sound.Dispose();
            face.Dispose();
            pools.Dispose();
            sequence.Dispose();
            library.Dispose();
            resources.Dispose();
            units.Dispose();
        }
    }

    [Fact]
    public void RegisteredIncomeSourceCountsOnce()
    {
        Player player = new(null) { Holder = EngineFixture.Engine };
        FixedIncome source = new();
        player.RegisterIncomeSource(source);
        player.RegisterIncomeSource(source);
        Assert.Equal(7, player.Income);
        player.UnregisterIncomeSource(source);
        Assert.Equal(0, player.Income);
        source.Dispose();
    }

    [Fact]
    public void InsertedTokenEventKeepsItsPlaceAndTakesAReference()
    {
        TokenEventList events = new(null!) { Holder = EngineFixture.Engine };
        TokenEvent first = new(null!) { Holder = EngineFixture.Engine };
        TokenEvent second = new(null!) { Holder = EngineFixture.Engine };
        TokenEvent inserted = new(null!) { Holder = EngineFixture.Engine };
        events.Add(first);
        events.Add(second);
        events.Insert(1, tokenEvent: inserted);
        Assert.Equal(new[] { first, inserted, second }, Enumerable.Range(0, events.Count).Select(index => events[index]));
        Assert.Equal(2, inserted.RefCount);
        AIBudgetList budgets = new(null!) { Holder = EngineFixture.Engine };
        OwningNode stranger = new(null!) { Holder = EngineFixture.Engine };
        _ = Assert.Throws<ArgumentException>(() => budgets.InsertChild(0, child: stranger));
        Assert.Equal(0, budgets.Count);
        stranger.Dispose();
        budgets.Dispose();
    }
}
