using System.Reflection;
using Aow.Game.AI.Groups;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Issue 343. Hero.Activate clears GroupId when Owner is null, so a reload drops the group continuous
// play kept. A load keeps the id when that group is already stored. The emulation switch keeps the clear.
[Collection("Engine")]
[EngineState]
public sealed class DetachedHeroGroupTests
{
    [Fact]
    public void LoadKeepsTheDetachedHeroInTheSavedGroup()
        => AssertMembership(emulate: false, loading: true, groupExists: true, keepsGroup: true);

    [Fact]
    public void LoadClearsTheDetachedHeroGroupWhenEmulating()
        => AssertMembership(emulate: true, loading: true, groupExists: true, keepsGroup: false);

    [Fact]
    public void PlayClearsTheDetachedHeroGroup()
        => AssertMembership(emulate: false, loading: false, groupExists: true, keepsGroup: false);

    [Fact]
    public void LoadClearsTheDetachedHeroGroupWhenTheGroupIsMissing()
        => AssertMembership(emulate: false, loading: true, groupExists: false, keepsGroup: false);

    private static void AssertMembership(bool emulate, bool loading, bool groupExists, bool keepsGroup)
    {
        const int savedGroupId = 41;
        using EmulatedOriginalBugs emulation = new(isOn: emulate);
        using HeroResource resource = new(null) { Holder = EngineFixture.Engine };
        using MapScope scope = new();
        using LoadStatus status = new(loading);
        StrategicMap map = scope.Map;
        Player player = map.Players[PlayerId.Player1];
        AIGroupManager manager = map.AIGroupManager ?? throw new InvalidOperationException("The map has no AI group manager.");
        AIGroup? group = null;
        if (groupExists)
        {
            group = new AIGroup(null)
            {
                Holder = EngineFixture.Engine,
                GroupId = savedGroupId,
                Player = player.PlayerIndex,
            };
            _ = manager.AddChild(group);
        }

        Leader leader = new(null)
        {
            Holder = EngineFixture.Engine,
            Player = player.PlayerIndex,
            GroupId = groupExists ? savedGroupId : 99,
            HeroResource = resource,
        };
        player.SetLeader(leader);

        leader.Activate();

        Assert.Null(leader.Owner);
        Assert.False(leader.IsDisposed);
        Assert.False(leader.IsRetired);
        if (keepsGroup)
        {
            Assert.Equal(savedGroupId, leader.GroupId);
            Assert.Same(group, leader.Group);
            Assert.Equal(0, group!.Units.IndexOf(leader));
        }
        else
        {
            Assert.Equal(0, leader.GroupId);
            Assert.Null(leader.Group);
            if (group is not null)
            {
                Assert.Equal(-1, group.Units.IndexOf(leader));
            }
        }
    }

    private sealed class MapScope : IDisposable
    {
        private readonly IDisposable _previous = EngineFixture.UseMap(EngineFixture.Engine.StrategicMapOrNull);

        public MapScope()
        {
            Map = new StrategicMap(null, holder: EngineFixture.Engine);
            EngineFixture.SetMap(Map);
        }

        public StrategicMap Map { get; }

        public void Dispose()
        {
            Map.Dispose();
            _previous.Dispose();
        }
    }

    // The load bit is private state of the engine's map loads. The test sets it around Activate and puts the previous value back.
    private sealed class LoadStatus : IDisposable
    {
        private readonly FieldInfo _field = MemberNames.Field(typeof(GameEngine), name: "Status")
            ?? throw new InvalidOperationException("GameEngine has no Status field.");

        private readonly object? _previous;

        public LoadStatus(bool loading)
        {
            _previous = _field.GetValue(EngineFixture.Engine);
            HexSpriteEngineStatuses status = loading ? HexSpriteEngineStatuses.LoadingHsm : HexSpriteEngineStatuses.None;
            _field.SetValue(EngineFixture.Engine, value: status);
        }

        public void Dispose() => _field.SetValue(EngineFixture.Engine, value: _previous);
    }
}
