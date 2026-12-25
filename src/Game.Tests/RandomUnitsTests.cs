using Aow.Game.Magic.Abilities;
using Aow.Game.Units;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// FillWithRandomUnits reads both draws through the list default, as PlayerC.PAS:2276 and 2287
// read them through TIntegerList.Get (issue 456).
[Collection("Engine")]
[EngineState]
public sealed class RandomUnitsTests
{
    [Fact]
    public void EmptyListWithAStoredDefaultAddsTheDefaultUnitOverTheBudget()
    {
        GameEngine engine = EngineFixture.Engine;
        const int level = 2;
        const int budget = 25;
        // A pack of its own, so the added resource leaves the fixture pack as it was.
        using GamePack pack = GamePack.Create(null, holder: engine);
        using IDisposable packScope = EngineFixture.UsePack(pack);
        UnitResourceList resourceList = pack.UnitResources;
        int defaultIndex = resourceList.Count;
        // A level 1 humanoid whose obtain value is above the budget, as a rebel draw of a size 1
        // city meets it (City.GenerateRebelUnits).
        UnitResource resource = new(null) { Holder = engine, Level = 1, Race = -1, ObtainValue = budget + 15 };
        resource.SetOwner(resourceList);
        UnitIndexList indexes = new() { Default = defaultIndex };
        UnitList list = new(null) { Holder = engine };
        // A unit reads its morale from the strategic map when it takes a resource.
        IDisposable mapScope = EngineFixture.UseMap(EngineFixture.Engine.StrategicMapOrNull);
        StrategicMap strategicMap = new(null, holder: engine);
        EngineFixture.SetMap(strategicMap);
        try
        {
            Assert.Same(resource, resourceList.GetUnitResource(defaultIndex));
            Assert.Equal(UnitType.Humanoid, actual: resource.UnitType);

            int filledValue = RandomUnits.FillWithRandomUnits(indexes, units: list.Units, level: level, value: budget, types: UnitTypes.Humanoid | UnitTypes.Creature);

            Assert.Empty(indexes.Items);
            Assert.Equal(budget + 15, actual: filledValue);
            Troop troop = Assert.Single(list.Units);
            Unit unit = Assert.IsType<Unit>(troop);
            Assert.Same(resource, unit.UnitResource);
        }
        finally
        {
            list.Dispose();
            strategicMap.Dispose();
            mapScope.Dispose();
        }
    }
}
