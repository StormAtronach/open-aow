using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;

namespace Aow.Game.Magic.Spells;

/// <summary>
/// The test that Call Hero, Animate Hero and Resurrect Hero share: a hero comes only when a hex near the
/// caster can take him (deviations.md section 140). The original casts without the test and faults halfway.
/// </summary>
internal static class HeroArrival
{
    /// <summary>The hero arrives as an independent army of his own, on the nearest hex that can take him.</summary>
    internal const UnitPlaceModes PlaceMode = UnitPlaceModes.ScanArea | UnitPlaceModes.CreateNewArmy;

    /// <summary>Whether a hex near the caster can take the hero.</summary>
    internal static bool HasRoom(Hero hero, Troop source)
    {
        MapCoordinate location = source.GetLocation();
        return location != MapCoordinate.None
            && hero.CanPlaceNear(location.X, location.Y, L: location.MapLevel, player: PlayerId.Independent, mode: PlaceMode);
    }

    /// <summary>
    /// The dead heroes that a player of this strength can get back, and whether the ones without a hex near the
    /// caster are left out. The caller disposes the list.
    /// </summary>
    internal static HeroList ListDeadHeroes(Spell spell, Troop source, bool withRoomOnly)
    {
        StrategicMap strategicMap = spell.GetEngine().StrategicMap;
        HeroList heroes = new(null) { Holder = spell.CreationHolder() };
        strategicMap.HeroControl.ListDeadHeroes(heroes);
        int levelMaximum = strategicMap.Players.GetPlayers(source.Player).BaseHeroJoinLevel + 2;
        for (int i = heroes.Count - 1; i >= 0; i--)
        {
            Hero hero = heroes.GetHero(i);
            if (hero is Leader || hero.GetLevel() > levelMaximum || (withRoomOnly && !HasRoom(hero, source)))
            {
                _ = heroes.RemoveChild(hero);
            }
        }

        return heroes;
    }

    /// <summary>
    /// Whether a dead hero can come back near the caster. With no hero to come back the answer is yes, and the
    /// spell then says that nobody answers.
    /// </summary>
    internal static bool CanReturn(Spell spell, Troop source, ref string messageText)
    {
        using HeroList heroes = ListDeadHeroes(spell, source, withRoomOnly: false);
        bool canReturn = heroes.Count == 0 || heroes.Heroes.Any(hero => HasRoom(hero, source));
        if (!canReturn)
        {
            messageText = NoRoomText(spell);
        }

        return canReturn;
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

    internal static string NoRoomText(Spell spell)
        => AbilityRules.TranslateResourceString(spell.GetEngine(), S: GameText.NoSummonLocationFoundText);
}
