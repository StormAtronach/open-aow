#nullable disable warnings
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// The storage streams store combat data through the tree and the engine's classes since issue 185
// PE-3-i part 4, so these tests share the engine fixture with the others that change its state.
[Collection("Engine")]
[EngineState]
public sealed class CombatDataTests
{
    private sealed class ObservedNode() : OwningNode(null!)
    {
        internal int DestroyCount { get; private set; }

        public override void Dispose()
        {
            DestroyCount++;
            base.Dispose();
        }
    }

    private sealed class ObservedChild(CustomNode owner) : CombatObject(owner)
    {
        internal int DestroyCount { get; private set; }

        public override void Dispose()
        {
            DestroyCount++;
            base.Dispose();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DestroyFreesCombatObjectsAndBothLists(bool countCalls)
    {
        CombatData data = new(null) { Holder = EngineFixture.Engine };
        if (countCalls)
        {
            data.CombatObjects?.Dispose();
            data.CombatObjects = new ObservedNode();
        }
        OwningNode node = data.CombatObjects;
        List<byte> defeated = data.DefeatedLeaders;
        List<byte> involved = data.InvolvedLeaders;
        ObservedChild child = new(node);
        defeated.Add(3);
        involved.Add(4);
        Assert.Same(child, Assert.Single(((IOwner)node).Children.Cast<object>()));
        data.Dispose();
        Assert.Equal(1, child.DestroyCount);
        Assert.Null(child.Owner);
        Assert.Equal(0, node.Count);
        Assert.Empty(defeated);
        Assert.Empty(involved);
        if (countCalls)
        {
            Assert.Equal(1, ((ObservedNode)node).DestroyCount);
        }
    }

    private static byte[] Save(CombatData data) => EngineFixture.Engine.WriteObjectImage(data, progress: null, classTable: "game");

    [Fact]
    public void BinaryStateMatchesBeforeTypedFieldsAndRoundTrips()
    {
        CombatData data = new(null)
        {
            Holder = EngineFixture.Engine,
            Location = new MapCoordinate(12, 34, 2),
            AttackerLocation = new MapCoordinate(9, 8, 1),
            AttackerPlayer = -1,
            DefenderPlayer = 3,
            Round = 7,
            Header = "Combat",
            WallType = 2,
            WallBreached = true
        };
        data.DefeatedLeaders.Add(3);
        data.DefeatedLeaders.Add(5);
        data.TurnOrder.Add(2);
        data.TurnOrder.Add(1);
        data.InvolvedLeaders.Add(4);
        try
        {
            byte[] before = Save(data);
            // Captured through the original writer before the object fields were typed.
            Assert.Equal(Convert.FromHexString(
                "010000140A000B040C080D0C0E0E0F0F1010111112151319141D15211628172C183019341A3B1B421C431D43" +
                "0C00000022000000020000000000FF03000700000001010000010100000101000006436F6D62617409000000" +
                "0800000001000000000200000003050002000000020102000100000004"), before);
            using CombatData loaded = new(null) { Holder = EngineFixture.Engine };
            EngineFixture.Engine.ReadObjectImage(before, objectValue: loaded, progress: null, classTable: "game");
            Assert.Equal(before, Save(loaded));
        }
        finally
        {
            data.Dispose();
        }
    }
}
