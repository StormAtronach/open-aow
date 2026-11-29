#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
using Aow.Engine;

using Aow.Game.Session;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Notify lists fire from the last subscriber to the first on the live array.
// Engine.pas:5046 reads FCount once, then indexes FList on the way down.
[Collection("Engine")]
[EngineState]
public sealed class EventListTests
{
    [Fact]
    public void RaiseRunsFromTheLastSubscriberToTheFirst()
    {
        EventStore<string> store = new();
        List<string> log = [];
        void HandlerA(object? sender, string e) => log.Add($"A{e}");
        void HandlerB(object? sender, string e) => log.Add($"B{e}");
        void HandlerC(object? sender, string e) => log.Add($"C{e}");
        store.Add(HandlerA);
        store.Add(HandlerB);
        store.Add(HandlerC);

        store.Raise(null, e: "1");

        Assert.Equal(["C1", "B1", "A1"], log);
    }

    [Fact]
    public void HandlerThatRemovesItselfStillRunsTheSubscribersBelowIt()
    {
        EventStore<string> store = new();
        List<string> log = [];
        void HandlerA(object? sender, string e) => log.Add("A");
        void HandlerB(object? sender, string e) => log.Add("B");
        void HandlerC(object? sender, string e)
        {
            log.Add("C");
            store.Remove(HandlerC);
        }

        store.Add(HandlerA);
        store.Add(HandlerB);
        store.Add(HandlerC);
        store.Raise(null, e: "");

        Assert.Equal(["C", "B", "A"], log);
        Assert.Equal(2, store.Count);
    }

    [Fact]
    public void RemovingALowerSubscriberRecallsTheCurrentHandler()
    {
        EventStore<string> store = new();
        List<string> log = [];
        void HandlerA(object? sender, string e) => log.Add("A");
        void HandlerB(object? sender, string e) => log.Add("B");
        void HandlerC(object? sender, string e)
        {
            log.Add("C");
            store.Remove(HandlerA);
        }

        store.Add(HandlerA);
        store.Add(HandlerB);
        store.Add(HandlerC);
        store.Raise(null, e: "");

        Assert.Equal(["C", "C", "B"], log);
        Assert.Equal(2, store.Count);
    }

    [Fact]
    public void SubscriberAddedDuringTheRaiseWaitsForTheNextRaise()
    {
        EventStore<string> store = new();
        List<string> log = [];
        void Added(object? sender, string e) => log.Add("added");
        void First(object? sender, string e) => log.Add("first");
        void Last(object? sender, string e)
        {
            log.Add("last");
            store.Add(Added);
        }

        store.Add(First);
        store.Add(Last);
        store.Raise(null, e: "");

        Assert.Equal(["last", "first"], log);
        Assert.Equal(3, store.Count);
        log.Clear();
        store.Raise(null, e: "");
        Assert.Equal(["added", "last", "first"], log);
    }

    [Fact]
    public void DuplicateMethodGroupRemovedOnceStaysSubscribedOnce()
    {
        EventStore<string> store = new();
        int runs = 0;
        void Handler(object? sender, string e) => runs++;
        store.Add(Handler);
        store.Add(Handler);
        Assert.Equal(2, store.Count);

        store.Remove(Handler);

        Assert.Equal(1, store.Count);
        store.Raise(null, e: "");
        Assert.Equal(1, runs);
    }

    [Fact]
    public void IntegerPayloadReachesTheSubscriber()
    {
        EventStore<sbyte> store = new();
        sbyte seen = -1;
        store.Add((_, e) => seen = e);

        store.Raise(null, e: 7);

        Assert.Equal(7, seen);
    }

    [Fact]
    public void NonGenericStoreRunsFromLastToFirstAndSkipsRemovedEntries()
    {
        EventStore store = new();
        List<string> log = [];
        object expectedSender = new();
        void HandlerA(object? sender, EventArgs e) => log.Add(ReferenceEquals(sender, expectedSender) && ReferenceEquals(e, EventArgs.Empty) ? "A" : "bad");
        void HandlerB(object? sender, EventArgs e) => log.Add("B");
        void HandlerC(object? sender, EventArgs e)
        {
            log.Add("C");
            store.Remove(HandlerC);
        }

        store.Add(HandlerA);
        store.Add(HandlerB);
        store.Add(HandlerC);

        store.Raise(expectedSender, e: EventArgs.Empty);

        Assert.Equal(["C", "B", "A"], log);
        Assert.Equal(2, store.Count);
    }

    [Fact]
    public void PlayerGemsChangeReachesATypedSubscriber()
    {
        IDisposable previousScope = EngineFixture.UseMap(StrategicMap.Current);
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        EngineFixture.SetMap(map);
        Player player = new(null) { Holder = EngineFixture.Engine };
        try
        {
            sbyte seen = -2;
            player.PlayerIndex = PlayerId.Player2;
            player.GemsChanged += (sender, _) => seen = (sbyte)PlayerIdExtensions.ToOriginal(((Player)sender).PlayerIndex);

            player.SetGems(9);

            Assert.Equal(9, player.Gems);
            Assert.Equal(2, seen);
        }
        finally
        {
            player.Dispose();
            previousScope.Dispose();
            map.Dispose();
        }
    }
}
