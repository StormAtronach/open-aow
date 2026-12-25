using Aow.Game.Draw.Animations;
using Aow.Game.Session;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Second-engine ownership (issue 335, decision of 2026-11-24). A storm looks for its target on the
// map of its own engine, the engine its diplomacy and damage helpers read, while the fixture's
// engine holds another map with no level to scan.
[Collection("Engine")]
[EngineState]
public sealed class StormEngineOwnershipTests
{
    [Fact]
    public void TargetSearchScansTheMapOfTheStormsEngine()
    {
        GameEngine engine = new(null) { Registry = EngineFixture.Engine.Registry, Dictionary = EngineFixture.Engine.Dictionary };
        StrategicMap engineMap = new(null, holder: engine);
        MapContainer engineContainer = new(null) { Holder = engine };
        MapLevel level = new(engineContainer);
        level.CreateMapFieldList(1, 1);
        engineContainer.Map = engineMap;
        engineMap.MapContainer = engineContainer;
        engine.StrategicMap = engineMap;

        StrategicMap fixtureMap = new(null, holder: EngineFixture.Engine);
        MapContainer fixtureContainer = new(null) { Holder = EngineFixture.Engine, Map = fixtureMap };
        fixtureMap.MapContainer = fixtureContainer;
        using IDisposable scope = EngineFixture.UseMap(fixtureMap);

        Storm storm = new(null!) { Holder = engine };
        bool found = storm.GetBestTarget(PlayerId.Independent, x: 0, y: 0, mapLevel: 0, range: 1, target: out MapCoordinate target, info: out _);

        Assert.False(found);
        Assert.Equal(MapCoordinate.None, target);
        Assert.Same(engineMap, engine.StrategicMap);
        Assert.Same(fixtureMap, EngineFixture.Engine.StrategicMap);
    }
}
