using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;

namespace Aow.Game.Invariants.Rules;

/// <summary>
/// A unit in a map army or a site army (exploration site defenders or dungeon prisoners) has no
/// fewer than zero move points and no more than its moves (Unit.PAS:1937 clamps both bounds for
/// units, Hero.PAS:845 clamps the upper bound for heroes and the move-point spending clamp at
/// Troop.cs:638 holds the lower bound at zero). Under
/// <see cref="InvariantWorld.EmulateOriginalBugs"/>, the upper bound is waived for stale values
/// loaded from shipped maps (deviations.md, issue 404).
/// </summary>
public sealed class MovePointsRule : InvariantRule
{
    public override string Name => "move-points";

    public override IEnumerable<InvariantViolation> Check(InvariantWorld world)
    {
        foreach ((MapField _, ArmyHexSprite sprite) in world.ArmySprites)
        {
            if (sprite.Army is not Army army)
            {
                continue;
            }

            foreach (InvariantViolation violation in CheckArmy(world, army: army))
            {
                yield return violation;
            }
        }

        foreach ((Structure _, Army army) in world.SiteArmies)
        {
            foreach (InvariantViolation violation in CheckArmy(world, army: army))
            {
                yield return violation;
            }
        }
    }

    private IEnumerable<InvariantViolation> CheckArmy(InvariantWorld world, Army army)
    {
        if (army.IsDisposed)
        {
            yield break;
        }

        int count = army.Count;
        for (int i = 0; i < count; i++)
        {
            if (army.GetChild(i) is not Troop troop)
            {
                continue;
            }

            if (troop is Unit { UnitResource: null } or Hero { HeroResource: null })
            {
                continue;
            }

            int movePoints = troop.GetMovePoints();
            int moves = troop.Moves;
            if (movePoints < 0 || (!world.EmulateOriginalBugs && movePoints > moves))
            {
                yield return Violation(world, key: $"u{troop.UnitId}", subject: troop, message: $"has {movePoints} move points of {moves}");
            }
        }
    }
}
