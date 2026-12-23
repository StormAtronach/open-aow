using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;

namespace Aow.Game.Tests;

// AoWTCPCK.dpl TCAI.EvalPath at 0x00414da8. The try at 0x0041505c multiplies Value by Chance
// and calls @IntOver. The handler at 0x00415082 divides first (AoWTC.pas:1115 and AoWTC.pas:1118).
// A shot that starts and ends on one hex adds no obstacles, so Chance stays 100.
public sealed class BattleAIEvalPathOverflowTests
{
    [Fact]
    public void EvalPathOverflowWithFullChanceKeepsTheValue()
        => AssertPath(100_000_000, expectedValue: 100_000_000, expectedBlocked: 0);

    [Fact]
    public void EvalPathOverflowWithFullChanceKeepsANegativeValue()
        => AssertPath(-100_000_000, expectedValue: -100_000_000, expectedBlocked: 0);

    [Fact]
    public void EvalPathFullChanceKeepsAValueTheDivideFirstArmTruncates()
        => AssertPath(40, expectedValue: 40, expectedBlocked: 0);

    private static void AssertPath(int value, int expectedValue, int expectedBlocked)
    {
        using EngineObject creator = new(null);
        using TacticalBattleUnit unit = new(null);
        using BattleAI battleAi = new(creator);
        int blocked = battleAi.EvalPath(
            ref value,
            ignore: null!,
            ability: AbilityId.Archery,
            spell: null,
            sourceX: 2,
            sourceY: 3,
            targetX: 2,
            targetY: 3,
            hitWalls: false,
            unit: unit,
            ignoreWall: null);
        Assert.Equal(expectedValue, value);
        Assert.Equal(expectedBlocked, blocked);
    }
}
