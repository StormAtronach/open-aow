using Aow.Game.Events;
using Aow.Game.Session;
using Aow.Game.World;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Second-engine ownership (issue 335). A flag message takes its day from the map of its creator
// engine and lands on that same map, while the fixture's engine holds another map.
[Collection("Engine")]
[EngineState]
public sealed class EventLogDestinationTests
{
    [Fact]
    public void AFlagMessageLandsOnTheMapOfItsCreatorEngine()
    {
        GameEngine engine = new(null) { Registry = EngineFixture.Engine.Registry, Dictionary = EngineFixture.Engine.Dictionary };
        StrategicMap engineMap = new(null, holder: engine) { Day = 7, SeatedPlayer = PlayerId.Player1 };
        engine.StrategicMap = engineMap;
        StrategicMap fixtureMap = new(null, holder: EngineFixture.Engine) { Day = 3, SeatedPlayer = PlayerId.Player1 };
        using IDisposable scope = EngineFixture.UseMap(fixtureMap);
        List<EventLog> engineLogs = [];
        List<EventLog> fixtureLogs = [];
        engineMap.ExecutingEventLog += (_, e) => engineLogs.Add(e.Info.Log);
        fixtureMap.ExecutingEventLog += (_, e) => fixtureLogs.Add(e.Info.Log);
        FlagMessageEvent flag = new(null) { Holder = engine };

        Assert.True(flag.Trigger(PlayerId.Player1));

        Assert.Equal(7, Assert.Single(engineLogs).Day);
        Assert.Empty(fixtureLogs);
    }

    [Fact]
    public void AFlagMessageSkipsWhenOnlyTheFixtureMapMatchesThePlayer()
    {
        GameEngine engine = new(null) { Registry = EngineFixture.Engine.Registry, Dictionary = EngineFixture.Engine.Dictionary };
        StrategicMap engineMap = new(null, holder: engine) { Day = 7, SeatedPlayer = PlayerId.Player2 };
        engine.StrategicMap = engineMap;
        StrategicMap fixtureMap = new(null, holder: EngineFixture.Engine) { Day = 3, SeatedPlayer = PlayerId.Player1 };
        using IDisposable scope = EngineFixture.UseMap(fixtureMap);
        List<EventLog> engineLogs = [];
        List<EventLog> fixtureLogs = [];
        engineMap.ExecutingEventLog += (_, e) => engineLogs.Add(e.Info.Log);
        fixtureMap.ExecutingEventLog += (_, e) => fixtureLogs.Add(e.Info.Log);
        FlagMessageEvent flag = new(null) { Holder = engine };

        Assert.True(flag.Trigger(PlayerId.Player1));

        Assert.Empty(engineLogs);
        Assert.Empty(fixtureLogs);
    }

    [Fact]
    public void AFlagMessageFiresWhenOnlyTheCreatorMapMatchesThePlayer()
    {
        GameEngine engine = new(null) { Registry = EngineFixture.Engine.Registry, Dictionary = EngineFixture.Engine.Dictionary };
        StrategicMap engineMap = new(null, holder: engine) { Day = 7, SeatedPlayer = PlayerId.Player1 };
        engine.StrategicMap = engineMap;
        StrategicMap fixtureMap = new(null, holder: EngineFixture.Engine) { Day = 3, SeatedPlayer = PlayerId.Player2 };
        using IDisposable scope = EngineFixture.UseMap(fixtureMap);
        List<EventLog> engineLogs = [];
        List<EventLog> fixtureLogs = [];
        engineMap.ExecutingEventLog += (_, e) => engineLogs.Add(e.Info.Log);
        fixtureMap.ExecutingEventLog += (_, e) => fixtureLogs.Add(e.Info.Log);
        FlagMessageEvent flag = new(null) { Holder = engine };

        Assert.True(flag.Trigger(PlayerId.Player1));

        Assert.Equal(7, Assert.Single(engineLogs).Day);
        Assert.Empty(fixtureLogs);
    }
}
