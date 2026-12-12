using Aow.Engine.Collections;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Abilities.Passive;

namespace Aow.Game.Tests;

/// <summary>
/// The skill points a multi-level ability holds add the cost of each level up to the current one
/// (issue 507). The original adds the cost of the current level once per level.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class MultiLevelSkillPointsTests
{
    // A multi-level ability with costs a test chooses, held at a fixed level.
    private sealed class FixedLevelAbility : MultiLevelAbility
    {
        private readonly int _level;

        public FixedLevelAbility(int level, int[] levelCosts) : base(null, holder: EngineFixture.Engine, abilityId: AbilityId.Vision)
        {
            _level = level;
            LevelCosts.AddRange(levelCosts);
        }

        public override int GetInherentLevel(AbilityOwner? owner) => _level;
    }

    [Fact]
    public void RisingCostsAddEachLevelOnce()
    {
        // Levels 1, 2 and 3 cost 5, 10 and 20. The original reads level 3 three times and gives 60.
        FixedLevelAbility ability = new(level: 3, levelCosts: [0, 5, 10, 20, 40]);

        Assert.Equal(35, ability.GetSkillPoints(null!));
    }

    [Fact]
    public void ALevelWithoutAStoredCostAddsZero()
    {
        FixedLevelAbility ability = new(level: 4, levelCosts: [0, 10]);

        Assert.Equal(10, ability.GetSkillPoints(null!));
    }

    [Fact]
    public void LevelZeroHoldsNoPoints()
    {
        FixedLevelAbility ability = new(level: 0, levelCosts: [0, 5, 10]);

        Assert.Equal(0, ability.GetSkillPoints(null!));
    }

    // The shipped multi-level abilities cost the same at every level, so the original's sum, the
    // current level's cost times the level, equals the sum of each level's cost. Shipped data
    // gives the same skill points before and after the fix.
    [Fact]
    public void ShippedAbilitiesGiveTheOriginalSumAtEveryLevel()
    {
        MultiLevelAbility[] abilities =
        [
            new LeadershipAbility(null, holder: EngineFixture.Engine),
            new TransportAbility(null!, holder: EngineFixture.Engine),
            new VisionAbility(null!, holder: EngineFixture.Engine),
            new MarksmanshipAbility(null!, holder: EngineFixture.Engine),
            new SpellCastingAbility(null!, holder: EngineFixture.Engine),
        ];
        foreach (MultiLevelAbility ability in abilities)
        {
            for (int level = 0; level <= ability.MaxLevel; level++)
            {
                int originalSum = level * ability.LevelCosts.ItemOrDefault(level, defaultValue: 0);
                int levelSum = Enumerable.Range(1, count: level).Sum(i => ability.LevelCosts.ItemOrDefault(i, defaultValue: 0));
                Assert.Equal(originalSum, levelSum);
            }
        }
    }
}
