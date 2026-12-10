namespace Aow.Engine.Collections;

/// <summary>
/// Key search for <see cref="OrderedSet{T, TKey}"/> and <see cref="ImmutableOrderedSet{T, TKey}"/>.
/// Comparison is <see cref="IComparable{T}.CompareTo"/> on the keys. This type does not call
/// <see cref="object.Equals(object)"/>.
/// </summary>
internal static class StableKeyOrder
{
    /// <summary>
    /// The index of the stored entry whose key compares equal to <paramref name="probe"/>, or the
    /// complement of the index where that key belongs.
    /// </summary>
    internal static int Find<T, TKey>(ReadOnlySpan<StoredEntry<T, TKey>> entries, TKey probe)
        where TKey : IComparable<TKey>
        => entries.BinarySearch(new StoredEntry<T, TKey>.Probe(probe));

    /// <summary>True when a key of <paramref name="sortedKeys"/> compares equal to <paramref name="probe"/>.</summary>
    internal static bool Contains<TKey>(ReadOnlySpan<TKey> sortedKeys, TKey probe)
        where TKey : IComparable<TKey>
        => sortedKeys.BinarySearch(probe) >= 0;

    /// <summary>The keys of <paramref name="items"/>, each read once now, in key order.</summary>
    internal static TKey[] SortedProbeKeys<T, TKey>(IEnumerable<T> items)
        where T : IStableOrdered<TKey>
        where TKey : IComparable<TKey>
    {
        List<TKey> keys = [];
        foreach (T item in items)
        {
            keys.Add(ReadKey<T, TKey>(item));
        }

        TKey[] sorted = [.. keys];
        Array.Sort(sorted, comparison: static (left, right) => left.CompareTo(right));
        return sorted;
    }

    /// <summary>The key of <paramref name="item"/>, read now. Neither the item nor its key is null.</summary>
    internal static TKey ReadKey<T, TKey>(T item)
        where T : IStableOrdered<TKey>
        where TKey : IComparable<TKey>
    {
        ArgumentNullException.ThrowIfNull(item);
        TKey key = item.StableKey;
        ArgumentNullException.ThrowIfNull(key);
        return key;
    }
}
