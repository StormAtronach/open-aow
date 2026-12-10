namespace Aow.Engine.Collections;

/// <summary>
/// The order key of an element in <see cref="OrderedSet{T, TKey}"/> and
/// <see cref="ImmutableOrderedSet{T, TKey}"/>. <typeparamref name="TKey"/> is a total order.
/// The set reads <see cref="StableKey"/> once at insertion and stores that key beside the element.
/// A set compares the probe key against the stored key.
/// The key meets five conditions, and a set breaks when one fails:
/// <list type="number">
/// <item><description><see cref="StableKey"/> never returns null. The set throws on a null key.</description></item>
/// <item><description><see cref="StableKey"/> never changes on an element while a set holds it.</description></item>
/// <item><description>The key is an immutable value. The set stores the returned key, so a key
/// object changed in place reorders a stored entry and breaks the sorted array.</description></item>
/// <item><description><see cref="IComparable{T}.CompareTo"/> on the key is deterministic across
/// runs and machines, with no culture. A <see cref="string"/> key compares with the current
/// culture, so it is not a key here.</description></item>
/// <item><description><see cref="IComparable{T}.CompareTo"/> is antisymmetric across every pair of
/// key instances. The probe compared with the stored key and the stored key compared with the probe
/// have opposite signs, and each result is 0 only when the other is 0.</description></item>
/// </list>
/// </summary>
/// <typeparam name="TKey">The stored key. Comparison is <see cref="IComparable{T}.CompareTo"/>.</typeparam>
public interface IStableOrdered<TKey>
    where TKey : IComparable<TKey>
{
    /// <summary>
    /// The key that orders this element. A stored element keeps the key from insertion.
    /// It is never null, never changes while a set holds this element, is an immutable value,
    /// and compares deterministically with no culture. CompareTo is antisymmetric across key instances.
    /// A set compares the probe key against the stored key.
    /// </summary>
    TKey StableKey { get; }
}
