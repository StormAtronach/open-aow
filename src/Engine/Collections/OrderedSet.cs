using System.Collections;
using System.Runtime.InteropServices;

namespace Aow.Engine.Collections;

/// <summary>
/// A mutable set ordered by the key <typeparamref name="T"/> returns from
/// <see cref="IStableOrdered{TKey}.StableKey"/>. The key is read once at insertion and stored
/// beside the element. A lookup reads the probe key at the call. Membership is the probe key's
/// <see cref="IComparable{T}.CompareTo"/> of the stored key equal to 0. The set does not call
/// <see cref="object.Equals(object)"/> and takes no comparer.
/// Contains is a binary search, logarithmic in the count.
/// Add and Remove are a binary search plus a shift of the array tail, linear in the count.
/// Enumeration walks the array in key order, linear in the count.
/// When an incoming element compares equal to one already stored, the stored element stays.
/// </summary>
/// <typeparam name="T">The element. It declares its order through <see cref="IStableOrdered{TKey}"/>.</typeparam>
/// <typeparam name="TKey">The stored key. It is a total order.</typeparam>
public sealed class OrderedSet<T, TKey> : ISet<T>, IReadOnlySet<T>
    where T : IStableOrdered<TKey>
    where TKey : IComparable<TKey>
{
    private readonly List<StoredEntry<T, TKey>> _entries = [];
    private int _version;

    /// <summary>The number of elements.</summary>
    public int Count => _entries.Count;

    /// <summary>False. The set accepts Add and Remove.</summary>
    public bool IsReadOnly => false;

    /// <summary>
    /// Inserts <paramref name="item"/> when no stored key compares equal.
    /// The stored element stays when the keys compare equal. Returns true when the set grows.
    /// </summary>
    public bool Add(T item) => AddStored(StableKeyOrder.ReadKey<T, TKey>(item), element: item);

    /// <summary>Removes the element whose stored key compares equal to the probe key read now.</summary>
    public bool Remove(T item)
    {
        int index = Find(StableKeyOrder.ReadKey<T, TKey>(item));
        if (index < 0)
        {
            return false;
        }

        RemoveAt(index);
        return true;
    }

    /// <summary>True when a stored key compares equal to the probe key read now.</summary>
    public bool Contains(T item) => Find(StableKeyOrder.ReadKey<T, TKey>(item)) >= 0;

    /// <summary>Removes every element.</summary>
    public void Clear()
    {
        if (_entries.Count == 0)
        {
            return;
        }

        _entries.Clear();
        _version++;
    }

    /// <summary>Copies the elements in key order, starting at <paramref name="arrayIndex"/>.</summary>
    public void CopyTo(T[] array, int arrayIndex)
    {
        ArgumentNullException.ThrowIfNull(array);
        ArgumentOutOfRangeException.ThrowIfNegative(arrayIndex);
        if (_entries.Count > array.Length - arrayIndex)
        {
            throw new ArgumentException(message: "The array is too small for the set.");
        }

        for (int i = 0; i < _entries.Count; i++)
        {
            array[arrayIndex + i] = _entries[i].Element;
        }
    }

    /// <summary>Removes every stored element whose key compares equal to a probe key.</summary>
    public void ExceptWith(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (ReferenceEquals(other, this))
        {
            Clear();
            return;
        }

        foreach (TKey key in StableKeyOrder.SortedProbeKeys<T, TKey>(other))
        {
            int index = Find(key);
            if (index >= 0)
            {
                RemoveAt(index);
            }
        }
    }

    /// <summary>Keeps the stored elements whose keys compare equal to a probe key.</summary>
    public void IntersectWith(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (ReferenceEquals(other, this) || _entries.Count == 0)
        {
            return;
        }

        TKey[] probes = StableKeyOrder.SortedProbeKeys<T, TKey>(other);
        int removedCount = _entries.RemoveAll(entry => !StableKeyOrder.Contains(probes, probe: entry.Key));
        if (removedCount > 0)
        {
            _version++;
        }
    }

    /// <summary>
    /// Adds each incoming element whose key is new.
    /// An incoming key that compares equal to a stored key leaves the stored element in place.
    /// </summary>
    public void UnionWith(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (ReferenceEquals(other, this))
        {
            return;
        }

        foreach (T item in other)
        {
            _ = Add(item);
        }
    }

    /// <summary>
    /// Drops stored elements whose keys compare equal to an incoming key, and inserts the first
    /// incoming element of every other key. One key from <paramref name="other"/> counts once.
    /// </summary>
    public void SymmetricExceptWith(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (ReferenceEquals(other, this))
        {
            Clear();
            return;
        }

        // The first incoming element of each key, each key read once.
        OrderedSet<T, TKey> incoming = [];
        incoming.UnionWith(other);
        foreach (StoredEntry<T, TKey> entry in incoming._entries)
        {
            int index = Find(entry.Key);
            if (index >= 0)
            {
                RemoveAt(index);
                continue;
            }

            _ = AddStored(entry.Key, element: entry.Element);
        }
    }

    /// <summary>True when every stored key compares equal to some probe key.</summary>
    public bool IsSubsetOf(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return CountStoredIn(StableKeyOrder.SortedProbeKeys<T, TKey>(other)) == _entries.Count;
    }

    /// <summary>True when every stored key compares equal to some probe key and a probe key is new.</summary>
    public bool IsProperSubsetOf(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        TKey[] probes = StableKeyOrder.SortedProbeKeys<T, TKey>(other);
        return CountStoredIn(probes) == _entries.Count && HasProbeNotStored(probes);
    }

    /// <summary>True when every probe key compares equal to a stored key.</summary>
    public bool IsSupersetOf(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return !HasProbeNotStored(StableKeyOrder.SortedProbeKeys<T, TKey>(other));
    }

    /// <summary>True when every probe key compares equal to a stored key and a stored key is absent from the probes.</summary>
    public bool IsProperSupersetOf(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        TKey[] probes = StableKeyOrder.SortedProbeKeys<T, TKey>(other);
        return !HasProbeNotStored(probes) && CountStoredIn(probes) < _entries.Count;
    }

    /// <summary>True when some stored key compares equal to a probe key.</summary>
    public bool Overlaps(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        foreach (T item in other)
        {
            if (Contains(item))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when the stored keys and the probe keys are the same keys.</summary>
    public bool SetEquals(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        TKey[] probes = StableKeyOrder.SortedProbeKeys<T, TKey>(other);
        return !HasProbeNotStored(probes) && CountStoredIn(probes) == _entries.Count;
    }

    /// <summary>
    /// The elements in stored-key order. A change to the set after this call makes the next
    /// MoveNext throw, a call past the last element included.
    /// A call that leaves the contents unchanged keeps an enumerator valid.
    /// </summary>
    public IEnumerator<T> GetEnumerator() => new Enumerator(this);

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    void ICollection<T>.Add(T item) => _ = Add(item);

    /// <summary>A set that holds <paramref name="entries"/>, which are in key order with no two keys equal.</summary>
    internal static OrderedSet<T, TKey> FromSorted(ReadOnlySpan<StoredEntry<T, TKey>> entries)
    {
        OrderedSet<T, TKey> set = [];
        set._entries.AddRange(entries);
        return set;
    }

    private bool AddStored(TKey key, T element)
    {
        int index = Find(key);
        if (index >= 0)
        {
            return false;
        }

        _entries.Insert(~index, item: new StoredEntry<T, TKey>(key, element: element));
        _version++;
        return true;
    }

    private void RemoveAt(int index)
    {
        _entries.RemoveAt(index);
        _version++;
    }

    private int Find(TKey key) => StableKeyOrder.Find(CollectionsMarshal.AsSpan(_entries), probe: key);

    // The count of stored keys that compare equal to a key of the sorted probes.
    private int CountStoredIn(TKey[] sortedProbes)
    {
        int count = 0;
        foreach (StoredEntry<T, TKey> entry in _entries)
        {
            if (StableKeyOrder.Contains(sortedProbes, probe: entry.Key))
            {
                count++;
            }
        }

        return count;
    }

    private bool HasProbeNotStored(TKey[] probes)
    {
        foreach (TKey probe in probes)
        {
            if (Find(probe) < 0)
            {
                return true;
            }
        }

        return false;
    }

    // Records the set version at GetEnumerator and checks it first in every MoveNext and Reset.
    private sealed class Enumerator(OrderedSet<T, TKey> set) : IEnumerator<T>
    {
        private readonly OrderedSet<T, TKey> _set = set;
        private readonly int _version = set._version;
        private int _index = -1;

        public T Current { get; private set; } = default!;

        object? IEnumerator.Current => Current;

        public bool MoveNext()
        {
            ThrowIfChanged();
            if (_index + 1 >= _set._entries.Count)
            {
                _index = _set._entries.Count;
                Current = default!;
                return false;
            }

            _index++;
            Current = _set._entries[_index].Element;
            return true;
        }

        public void Reset()
        {
            ThrowIfChanged();
            _index = -1;
            Current = default!;
        }

        public void Dispose()
        {
        }

        private void ThrowIfChanged()
        {
            if (_version != _set._version)
            {
                throw new InvalidOperationException(message: "The set changed during enumeration.");
            }
        }
    }
}
