using System.Reflection;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Issue 343. On day 1 of a non-campaign game whose leaders are not fixed, the original removes
// the player from Player.Heroes. That list admits a Hero only, so the detached leader stays.
// A reload never inserts it. The port removes the leader. The emulation switch keeps the original call.
[Collection("Engine")]
[EngineState]
public sealed class Day1LeaderRemovalTests
{
    [Fact]
    public void Day1StartDropsTheLeaderFromTheHeroesList()
        => AssertDay1Membership(emulate: false, leaderStays: false);

    [Fact]
    public void Day1StartKeepsTheLeaderInTheHeroesListWhenEmulating()
        => AssertDay1Membership(emulate: true, leaderStays: true);

    [Fact]
    public void ALaterDayKeepsTheLeaderInTheHeroesList()
        => AssertLeaderStays(day: 2, fixedLeaders: false, gameType: GameType.Custom);

    [Fact]
    public void FixedLeadersKeepTheLeaderInTheHeroesList()
        => AssertLeaderStays(day: 1, fixedLeaders: true, gameType: GameType.Custom);

    [Fact]
    public void ACampaignKeepsTheLeaderInTheHeroesList()
        => AssertLeaderStays(day: 1, fixedLeaders: false, gameType: GameType.Campaign);

    private static void AssertDay1Membership(bool emulate, bool leaderStays)
    {
        using EmulatedOriginalBugs emulation = new(emulate);
        using MapScope scope = new(day: 1, fixedLeaders: false, gameType: GameType.Custom);
        Player player = scope.Map.Players[PlayerId.Player1];
        Leader leader = AddLeader(player);
        Hero companion = AddCompanion(player);

        player.StartDayAfterChildren();

        Assert.Same(leader, player.Leader);
        Assert.Null(leader.Owner);
        Assert.False(leader.IsDisposed);
        Assert.False(companion.IsDisposed);
        Assert.Equal(leaderStays ? 0 : -1, player.Heroes.IndexOfChild(leader));
        Assert.Equal(leaderStays ? 1 : 0, player.Heroes.IndexOfChild(companion));
        Assert.Equal(leaderStays ? 2 : 1, player.Heroes.Count);
    }

    private static void AssertLeaderStays(int day, bool fixedLeaders, GameType gameType)
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using MapScope scope = new(day, fixedLeaders: fixedLeaders, gameType: gameType);
        Player player = scope.Map.Players[PlayerId.Player1];
        Leader leader = AddLeader(player);

        player.StartDayAfterChildren();

        Assert.Same(leader, player.Leader);
        Assert.Equal(0, player.Heroes.IndexOfChild(leader));
        Assert.Equal(1, player.Heroes.Count);
        Assert.False(leader.IsDisposed);
    }

    private static Leader AddLeader(Player player)
    {
        Leader leader = new(null)
        {
            Holder = EngineFixture.Engine,
            Player = player.PlayerIndex,
        };
        _ = player.Heroes.AddChild(leader);
        player.SetLeader(leader);
        return leader;
    }

    private static Hero AddCompanion(Player player)
    {
        Hero hero = new(null)
        {
            Holder = EngineFixture.Engine,
            Player = player.PlayerIndex,
        };
        _ = player.Heroes.AddChild(hero);
        return hero;
    }

    private sealed class MapScope : IDisposable
    {
        private readonly IDisposable _previous = EngineFixture.UseMap(StrategicMap.Current);
        private static readonly PropertyInfo s_gameType = typeof(StrategicMap).GetProperty(nameof(StrategicMap.GameType))!;

        public MapScope(int day, bool fixedLeaders, GameType gameType)
        {
            Map = new StrategicMap(null, holder: EngineFixture.Engine)
            {
                Day = day,
                FixedLeaders = fixedLeaders,
            };
            s_gameType.SetValue(Map, value: gameType);
            EngineFixture.SetMap(Map);
        }

        public StrategicMap Map { get; }

        public void Dispose()
        {
            _previous.Dispose();
            Map.Dispose();
        }
    }
}
