using Aow.Engine.Nodes;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;

namespace Aow.Game.Invariants.Rules;

/// <summary>
/// A registered unit has a holder that holds it: an army, a unit list, or the hero registry for a
/// dead hero, an unplaced pool hero not in any player's active hero list, or an unplaced player
/// leader (Hero.PAS:885, 964, 982, 2495 and 2932, Player.PAS:748). A living non-leader hero in a
/// player's active hero list with no holder breaks this rule.
/// </summary>
public sealed class UnitHolderRule : InvariantRule
{
    public override string Name => "unit-holder";

    public override bool IsCheap => true;

    public override IEnumerable<InvariantViolation> Check(InvariantWorld world)
    {
        if (world.UnitControl is not UnitControl control)
        {
            yield break;
        }

        for (int i = 0; i < control.Units.Count; i++)
        {
            if (control.Units[i] is not Troop troop)
            {
                continue;
            }

            if (troop.Owner is not CustomNode holder)
            {
                if (troop is Hero { Registered: true } hero
                    && world.HeroControl is HeroControl heroes
                    && heroes.IndexOf(hero) != -1
                    && (hero is Leader || !IsInPlayerHeroList(world, hero: hero)))
                {
                    continue;
                }

                yield return Violation(world, key: $"no-holder:u{troop.UnitId}", subject: troop, message: "is registered and has no holder");
            }
            else if (holder is ObservableNode { IsDisposed: true })
            {
                yield return Violation(world, key: $"disposed-holder:u{troop.UnitId}", subject: troop, message: $"is registered, and its holder {holder} is disposed");
            }
            else if (holder.FindChildIndex(troop) == -1)
            {
                yield return Violation(world, key: $"missing-from-holder:u{troop.UnitId}", subject: troop, message: $"is registered, and its holder {holder} does not hold it");
            }
        }
    }

    private static bool IsInPlayerHeroList(InvariantWorld world, Hero hero)
    {
        foreach (Player player in world.Players)
        {
            int count = player.Heroes.GetCount();
            for (int i = 0; i < count; i++)
            {
                if (ReferenceEquals(player.Heroes.GetChild(i), hero))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
