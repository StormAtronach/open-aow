using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;

namespace Aow.Game.Magic.Spells;

/// <summary>
/// What Call Hero, Animate Hero and Resurrect Hero share: a hero comes only when a hex near the caster can take
/// him (deviations.md section 140). The original casts without the test and faults halfway.
/// </summary>
internal static class HeroArrival
{
    // The hero arrives as an independent army of his own, on the nearest hex that can take him.
    private const UnitPlaceModes PlaceMode = UnitPlaceModes.ScanArea | UnitPlaceModes.CreateNewArmy;

    /// <summary>
    /// The wanted heroes that a hex near the caster can take, the last listed first. The list is empty when no hero
    /// is wanted. It is null when there are wanted heroes and no hex takes one of them, and the spell is refused.
    /// </summary>
    internal static List<Hero>? ListWithRoom(Spell spell, Troop source, Predicate<Hero> isWanted)
    {
        MapCoordinate location = source.GetLocation();
        HeroControl control = spell.GetEngine().StrategicMap.HeroControl;
        List<Hero> heroes = [];
        bool isRefused = false;
        for (int i = control.GetCount() - 1; i >= 0; i--)
        {
            Hero hero = control[i];
            if (isWanted(hero))
            {
                if (location != MapCoordinate.None && hero.CanPlaceNear(location.X, location.Y, L: location.MapLevel, player: PlayerId.Independent, mode: PlaceMode))
                {
                    heroes.Add(hero);
                }
                else
                {
                    isRefused = true;
                }
            }
        }

        return isRefused && heroes.Count == 0 ? null : heroes;
    }

    /// <summary>
    /// The dead heroes that can come back to the caster's player. Leaders and heroes far above the player's level
    /// do not come.
    /// </summary>
    internal static List<Hero>? ListDeadWithRoom(Spell spell, Troop source)
    {
        int levelMaximum = spell.GetEngine().StrategicMap.Players.GetPlayers(source.Player).BaseHeroJoinLevel + 2;
        return ListWithRoom(spell, source, isWanted: hero => hero.HeroStatus.Contains(HeroStatuses.Died) && hero is not Leader && hero.GetLevel() <= levelMaximum);
    }

    /// <summary>Places a hero that the list with room named. The placing takes the first hex that the list found.</summary>
    internal static ArmyHexSprite Place(Hero hero, Troop source)
    {
        MapCoordinate location = source.GetLocation();
        return hero.Place(location.X, location.Y, L: location.MapLevel, player: PlayerId.Independent, mode: PlaceMode)
            ?? throw new InvalidOperationException("The free hex near the caster refused the hero.");
    }

    /// <summary>Gives the reason of a refusal when no hex takes a hero.</summary>
    internal static bool Allows(Spell spell, List<Hero>? heroes, ref string messageText)
    {
        if (heroes is null)
        {
            messageText = NoRoomText(spell);
        }

        return heroes is not null;
    }

    /// <summary>Tells the caster's player that no hex can take the hero.</summary>
    internal static void ShowNoRoom(Spell spell, Troop source)
    {
        StrategicMap strategicMap = spell.GetEngine().StrategicMap;
        if (strategicMap.SeatedPlayer == source.Player)
        {
            strategicMap.ShowMessage(NoRoomText(spell));
        }
    }

    private static string NoRoomText(Spell spell)
        => AbilityRules.TranslateResourceString(spell.GetEngine(), S: GameText.NoSummonLocationFoundText);
}
