using Aow.Game.Combat;

namespace Aow.Game.Tests;

// AoWTCPCK.dpl TCAI.MultDEV at 0x00414418 calls @IntOver after each imul. Overflow runs the
// swapped order (AoWTC.pas:961 and AoWTC.pas:971). Unchecked C# multiply wraps and skips it.
// A divisor of 1 skips the division, and the handler multiply then stores 1_000_000 or -1_000_000.
// 1_073_741_824 times -2 is int.MinValue, and dividing that by -1 stores 1_000_000.
public sealed class BattleAIScaleDamageEvaluationTests
{
    [Fact]
    public void ScaleDamageEvaluationOverflowUsesTheSwappedOrder()
    {
        using BattleAI battleAi = new(null!);
        Assert.Equal(30, battleAi.ScaleDamageEvaluation(20, multiplier: 3, divider: 2));
        Assert.Equal(10, battleAi.ScaleDamageEvaluation(10, multiplier: 1, divider: 0));
        Assert.Equal(100_000, battleAi.ScaleDamageEvaluation(100_000, multiplier: 100_000, divider: 100_000));
        Assert.Equal(-100_000, battleAi.ScaleDamageEvaluation(-100_000, multiplier: 100_000, divider: 100_000));
        Assert.Equal(1_000_000, battleAi.ScaleDamageEvaluation(1_000_000, multiplier: 1_000_000, divider: 1));
        Assert.Equal(-1_000_000, battleAi.ScaleDamageEvaluation(-1_000_000, multiplier: 1, divider: 1_000_000));
        Assert.Equal(1_000_000, battleAi.ScaleDamageEvaluation(1_073_741_824, multiplier: -2, divider: -1));
    }
}
