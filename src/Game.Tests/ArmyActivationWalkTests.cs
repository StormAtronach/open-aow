using Aow.Game.AI.Groups;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Issue 343. Army.Activate walks from the last unit down, so a reload appends group members in
// reverse. The port copies the units and walks that copy from the first index up. A unit with no
// resource disposes itself during Activate, and the copy still reaches the next unit. The
// emulation switch keeps the descending loop.
[Collection("Engine")]
[EngineState]
public sealed class ArmyActivationWalkTests
{
    [Fact]
    public void SwitchOffActivatesArmyUnitsInAscendingGroupOrder()
        => AssertOrder(emulate: false, disposeMiddle: false, expected: [11, 22, 33]);

    [Fact]
    public void SwitchOnActivatesArmyUnitsInDescendingGroupOrder()
        => AssertOrder(emulate: true, disposeMiddle: false, expected: [33, 22, 11]);

    [Fact]
    public void SwitchOffStillActivatesTheUnitAfterADisposedUnit()
        => AssertOrder(emulate: false, disposeMiddle: true, expected: [11, 33]);

    [Fact]
    public void SwitchOnKeepsDescendingOrderWhenAUnitDisposesItself()
        => AssertOrder(emulate: true, disposeMiddle: true, expected: [33, 11]);

    private static void AssertOrder(bool emulate, bool disposeMiddle, int[] expected)
    {
        const int groupId = 7;
        using EmulatedOriginalBugs emulation = new(isOn: emulate);
        using UnitResource resource = new(null) { Holder = EngineFixture.Engine };
        using MapScope scope = new();
        StrategicMap map = scope.Map;
        Player player = map.Players[PlayerId.Player1];
        AIGroupManager manager = map.AIGroupManager ?? throw new InvalidOperationException("The map has no AI group manager.");
        UnitControl control = map.UnitControl ?? throw new InvalidOperationException("The map has no unit control.");
        AIGroup group = new(null)
        {
            Holder = EngineFixture.Engine,
            GroupId = groupId,
            Player = player.PlayerIndex,
        };
        _ = manager.AddChild(group);
        Army army = new(null)
        {
            Holder = EngineFixture.Engine,
            Player = player.PlayerIndex,
        };
        Unit first = AddUnit(army, unitId: 11, groupId: groupId, resource: resource);
        Unit middle = AddUnit(army, unitId: 22, groupId: groupId, resource: disposeMiddle ? null : resource);
        Unit last = AddUnit(army, unitId: 33, groupId: groupId, resource: resource);
        // An editing map skips the race-relation lookup in Troop.Changed. That lookup is not this walk.
        map.Status |= HexSpriteMapStatuses.Editting;
        // Hold the post-activation army update. It sorts the army and reads vision, which this fixture does not build.
        army.LockChanged();

        army.Activate();

        Assert.Equal(expected, actual: GroupIds(group));
        Assert.Equal(expected, actual: ControlIds(control));
        Assert.True(first.UnitStatus.Contains(UnitStatuses.Activated));
        Assert.True(last.UnitStatus.Contains(UnitStatuses.Activated));
        if (disposeMiddle)
        {
            Assert.True(middle.IsDisposed);
        }
        else
        {
            Assert.True(middle.UnitStatus.Contains(UnitStatuses.Activated));
            Assert.False(middle.IsDisposed);
        }
    }

    private static Unit AddUnit(Army army, int unitId, int groupId, UnitResource? resource)
    {
        Unit unit = new(null)
        {
            Holder = EngineFixture.Engine,
            UnitId = unitId,
            GroupId = groupId,
            UnitResource = resource,
        };
        _ = army.AddChild(unit);
        return unit;
    }

    private static int[] GroupIds(AIGroup group)
    {
        int[] ids = new int[group.Units.Count];
        for (int index = 0; index < ids.Length; index++)
        {
            ids[index] = group.Units[index].UnitId;
        }

        return ids;
    }

    private static int[] ControlIds(UnitControl control)
    {
        int[] ids = new int[control.GetCount()];
        for (int index = 0; index < ids.Length; index++)
        {
            ids[index] = control[index].UnitId;
        }

        return ids;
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
}
