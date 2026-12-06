#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Game.Magic.Abilities;
using Aow.Game.World.Map;

namespace Aow.Game.Units;

public sealed class HeroList(CustomNode owner) : ReferenceNode(owner), IChildList<Hero>, IHeroHolder
{
    // The hero in slot index, without a range check.
    public Hero this[int index] => Heroes[index];

    protected sealed override bool AcceptsChild(EngineObject child) => child is Hero;

    // A hero with no live holder ends with the list. Release no longer disposes it.
    // An army, a battle, a holder pin, or another hero list that still uses the hero keeps it.
    // This list is not a holder. An open operation pin defers the dispose until that pin ends.
    public override void Clear()
    {
        while (Count > 0)
        {
            EngineObject child = GetChild(Count - 1);
            if (child is Hero hero && !hero.IsDisposed && !HasLiveHolder(hero, listBeingCleared: this))
            {
                if (hero.Registered)
                {
                    GameEngine engine = hero.GetEngine();
                    HeroControl control = engine?.StrategicMap?.HeroControl;
                    if (control is not null && ReferenceEquals(control.Heroes, this))
                    {
                        control.UnregisterHero(hero);
                    }
                    else if (control is null)
                    {
                        hero.Registered = false;
                    }
                }

                hero.RetireForLeavePlay();
            }

            if (Count > 0 && ReferenceEquals(GetChild(Count - 1), child))
            {
                // A disposed hero stays on this list. Release rejects a disposed troop.
                _ = child is Hero { IsDisposed: true } ? DropChild(child) : RemoveChild(child);
            }
        }
    }

    // True when some holder other than the node being cleared still uses the hero.
    // A null node means every list counts. An operation pin is not a holder.
    // An engine pack hero library counts, except the library being cleared.
    internal static bool HasLiveHolder(Hero hero, ReferenceNode listBeingCleared)
        => (hero.Owner is not null && !ReferenceEquals(hero.Owner, listBeingCleared))
            || hero.IsHeldByBattle
            || hero.HasHolderPin
            || ListedOnAnotherHeroList(hero, listBeingCleared: listBeingCleared);

    private static bool ListedOnAnotherHeroList(Hero hero, ReferenceNode listBeingCleared)
    {
        GameEngine engine = hero.GetEngine();
        if (engine is null)
        {
            return false;
        }

        if (ListedInEngineLibraries(engine, hero: hero, listBeingCleared: listBeingCleared))
        {
            return true;
        }

        StrategicMap map = engine.StrategicMap;
        if (map is null)
        {
            return false;
        }

        if (map.HeroControl is { } control && !ReferenceEquals(control.Heroes, listBeingCleared) && control.IndexOf(hero) >= 0)
        {
            return true;
        }

        if (map.Players is { } players)
        {
            for (int i = 0; i < players.Count; i++)
            {
                HeroList heroes = players[i].Heroes;
                if (!ReferenceEquals(heroes, listBeingCleared) && heroes.IndexOfChild(hero) >= 0)
                {
                    return true;
                }
            }
        }

        HeroList campaignHeroes = engine.Campaign?.TransferSettings.Heroes;
        return campaignHeroes is not null && !ReferenceEquals(campaignHeroes, listBeingCleared) && campaignHeroes.IndexOfChild(hero) >= 0;
    }

    // SystemLibrary is also stored as a child after ReadUserLibraries. The scan visits it once.
    private static bool ListedInEngineLibraries(GameEngine engine, Hero hero, ReferenceNode listBeingCleared)
    {
        HeroLibraryManager libraries = engine.GamePack?.HeroLibraries;
        if (libraries is null)
        {
            return false;
        }

        if (ListedInLibrary(libraries.SystemLibrary, hero: hero, listBeingCleared: listBeingCleared))
        {
            return true;
        }

        for (int i = 0; i < libraries.GetCount(); i++)
        {
            HeroLibrary library = libraries[i];
            if (ReferenceEquals(library, libraries.SystemLibrary))
            {
                continue;
            }

            if (ListedInLibrary(library, hero: hero, listBeingCleared: listBeingCleared))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ListedInLibrary(HeroLibrary library, Hero hero, ReferenceNode listBeingCleared)
        => library is not null && !ReferenceEquals(library, listBeingCleared) && library.IndexOfChild(hero) >= 0;

    int IChildSink<Hero>.AddChild(Hero child) => AddChild(child);

    /// <summary>The heroes of this list, in their stored order.</summary>
    public HeroCollection Heroes => new(this);

    // Hero.PAS:2395
    public Hero FindHero(int id) => Heroes.FindHero(id);

    // Hero.PAS:2407
    public Hero GetHero(int index) => Heroes.GetHero(index);
}
