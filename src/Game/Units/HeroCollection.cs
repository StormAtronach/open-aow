using System.Collections;

using Aow.Engine.Nodes;

using Aow.Game.Magic.Abilities;

using Aow.Rtl;

namespace Aow.Game.Units;

/// <summary>
/// The heroes of a hero list or a hero library, in the holder's child slots and their stored
/// order. The holder checks each hero that enters, routes messages to its heroes and stores them
/// as references. It does not dispose them. This collection reads them typed. A default value has
/// no holder and throws on use, as a missing list does.
/// </summary>
public readonly struct HeroCollection : IReadOnlyList<Hero>
{

    // Each holder admits only heroes (AcceptsChild), so every slot holds a hero or is empty.
    internal HeroCollection(HeroList holder) => Holder = holder;

    internal HeroCollection(HeroLibrary holder) => Holder = holder;

    /// <summary>The list or library that holds the heroes.</summary>
    public ReferenceNode Holder { get; }

    public int Count => Holder.GetCount();

    // The hero in slot index, read as the original reads the list, without a range check. The
    // holder admits only heroes. Another class throws, as the cast did. Null stays null.
    public Hero this[int index] => Holder.GetChild<Hero>(index);

    public IEnumerator<Hero> GetEnumerator()
    {
        for (int index = 0; index < Count; index++)
        {
            yield return this[index];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    // Hero.PAS:2407
    // A caller passes a slot of the list. Another index still reads as null, and a reader that asks
    // for one asks GetHeroOrNull.
    public Hero GetHero(int index) => (index >= 0 && index < Count ? this[index] : null)!;

    /// <summary>The hero in the slot, or null when the list has no such slot.</summary>
    public Hero? GetHeroOrNull(int index) => GetHero(index);

    // Hero.PAS:2395
    public Hero? FindHero(int id) => this.Find(id, match: static (sought, hero) => sought == hero.UnitId);

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override bool Equals(object? obj)
        => throw new NotSupportedException("HeroCollection does not support value equality or identity hashing (issue 417).");

    public override int GetHashCode()
        => throw new NotSupportedException("HeroCollection does not support identity hashing on the game thread (issue 417).");
}
