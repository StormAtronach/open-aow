using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;

namespace Aow.Game.Invariants.Rules;

/// <summary>
/// A unit in a map army or a site army (exploration site defenders or dungeon prisoners) has at
/// least one hit point and at most its hits (Unit.PAS:1945 and Hero.PAS:854 clamp every write). A
/// unit at zero is dead and leaves its army. Under <see cref="InvariantWorld.EmulateOriginalBugs"/>,
/// the upper bound is waived for stale values loaded from shipped maps (deviations.md, issue 404).
/// </summary>
public sealed class HitPointsRule : InvariantRule
{
    public override string Name => "hit-points";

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

            int hitPoints = troop.GetHitPoints();
            int hits = troop.GetHits();
            if (hitPoints < 1 || (!world.EmulateOriginalBugs && hitPoints > hits))
            {
                yield return Violation(world, key: $"u{troop.UnitId}", subject: troop, message: $"has {hitPoints} hit points of {hits}");
            }
        }
    }
}
