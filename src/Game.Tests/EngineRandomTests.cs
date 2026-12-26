using Aow.Game.Audio;
using Aow.Game.Draw;
using Aow.Game.Session;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

/// <summary>Issue 335. Each engine has a generator of its own, and its nodes draw from it.</summary>
[Collection("Engine")]
[EngineState]
public sealed class EngineRandomTests
{
    [Fact]
    public void TwoEnginesDrawIndependentStreamsAndTraceApart()
    {
        GameEngine first = EngineFixture.Engine;
        using GameEngine second = GameEngine.Create(null, playerInput: PlayerInput.Unattended);
        Assert.Equal(0, second.Random.Seed);
        first.Random.Seed = 11;
        second.Random.Seed = 22;
        int[] alone = [.. Enumerable.Range(0, count: 8).Select(_ => first.Random.Next(1_000))];
        first.Random.Seed = 11;
        List<RandomTraceEvent> events = [];
        second.Random.Trace = events.Add;
        List<int> interleaved = [];
        for (int i = 0; i < alone.Length; i++)
        {
            interleaved.Add(first.Random.Next(1_000));
            _ = second.Random.Next(1_000);
        }

        Assert.Equal(alone, interleaved);
        Assert.Equal(alone.Length, events.Count);
        Assert.Equal(22, events[0].Before);
    }

    [Fact]
    public void ANodeDrawsFromTheEngineItReaches()
    {
        using GameEngine second = GameEngine.Create(null, playerInput: PlayerInput.Unattended);
        EngineFixture.Engine.Random.Seed = 11;
        second.Random.Seed = 22;
        using RaceList races = new(null) { Holder = second };
        int expected = new DelphiRandomGenerator { Seed = 22 }.Next(1_000);
        Assert.Equal(expected, races.GetEngine().Random.Next(1_000));
        Assert.Equal(11, EngineFixture.Engine.Random.Seed);
    }

    [Fact]
    public void AMapDrawMovesOnlyTheSeedOfItsEngine()
    {
        using GameEngine second = GameEngine.Create(null, playerInput: PlayerInput.Unattended);
        using StrategicMap map = new(null, holder: second) { DefendersSeed = 33 };
        second.StrategicMap = map;
        EngineFixture.Engine.Random.Seed = 11;
        DelphiRandomGenerator expected = new() { Seed = 33 };
        map.SynchronizeBegin();
        try
        {
            Assert.Equal(expected.Next(1_000), map.Random(1_000));
        }
        finally
        {
            map.SynchronizeEnd();
        }

        Assert.Equal(expected.Seed, second.Random.Seed);
        Assert.Equal(expected.Seed, map.DefendersSeed);
        Assert.Equal(11, EngineFixture.Engine.Random.Seed);
    }

    [Fact]
    public void EmulatedPicturesAndSoundsDrawFromTheNewestEngineOfTheThread()
    {
        using GameEngine second = GameEngine.Create(null, playerInput: PlayerInput.Unattended);
        EngineFixture.Engine.Random.Seed = 11;
        second.Random.Seed = 22;
        DelphiRandomGenerator expected = new() { Seed = 22 };
        Assert.Equal(expected.Next(7), PresentationRandom.Draw(7, emulate: true));
        Assert.Equal(expected.Next(7), SoundRandom.Pick(7, emulate: true));
        Assert.Equal(expected.Seed, second.Random.Seed);
        Assert.Equal(11, EngineFixture.Engine.Random.Seed);
    }
}
