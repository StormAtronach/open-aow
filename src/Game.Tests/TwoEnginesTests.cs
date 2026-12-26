using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Two engines in one process (issue 335). Each one has its own map, rules pack and battle. The reads
// alternate, so a value that the process holds only once gives one of the engines a wrong answer.
[Collection("Engine")]
[EngineState]
public sealed partial class TwoEnginesTests
{
    private const int ReferenceCount = 2;

    // The parts of one engine that the tests look at.
    private sealed record World(GameEngine Engine, StrategicMap Map, ImageLibraryManagerObject Library, CombatMap CombatMap);

    [Fact]
    public void EachSpriteLeavesTheMapOfItsOwnEngine()
    {
        World first = CreateWorld();
        World second = CreateWorld();
        BirdsViewHexSprite firstSprite = AddView(first);
        BirdsViewHexSprite secondSprite = AddView(second);

        firstSprite.StopAnimation();
        Assert.Equal((0, 1), (first.Map.DynamicFixedVisibleHexSprite.Count, second.Map.DynamicFixedVisibleHexSprite.Count));

        secondSprite.StopAnimation();
        Assert.Equal((0, 0), (first.Map.DynamicFixedVisibleHexSprite.Count, second.Map.DynamicFixedVisibleHexSprite.Count));
    }

    [Fact]
    public void EachSpriteReleasesTheImagesOfItsOwnPack()
    {
        World first = CreateWorld();
        World second = CreateWorld();
        RangedPathHexSprite firstSprite = new(null) { Holder = first.Engine };
        RangedPathHexSprite secondSprite = new(null) { Holder = second.Engine };

        firstSprite.Deactivate();
        Assert.Equal((ReferenceCount - 1, ReferenceCount), (first.Library.RefCount, second.Library.RefCount));

        secondSprite.Deactivate();
        Assert.Equal((ReferenceCount - 1, ReferenceCount - 1), (first.Library.RefCount, second.Library.RefCount));
    }

    [Fact]
    public void EachSpriteReadsTheBattleOfItsOwnEngine()
    {
        World first = CreateWorld();
        World second = CreateWorld();
        for (sbyte position = 0; position < 7; position++)
        {
            for (sbyte index = 0; index < 8; index++)
            {
                first.CombatMap.UnitPositions.SetUnitPosition(position, index, unitPosition: new UnitPosition(Location: new MapCoordinate(X: 1, Y: 1, MapLevel: 0), Facing: 0));
            }
        }

        // Every place of the first battle is taken, and every place of the second battle is free.
        Assert.False(CanPlaceUnit(first));
        Assert.True(CanPlaceUnit(second));
        Assert.False(CanPlaceUnit(first));
    }

    [Fact]
    public void DisposingABattleLeavesTheBattleOfTheOtherEngine()
    {
        World first = CreateWorld();
        World second = CreateWorld();

        first.CombatMap.Dispose();

        Assert.Null(first.Engine.CombatMapOrNull);
        Assert.Same(second.CombatMap, second.Engine.CombatMapOrNull);
    }

    private static World CreateWorld()
    {
        GameEngine engine = new(null) { Registry = EngineFixture.Engine.Registry, Dictionary = EngineFixture.Engine.Dictionary };
        StrategicMap map = new(null, holder: engine);
        engine.StrategicMap = map;
        engine.GamePack = GamePack.Create(null, holder: engine);
        // The battle map links both libraries. Each one is filled in here, so no file is read.
        ImageLibraryManagerObject library = AddLibrary(engine, fileName: "TCombat\\Misc.ILB");
        _ = AddLibrary(engine, fileName: "TargHex.ILB");
        // The constructor puts the battle map into the engine.
        CombatMap combatMap = new(null, holder: engine);
        library.RefCount = ReferenceCount;
        return new World(engine, map, library, combatMap);
    }

    private static ImageLibraryManagerObject AddLibrary(GameEngine engine, string fileName)
    {
        ImageLibraryManagerObject library = engine.GamePack.ImageLibraryManager.DiskList.AddImageLibraryFile(fileName);
        library.ImageLibrary = new ImageLibrary(null);
        return library;
    }

    private static BirdsViewHexSprite AddView(World world)
    {
        BirdsViewHexSprite sprite = new(null) { Holder = world.Engine };
        _ = world.Map.DynamicFixedVisibleHexSprite.AddChild(sprite);
        return sprite;
    }

    private static bool CanPlaceUnit(World world)
    {
        MapContainer container = new(null) { Holder = world.Engine, Map = world.CombatMap };
        MapLevel level = new(container);
        level.CreateMapFieldList(1, 1);
        return new UnitPositionHexSprite(null) { Holder = world.Engine }.CanPlace(container, hexX: 0, hexY: 0, hexLevel: 0);
    }
}
