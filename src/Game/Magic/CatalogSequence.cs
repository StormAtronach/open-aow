namespace Aow.Game.Magic;

/// <summary>
/// One row of a catalog-order sequence. <see cref="Slot"/> is the original index in the mapping array.
/// The name is not this order.
/// </summary>
public readonly record struct CatalogSlot<T>(int Slot, T Entry)
{
    // The synthesized hash would read Entry. A class without its own hash takes an identity hash (issue 417).
    public override int GetHashCode()
        => throw new NotSupportedException("CatalogSlot does not support identity hashing on the game thread (issue 417).");
}

/// <summary>
/// The catalog-order sequence. On the base game it is the current array, holes included.
/// A walk skips a null with the same condition it used before.
/// </summary>
public static class CatalogSequence
{
    /// <summary>Slots from the first entry through the last, holes included.</summary>
    public static IEnumerable<CatalogSlot<T>> Forward<T>(IReadOnlyList<T> entries)
    {
        for (int slot = 0; slot < entries.Count; slot++)
        {
            yield return new(slot, Entry: entries[slot]);
        }
    }

    /// <summary>Slots from the last entry through the first, holes included.</summary>
    public static IEnumerable<CatalogSlot<T>> Reverse<T>(IReadOnlyList<T> entries)
    {
        for (int slot = entries.Count - 1; slot >= 0; slot--)
        {
            yield return new(slot, Entry: entries[slot]);
        }
    }

    /// <summary>
    /// Slots from <paramref name="first"/> through <paramref name="last"/> inclusive.
    /// A slot past the array is a hole.
    /// </summary>
    public static IEnumerable<CatalogSlot<T>> Range<T>(IReadOnlyList<T> entries, int first, int last)
        where T : class?
    {
        for (int slot = first; slot <= last; slot++)
        {
            T entry = (uint)slot < (uint)entries.Count ? entries[slot] : default!;
            yield return new(slot, Entry: entry);
        }
    }
}
