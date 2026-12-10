using System.Collections;

namespace Aow.Engine.Collections;

/// <summary>
/// An immutable set with the order and membership of <see cref="OrderedSet{T, TKey}"/>.
/// <see cref="Empty"/> is the one empty instance of a closed element and key.
/// Add and Remove return a new instance when the contents change, and the same instance when they do not.
/// A field that holds this set is initialized to <see cref="Empty"/>, because an unset field is null.
/// Contains is a binary search, logarithmic in the count.
/// Add and Remove copy the array, linear in the count.
/// Enumeration walks the array in key order, linear in the count. The array never changes, so an
/// enumeration never meets a change.
/// </summary>
/// <typeparam name="T">The element. It declares its order through <see cref="IStableOrdered{TKey}"/>.</typeparam>
/// <typeparam name="TKey">The stored key. It is a total order.</typeparam>
public sealed class ImmutableOrderedSet<T, TKey> : IReadOnlySet<T>
    where T : IStableOrdered<TKey>
    where TKey : IComparable<TKey>
{
    /// <summary>The empty set. Every empty result of this closed type is this instance.</summary>
    public static ImmutableOrderedSet<T, TKey> Empty { get; } = new([]);

    private readonly StoredEntry<T, TKey>[] _entries;

    private ImmutableOrderedSet(StoredEntry<T, TKey>[] entries) => _entries = entries;

    /// <summary>The number of elements.</summary>
    public int Count => _entries.Length;

    /// <summary>
    /// Returns a set that also contains <paramref name="item"/> when its key is new.
    /// The stored element stays when the keys compare equal, and this instance is returned.
    /// </summary>
    public ImmutableOrderedSet<T, TKey> Add(T item)
    {
        TKey key = StableKeyOrder.ReadKey<T, TKey>(item);
        int index = Find(key);
        return index >= 0 ? this : InsertAt(index: ~index, entry: new StoredEntry<T, TKey>(key, element: item));
    }

    /// <summary>
    /// Returns a set without the element whose stored key compares equal to the probe key read now.
    /// Returns this instance when the key is absent, and <see cref="Empty"/> when the last element leaves.
    /// </summary>
    public ImmutableOrderedSet<T, TKey> Remove(T item)
    {
        int index = Find(StableKeyOrder.ReadKey<T, TKey>(item));
        return index < 0 ? this : RemoveAt(index);
    }

    /// <summary>True when a stored key compares equal to the probe key read now.</summary>
    public bool Contains(T item) => Find(StableKeyOrder.ReadKey<T, TKey>(item)) >= 0;

    /// <summary>True when every stored key compares equal to some probe key.</summary>
    public bool IsSubsetOf(IEnumerable<T> other) => Stored().IsSubsetOf(other);

    /// <summary>True when every stored key compares equal to some probe key and a probe key is new.</summary>
    public bool IsProperSubsetOf(IEnumerable<T> other) => Stored().IsProperSubsetOf(other);

    /// <summary>True when every probe key compares equal to a stored key.</summary>
    public bool IsSupersetOf(IEnumerable<T> other) => Stored().IsSupersetOf(other);

    /// <summary>True when every probe key compares equal to a stored key and a stored key is absent from the probes.</summary>
    public bool IsProperSupersetOf(IEnumerable<T> other) => Stored().IsProperSupersetOf(other);

    /// <summary>True when some stored key compares equal to a probe key.</summary>
    public bool Overlaps(IEnumerable<T> other) => Stored().Overlaps(other);

    /// <summary>True when the stored keys and the probe keys are the same keys.</summary>
    public bool SetEquals(IEnumerable<T> other) => Stored().SetEquals(other);

    /// <summary>The elements in stored-key order.</summary>
    public IEnumerator<T> GetEnumerator()
    {
        foreach (StoredEntry<T, TKey> entry in _entries)
        {
            yield return entry.Element;
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    // A mutable set over the same stored keys and elements. A changed element key cannot move it.
    private OrderedSet<T, TKey> Stored() => OrderedSet<T, TKey>.FromSorted(_entries);

    private int Find(TKey key) => StableKeyOrder.Find(_entries, probe: key);

    private ImmutableOrderedSet<T, TKey> InsertAt(int index, StoredEntry<T, TKey> entry)
    {
        StoredEntry<T, TKey>[] entries = new StoredEntry<T, TKey>[_entries.Length + 1];
        Array.Copy(_entries, destinationArray: entries, length: index);
        entries[index] = entry;
        Array.Copy(_entries, sourceIndex: index, destinationArray: entries, destinationIndex: index + 1, length: _entries.Length - index);
        return new ImmutableOrderedSet<T, TKey>(entries);
    }

    private ImmutableOrderedSet<T, TKey> RemoveAt(int index)
    {
        if (_entries.Length == 1)
        {
            return Empty;
        }

        StoredEntry<T, TKey>[] entries = new StoredEntry<T, TKey>[_entries.Length - 1];
        Array.Copy(_entries, destinationArray: entries, length: index);
        Array.Copy(_entries, sourceIndex: index + 1, destinationArray: entries, destinationIndex: index, length: _entries.Length - index - 1);
        return new ImmutableOrderedSet<T, TKey>(entries);
    }
}
