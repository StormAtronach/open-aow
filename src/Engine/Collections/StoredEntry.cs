namespace Aow.Engine.Collections;

/// <summary>
/// An element of <see cref="OrderedSet{T, TKey}"/> or <see cref="ImmutableOrderedSet{T, TKey}"/>
/// beside the key read once at its insertion.
/// </summary>
internal readonly struct StoredEntry<T, TKey>(TKey key, T element)
    where TKey : IComparable<TKey>
{
    public TKey Key { get; } = key;

    public T Element { get; } = element;

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override bool Equals(object? obj)
        => throw new NotSupportedException("StoredEntry does not support value equality or identity hashing (issue 417).");

    public override int GetHashCode()
        => throw new NotSupportedException("StoredEntry does not support identity hashing on the game thread (issue 417).");

    /// <summary>A probe key that a binary search over stored entries compares with each stored key.</summary>
    internal readonly struct Probe(TKey key) : IComparable<StoredEntry<T, TKey>>
    {
        // The stored key from insertion. The element's current StableKey is not read.
        public int CompareTo(StoredEntry<T, TKey> other) => key.CompareTo(other.Key);

        // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
        public override bool Equals(object? obj)
            => throw new NotSupportedException("Probe does not support value equality or identity hashing (issue 417).");

        public override int GetHashCode()
            => throw new NotSupportedException("Probe does not support identity hashing on the game thread (issue 417).");
    }
}
