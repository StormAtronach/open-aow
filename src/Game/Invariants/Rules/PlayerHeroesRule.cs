using Aow.Engine.Nodes;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;

namespace Aow.Game.Invariants.Rules;

/// <summary>
/// A player's hero list holds each placed activated hero of that player once, with a holder, and
/// only heroes of that player (Hero.PAS:933, 964 and 993). Independent heroes (slot 0) are
/// excluded from the reverse check because MakeHeroEmerge (Player.PAS:793) places an already
/// activated Independent pool hero without adding it to player 0's list.
/// </summary>
public sealed class PlayerHeroesRule : InvariantRule
{
    public override string Name => "player-heroes";

    public override bool IsCheap => true;

    public override IEnumerable<InvariantViolation> Check(InvariantWorld world)
    {
        KeyedReferenceSet<int, Hero> listed = new();
        List<(int Slot, Hero Hero)> toVerify = [];
        for (int slot = 0; slot < world.Players.Count; slot++)
        {
            Player player = world.Players[slot];
            HeroList heroes = player.Heroes;
            int count = heroes.GetCount();
            for (int i = 0; i < count; i++)
            {
                EngineObject? child = heroes.GetChild(i);
                if (child is not Hero hero)
                {
                    string description = child is null ? "no hero" : $"a {child.GetType().Name}";
                    yield return Violation(world, key: $"slot:p{slot}:i{i}", subject: player, message: $"holds {description} in slot {i} of its hero list");
                }
                else if (!listed.Add(hero.UnitId, value: hero))
                {
                    yield return Violation(world, key: $"dup:u{hero.UnitId}", subject: hero, message: $"is in the hero list of player {slot} twice or in a second hero list");
                }
                else if (hero.Player != PlayerId.FromInt32(slot))
                {
                    yield return Violation(world, key: $"player:u{hero.UnitId}", subject: hero, message: $"belongs to player {Describe(hero.Player)} and is in the hero list of player {slot}");
                }
                else if (hero.Owner is null && hero is not Leader)
                {
                    yield return Violation(world, key: $"no-holder:u{hero.UnitId}", subject: hero, message: $"is in the hero list of player {slot} and has no holder");
                }
                else
                {
                    toVerify.Add((slot, hero));
                }
            }
        }

        if (world.HeroControl is not HeroControl control)
        {
            yield break;
        }

        List<InvariantViolation>? missing = null;
        for (int i = 0; i < control.GetCount(); i++)
        {
            if (control.GetRawChild(i) is Hero hero
                && !listed.TryMark(hero.UnitId, value: hero)
                && hero.UnitStatus.Contains(UnitStatuses.Activated)
                && hero.Owner is not null
                && hero.Player is PlayerId player
                && player != PlayerId.Independent
                && player.Index < world.Players.Count)
            {
                missing ??= [];
                missing.Add(Violation(world, key: $"missing:u{hero.UnitId}", subject: hero, message: $"is activated for player {player} and not in that player's hero list"));
            }
        }

        foreach ((int slot, Hero hero) in toVerify)
        {
            if (!listed.IsMarked(hero.UnitId, value: hero))
            {
                yield return Violation(world, key: $"unregistered:u{hero.UnitId}", subject: hero, message: $"is in the hero list of player {slot} and is not registered in the hero registry");
            }
        }

        if (missing is not null)
        {
            foreach (InvariantViolation violation in missing)
            {
                yield return violation;
            }
        }
    }
}
