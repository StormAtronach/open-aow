using System.Reflection;
using Aow.Game.AI.Groups;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Issue 343. A load attach calls ValidateEmpty, and that call releases an empty group. Continuous
// play still holds the group. The port skips the call while a map loads. The emulation switch keeps it.
[Collection("Engine")]
[EngineState]
public sealed class EmptyAIGroupLoadTests
{
    [Fact]
    public void LoadKeepsAnEmptyGroup()
        => AssertRelease(emulate: false, loading: true, released: false);

    [Fact]
    public void LoadReleasesAnEmptyGroupWhenEmulating()
        => AssertRelease(emulate: true, loading: true, released: true);

    [Fact]
    public void PlayReleasesAnEmptyGroup()
        => AssertRelease(emulate: false, loading: false, released: true);

    [Fact]
    public void AddUnitAfterLoadKeepsTheReferenceCountAtOne()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using MapScope scope = new();
        using LoadStatus status = new(loading: true);
        AIGroup group = Attach();
        Unit unit = new(null)
        {
            Holder = EngineFixture.Engine,
            UnitId = 11,
        };

        Assert.True(group.AddUnit(unit));

        Assert.Equal(1, RefCount(group));
        Assert.False(group.Status.Contains(AIGroupStatuses.Empty));
        Assert.True(group.Status.Contains(AIGroupStatuses.Activated));
        Troop troop = Assert.Single(group.Units);
        Assert.Equal(11, troop.UnitId);
        Assert.True(Listed(scope.Map, group));
    }

    [Fact]
    public void DeleteUnitAfterLoadStillReleasesTheGroup()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using MapScope scope = new();
        using LoadStatus status = new(loading: true);
        AIGroup group = Attach();
        Unit unit = new(null)
        {
            Holder = EngineFixture.Engine,
            UnitId = 11,
        };
        Assert.True(group.AddUnit(unit));

        Assert.True(group.DeleteUnit(unit));

        Assert.Equal(0, RefCount(group));
        Assert.True(group.Status.Contains(AIGroupStatuses.Empty));
        Assert.False(Listed(scope.Map, group));
    }

    private static void AssertRelease(bool emulate, bool loading, bool released)
    {
        using EmulatedOriginalBugs emulation = new(isOn: emulate);
        using MapScope scope = new();
        using LoadStatus status = new(loading);
        AIGroup group = Attach();

        Assert.Equal(released ? 0 : 1, RefCount(group));
        Assert.Equal(released, actual: group.Status.Contains(AIGroupStatuses.Empty));
        Assert.Equal(!released, actual: Listed(scope.Map, group));
        if (!released)
        {
            Assert.True(group.Status.Contains(AIGroupStatuses.Activated));
            Assert.False(group.Status.Contains(AIGroupStatuses.Empty));
        }
    }

    private static AIGroup Attach()
    {
        AIGroup group = new(null)
        {
            Holder = EngineFixture.Engine,
            GroupId = 41,
            Player = PlayerId.Player1,
        };
        group.AttachToEngineAfterChildren(EngineFixture.Engine);
        return group;
    }

    private static bool Listed(StrategicMap map, AIGroup group)
    {
        Player player = map.Players.GetPlayers(PlayerId.Player1) ?? throw new InvalidOperationException("Player 1 is missing.");
        return player.AIGroups.FindChildIndex(group) != -1;
    }

    private static int RefCount(AIGroup group)
        => (int)(MemberNames.Field(typeof(AIGroup), name: "_refCount")?.GetValue(group)
            ?? throw new InvalidOperationException("AIGroup has no reference count."));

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

    // The load bit is private state of the engine's map loads. The test sets it around the attach and puts the previous value back.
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
