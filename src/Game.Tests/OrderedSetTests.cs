using Aow.Engine.Collections;

// Membership is CompareTo. Assert.Contains calls Equals, and these tests forbid that call.
#pragma warning disable xUnit2017

namespace Aow.Game.Tests;

/// <summary>
/// <see cref="OrderedSet{T, TKey}"/> and <see cref="ImmutableOrderedSet{T, TKey}"/> keep the key
/// read at insertion, compare that key, and read a probe key at the call.
/// </summary>
public sealed class OrderedSetTests
{
    [Fact]
    public void MembershipIsKeyComparisonZero()
    {
        OrderedSet<Item, int> set = [];
        Item first = new() { StableKey = 1 };
        Item second = new() { StableKey = 2 };
        Item same = new() { StableKey = 1 };
        Assert.NotEqual(0, first.StableKey.CompareTo(second.StableKey));
        Assert.Equal(0, first.StableKey.CompareTo(same.StableKey));
        Assert.True(set.Add(first));
        Assert.True(set.Add(second));
        Assert.False(set.Add(same));
        Assert.Equal(2, set.Count);
        Assert.True(set.Contains(same));
        Assert.False(set.Contains(new Item { StableKey = 5 }));
        Item[] items = [.. set];
        Assert.Same(first, items[0]);
        Assert.Same(second, items[1]);
    }

    [Fact]
    public void MembershipDoesNotCallEquals()
    {
        OrderedSet<ThrowingItem, ThrowingKey> set = [];
        ThrowingItem first = new() { StableKey = new ThrowingKey(1), Name = "first" };
        ThrowingItem second = new() { StableKey = new ThrowingKey(2), Name = "second" };
        Assert.True(set.Add(first));
        Assert.True(set.Add(second));
        Assert.True(set.Contains(new ThrowingItem { StableKey = new ThrowingKey(1), Name = "probe" }));
        Assert.False(set.Remove(new ThrowingItem { StableKey = new ThrowingKey(3), Name = "missing" }));
        OrderedSet<ThrowingItem, ThrowingKey> incoming = [];
        Assert.True(incoming.Add(new ThrowingItem { StableKey = new ThrowingKey(1), Name = "other" }));
        set.UnionWith(incoming);
        int count = 0;
        foreach (ThrowingItem item in set)
        {
            count++;
            _ = item.Name;
        }

        Assert.Equal(2, count);
        ImmutableOrderedSet<ThrowingItem, ThrowingKey> immutable = ImmutableOrderedSet<ThrowingItem, ThrowingKey>.Empty
            .Add(first)
            .Add(second);
        Assert.True(immutable.Contains(new ThrowingItem { StableKey = new ThrowingKey(2), Name = "probe" }));
        Assert.True(immutable.SetEquals([first, second]));
    }

    [Fact]
    public void LookupReadsTheProbeKeyAtTheCall()
    {
        OrderedSet<Item, int> set = [];
        Assert.True(set.Add(new Item { StableKey = 2 }));
        Item probe = new() { StableKey = 2 };
        Assert.True(set.Contains(probe));
        probe.StableKey = 5;
        Assert.False(set.Contains(probe));
        probe.StableKey = 2;
        Assert.True(set.Contains(probe));
        ImmutableOrderedSet<Item, int> immutable = ImmutableOrderedSet<Item, int>.Empty.Add(new Item { StableKey = 2 });
        Assert.True(immutable.Contains(probe));
        probe.StableKey = 5;
        Assert.False(immutable.Contains(probe));
    }

    [Fact]
    public void StoredOrderSurvivesAnElementKeyChange()
    {
        Item low = new() { StableKey = 1 };
        Item moved = new() { StableKey = 2 };
        Item high = new() { StableKey = 3 };
        OrderedSet<Item, int> set = [];
        Assert.True(set.Add(moved));
        Assert.True(set.Add(low));
        Assert.True(set.Add(high));
        ImmutableOrderedSet<Item, int> immutable = ImmutableOrderedSet<Item, int>.Empty
            .Add(moved)
            .Add(low)
            .Add(high);
        moved.StableKey = 9;
        Item[] items = [.. set];
        Assert.Same(low, items[0]);
        Assert.Same(moved, items[1]);
        Assert.Same(high, items[2]);
        Assert.Equal(9, moved.StableKey);
        Assert.Equal(1, low.StableKey);
        Assert.Equal(3, high.StableKey);
        Assert.True(set.Contains(new Item { StableKey = 2 }));
        Assert.False(set.Contains(new Item { StableKey = 9 }));
        Assert.True(set.Contains(new Item { StableKey = 1 }));
        Assert.True(set.Contains(new Item { StableKey = 3 }));
        Item[] stored = [.. immutable];
        Assert.Same(low, stored[0]);
        Assert.Same(moved, stored[1]);
        Assert.Same(high, stored[2]);
        Assert.True(immutable.Contains(new Item { StableKey = 2 }));
        Assert.False(immutable.Contains(new Item { StableKey = 9 }));
    }

    [Fact]
    public void UnionWithKeepsTheStoredElement()
    {
        Item kept = new() { StableKey = 1 };
        Item incoming = new() { StableKey = 1 };
        Item extra = new() { StableKey = 2 };
        OrderedSet<Item, int> set = [];
        Assert.True(set.Add(kept));
        set.UnionWith([incoming, extra]);
        Item[] items = [.. set];
        Assert.Equal(2, items.Length);
        Assert.Same(kept, items[0]);
        Assert.Same(extra, items[1]);
        set.IntersectWith([incoming]);
        Item only = Assert.Single(set);
        Assert.Same(kept, only);
    }

    [Fact]
    public void EmptyIsSharedAndAnUnsetFieldIsNull()
    {
        Assert.Same(ImmutableOrderedSet<Item, int>.Empty, ImmutableOrderedSet<Item, int>.Empty);
        Holder holder = new();
        Assert.Same(ImmutableOrderedSet<Item, int>.Empty, holder.Items);
        Assert.Empty(holder.Items);
        Unset unset = new();
        Assert.Null(unset.Items);
        Item item = new() { StableKey = 4 };
        ImmutableOrderedSet<Item, int> added = ImmutableOrderedSet<Item, int>.Empty.Add(item);
        Assert.NotSame(ImmutableOrderedSet<Item, int>.Empty, added);
        Assert.Same(added, added.Add(new Item { StableKey = 4 }));
        Assert.NotSame(added, added.Add(new Item { StableKey = 5 }));
        Assert.Same(added, added.Remove(new Item { StableKey = 6 }));
        Assert.Same(ImmutableOrderedSet<Item, int>.Empty, added.Remove(item));
    }

    [Fact]
    public void EnumerationFollowsKeyOrder()
    {
        OrderedSet<Item, int> set = [];
        Item third = new() { StableKey = 3 };
        Item first = new() { StableKey = 1 };
        Item second = new() { StableKey = 2 };
        Assert.True(set.Add(third));
        Assert.True(set.Add(first));
        Assert.True(set.Add(second));
        Assert.Equal([1, 2, 3], [.. set.Select(static item => item.StableKey)]);
        Assert.True(set.Remove(second));
        Assert.Equal([1, 3], [.. set.Select(static item => item.StableKey)]);
        set.Clear();
        Assert.Empty(set);
    }

    [Fact]
    public void ChangeBetweenGetEnumeratorAndTheFirstMoveNextThrows()
    {
        OrderedSet<Item, int> set = Mutable([1, 2, 3]);
        using IEnumerator<Item> enumerator = set.GetEnumerator();
        Assert.True(set.Add(new Item { StableKey = 4 }));
        _ = Assert.Throws<InvalidOperationException>(() => enumerator.MoveNext());
    }

    [Fact]
    public void ClearBeforeTheLastMoveNextThrows()
    {
        OrderedSet<Item, int> set = Mutable([1, 2, 3]);
        using IEnumerator<Item> enumerator = set.GetEnumerator();
        Assert.True(enumerator.MoveNext());
        Assert.Equal(1, enumerator.Current.StableKey);
        set.Clear();
        _ = Assert.Throws<InvalidOperationException>(() => enumerator.MoveNext());
    }

    [Fact]
    public void RemovalBeforeTheLastMoveNextThrows()
    {
        OrderedSet<Item, int> set = Mutable([1, 2, 3]);
        using IEnumerator<Item> enumerator = set.GetEnumerator();
        Assert.True(enumerator.MoveNext());
        Assert.True(set.Remove(new Item { StableKey = 2 }));
        Assert.True(set.Remove(new Item { StableKey = 3 }));
        _ = Assert.Throws<InvalidOperationException>(() => enumerator.MoveNext());
    }

    [Fact]
    public void ChangeAfterTheWalkEndsThrowsOnTheNextMoveNext()
    {
        OrderedSet<Item, int> set = Mutable([1, 2]);
        using IEnumerator<Item> enumerator = set.GetEnumerator();
        Assert.True(enumerator.MoveNext());
        Assert.True(enumerator.MoveNext());
        Assert.False(enumerator.MoveNext());
        Assert.True(set.Add(new Item { StableKey = 3 }));
        _ = Assert.Throws<InvalidOperationException>(() => enumerator.MoveNext());
    }

    [Fact]
    public void AnUnchangedSetWalksToTheEndAndResets()
    {
        OrderedSet<Item, int> set = Mutable([2, 1]);
        Assert.False(set.Add(new Item { StableKey = 1 }));
        using IEnumerator<Item> enumerator = set.GetEnumerator();
        List<int> keys = [];
        while (enumerator.MoveNext())
        {
            keys.Add(enumerator.Current.StableKey);
        }

        Assert.False(enumerator.MoveNext());
        enumerator.Reset();
        Assert.True(enumerator.MoveNext());
        Assert.Equal(1, enumerator.Current.StableKey);
        Assert.Equal([1, 2], keys);
    }

    [Fact]
    public void ADuplicateAddAndAnAbsentRemoveKeepTheEnumerator()
    {
        OrderedSet<Item, int> set = Mutable([1]);
        using IEnumerator<Item> enumerator = set.GetEnumerator();
        Assert.False(set.Add(new Item { StableKey = 1 }));
        Assert.False(set.Remove(new Item { StableKey = 9 }));
        Assert.True(enumerator.MoveNext());
        Assert.Equal(1, enumerator.Current.StableKey);
        Assert.False(enumerator.MoveNext());
    }

    [Fact]
    public void AlgebraCopyAndRelationsDoNotCallEquals()
    {
        ThrowingItem first = new() { StableKey = new ThrowingKey(1), Name = "first" };
        ThrowingItem second = new() { StableKey = new ThrowingKey(2), Name = "second" };
        ThrowingItem probe = new() { StableKey = new ThrowingKey(1), Name = "probe" };
        OrderedSet<ThrowingItem, ThrowingKey> set = [];
        Assert.True(set.Add(first));
        Assert.True(set.Add(second));
        set.ExceptWith([probe]);
        _ = Assert.Single(set);
        set.IntersectWith([second]);
        _ = Assert.Single(set);
        set.SymmetricExceptWith([probe]);
        Assert.Equal(2, set.Count);
        Assert.False(set.IsSubsetOf([probe]));
        Assert.True(set.IsSupersetOf([probe]));
        Assert.False(set.IsProperSubsetOf([probe]));
        Assert.True(set.IsProperSupersetOf([probe]));
        Assert.True(set.Overlaps([probe]));
        ThrowingItem[] copied = new ThrowingItem[set.Count];
        set.CopyTo(copied, arrayIndex: 0);
        Assert.Equal(2, copied.Length);

        ImmutableOrderedSet<ThrowingItem, ThrowingKey> immutable = ImmutableOrderedSet<ThrowingItem, ThrowingKey>.Empty.Add(first).Add(second);
        Assert.False(immutable.IsSubsetOf([probe]));
        Assert.True(immutable.IsSupersetOf([probe]));
        Assert.False(immutable.IsProperSubsetOf([probe]));
        Assert.True(immutable.IsProperSupersetOf([probe]));
        Assert.True(immutable.Overlaps([probe]));
    }

    [Fact]
    public void ANullOtherThrowsOnEachSetForm()
    {
        OrderedSet<Item, int> set = Mutable([1]);
        ImmutableOrderedSet<Item, int> immutable = Immutable([1]);
        _ = Assert.Throws<ArgumentNullException>(() => set.ExceptWith(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.IntersectWith(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.SymmetricExceptWith(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.UnionWith(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.IsSubsetOf(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.IsSupersetOf(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.IsProperSubsetOf(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.IsProperSupersetOf(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.Overlaps(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.SetEquals(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.CopyTo(null!, arrayIndex: 0));
        _ = Assert.Throws<ArgumentNullException>(() => immutable.IsSubsetOf(null!));
        _ = Assert.Throws<ArgumentNullException>(() => immutable.IsSupersetOf(null!));
        _ = Assert.Throws<ArgumentNullException>(() => immutable.IsProperSubsetOf(null!));
        _ = Assert.Throws<ArgumentNullException>(() => immutable.IsProperSupersetOf(null!));
        _ = Assert.Throws<ArgumentNullException>(() => immutable.Overlaps(null!));
        _ = Assert.Throws<ArgumentNullException>(() => immutable.SetEquals(null!));
    }

    // Every relation and every mutation of both set forms against HashSet<int> over the keys, on
    // each pair of key lists. The lists cover empty against empty and full, and duplicate probe keys.
    [Fact]
    public void SetAlgebraMatchesAKeySetOnEveryPair()
    {
        int[][] keyLists = [[], [1], [2], [1, 1], [1, 2, 3], [3, 2, 1, 4], [2, 2, 3, 3], [5, 6]];
        foreach (int[] storedKeys in keyLists)
        {
            foreach (int[] otherKeys in keyLists)
            {
                string pair = $"[{string.Join(separator: ',', values: storedKeys)}] with [{string.Join(separator: ',', values: otherKeys)}]";
                HashSet<int> expected = [.. storedKeys];
                OrderedSet<Item, int> set = Mutable(storedKeys);
                ImmutableOrderedSet<Item, int> immutable = Immutable(storedKeys);
                Item[] other = Items(otherKeys);

                AssertRelation(pair, name: "IsSubsetOf", expected: expected.IsSubsetOf(otherKeys), mutable: set.IsSubsetOf(other), immutable: immutable.IsSubsetOf(other));
                AssertRelation(pair, name: "IsProperSubsetOf", expected: expected.IsProperSubsetOf(otherKeys), mutable: set.IsProperSubsetOf(other), immutable: immutable.IsProperSubsetOf(other));
                AssertRelation(pair, name: "IsSupersetOf", expected: expected.IsSupersetOf(otherKeys), mutable: set.IsSupersetOf(other), immutable: immutable.IsSupersetOf(other));
                AssertRelation(pair, name: "IsProperSupersetOf", expected: expected.IsProperSupersetOf(otherKeys), mutable: set.IsProperSupersetOf(other), immutable: immutable.IsProperSupersetOf(other));
                AssertRelation(pair, name: "Overlaps", expected: expected.Overlaps(otherKeys), mutable: set.Overlaps(other), immutable: immutable.Overlaps(other));
                AssertRelation(pair, name: "SetEquals", expected: expected.SetEquals(otherKeys), mutable: set.SetEquals(other), immutable: immutable.SetEquals(other));

                AssertMutation(pair, name: "ExceptWith", storedKeys: storedKeys, expected: KeysAfter(storedKeys, mutate: keys => keys.ExceptWith(otherKeys)), mutate: target => target.ExceptWith(other));
                AssertMutation(pair, name: "IntersectWith", storedKeys: storedKeys, expected: KeysAfter(storedKeys, mutate: keys => keys.IntersectWith(otherKeys)), mutate: target => target.IntersectWith(other));
                AssertMutation(pair, name: "UnionWith", storedKeys: storedKeys, expected: KeysAfter(storedKeys, mutate: keys => keys.UnionWith(otherKeys)), mutate: target => target.UnionWith(other));
                AssertMutation(pair, name: "SymmetricExceptWith", storedKeys: storedKeys, expected: KeysAfter(storedKeys, mutate: keys => keys.SymmetricExceptWith(otherKeys)), mutate: target => target.SymmetricExceptWith(other));
            }
        }
    }

    [Fact]
    public void EmptyAgainstEmptyAndFull()
    {
        OrderedSet<Item, int> set = [];
        ImmutableOrderedSet<Item, int> immutable = ImmutableOrderedSet<Item, int>.Empty;
        Item[] none = [];
        Item[] full = Items([1, 2]);
        IReadOnlySet<Item>[] forms = [set, immutable];
        foreach (IReadOnlySet<Item> empty in forms)
        {
            Assert.True(empty.IsSubsetOf(none));
            Assert.False(empty.IsProperSubsetOf(none));
            Assert.True(empty.IsSupersetOf(none));
            Assert.False(empty.IsProperSupersetOf(none));
            Assert.False(empty.Overlaps(none));
            Assert.True(empty.SetEquals(none));
            Assert.True(empty.IsSubsetOf(full));
            Assert.True(empty.IsProperSubsetOf(full));
            Assert.False(empty.IsSupersetOf(full));
            Assert.False(empty.IsProperSupersetOf(full));
            Assert.False(empty.Overlaps(full));
            Assert.False(empty.SetEquals(full));
        }

        OrderedSet<Item, int> filled = Mutable([1, 2]);
        Assert.False(filled.IsSubsetOf(none));
        Assert.True(filled.IsSupersetOf(none));
        Assert.True(filled.IsProperSupersetOf(none));
        Assert.False(filled.SetEquals(none));
        filled.IntersectWith(none);
        Assert.Empty(filled);
        set.UnionWith(none);
        set.ExceptWith(full);
        set.SymmetricExceptWith(none);
        Assert.Empty(set);
    }

    [Fact]
    public void DuplicateProbeKeysCountOnce()
    {
        OrderedSet<Item, int> set = Mutable([1]);
        ImmutableOrderedSet<Item, int> immutable = Immutable([1]);
        Item[] twice = Items([1, 1]);
        Assert.False(set.IsProperSubsetOf(twice));
        Assert.False(immutable.IsProperSubsetOf(twice));
        Assert.True(set.IsSubsetOf(twice));
        Assert.True(set.SetEquals(twice));
        Assert.True(immutable.SetEquals(twice));
        Assert.False(set.IsProperSupersetOf(twice));
        Assert.False(immutable.IsProperSupersetOf(twice));
        OrderedSet<Item, int> pair = Mutable([1, 2]);
        Assert.True(pair.IsProperSupersetOf(twice));
        Assert.True(Immutable([1, 2]).IsProperSupersetOf(twice));
        Assert.True(Mutable([]).IsProperSubsetOf(twice));
    }

    [Fact]
    public void AHashSetAsOtherGivesTheKeyAnswer()
    {
        // Reference equality keeps distinct elements with one key apart in the hash set.
        HashSet<Item> other = [.. Items([3, 1, 2, 1, 3])];
        Assert.Equal(5, other.Count);
        OrderedSet<Item, int> set = Mutable([1, 2, 3]);
        ImmutableOrderedSet<Item, int> immutable = Immutable([1, 2, 3]);
        Assert.True(set.SetEquals(other));
        Assert.True(immutable.SetEquals(other));
        Assert.False(set.IsProperSubsetOf(other));
        Assert.False(immutable.IsProperSupersetOf(other));
        Assert.True(Mutable([1, 2]).IsProperSubsetOf(other));
        Assert.False(Mutable([1, 2, 4]).SetEquals(other));
        set.SymmetricExceptWith(other);
        Assert.Empty(set);
    }

    [Fact]
    public void SelfAsOther()
    {
        OrderedSet<Item, int> set = Mutable([1, 2, 3]);
        ImmutableOrderedSet<Item, int> immutable = Immutable([1, 2, 3]);
        Assert.True(set.IsSubsetOf(set));
        Assert.False(set.IsProperSubsetOf(set));
        Assert.True(set.IsSupersetOf(set));
        Assert.False(set.IsProperSupersetOf(set));
        Assert.True(set.Overlaps(set));
        Assert.True(set.SetEquals(set));
        Assert.True(immutable.IsSubsetOf(immutable));
        Assert.False(immutable.IsProperSubsetOf(immutable));
        Assert.True(immutable.IsSupersetOf(immutable));
        Assert.False(immutable.IsProperSupersetOf(immutable));
        Assert.True(immutable.Overlaps(immutable));
        Assert.True(immutable.SetEquals(immutable));

        set.UnionWith(set);
        Assert.Equal([1, 2, 3], Keys(set));
        set.IntersectWith(set);
        Assert.Equal([1, 2, 3], Keys(set));
        set.SymmetricExceptWith(set);
        Assert.Empty(set);
        OrderedSet<Item, int> other = Mutable([1, 2]);
        other.ExceptWith(other);
        Assert.Empty(other);
    }

    [Fact]
    public void SymmetricExceptWithTakesTheFirstOfARepeatedIncomingKey()
    {
        Item stored = new() { StableKey = 1 };
        Item firstIncoming = new() { StableKey = 2 };
        Item secondIncoming = new() { StableKey = 2 };
        OrderedSet<Item, int> set = [];
        Assert.True(set.Add(stored));
        set.SymmetricExceptWith([firstIncoming, secondIncoming]);
        Item[] items = [.. set];
        Assert.Equal(2, items.Length);
        Assert.Same(stored, items[0]);
        Assert.Same(firstIncoming, items[1]);

        // A repeated incoming key that is stored drops the stored element once, not back in.
        set.SymmetricExceptWith([new Item { StableKey = 1 }, new Item { StableKey = 1 }]);
        Item only = Assert.Single(set);
        Assert.Same(firstIncoming, only);
    }

    [Fact]
    public void CopyToWritesKeyOrderAtTheIndex()
    {
        OrderedSet<Item, int> set = Mutable([3, 1, 2]);
        Item[] array = new Item[5];
        set.CopyTo(array, arrayIndex: 1);
        Assert.Null(array[0]);
        Assert.Equal([1, 2, 3], Keys(array[1..4]));
        Assert.Null(array[4]);
        _ = Assert.Throws<ArgumentException>(() => set.CopyTo(array, arrayIndex: 3));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => set.CopyTo(array, arrayIndex: -1));
        _ = Assert.Throws<ArgumentNullException>(() => set.CopyTo(null!, arrayIndex: 0));
    }

    [Fact]
    public void CollectionAddKeepsTheStoredElement()
    {
        Item kept = new() { StableKey = 1 };
        OrderedSet<Item, int> set = [];
        ICollection<Item> collection = set;
        collection.Add(kept);
        collection.Add(new Item { StableKey = 1 });
        collection.Add(new Item { StableKey = 0 });
        Assert.Equal(2, collection.Count);
        Assert.False(collection.IsReadOnly);
        Assert.Same(kept, set.Last());
    }

    private static Item[] Items(int[] keys) => [.. keys.Select(static key => new Item { StableKey = key })];

    private static OrderedSet<Item, int> Mutable(int[] keys)
    {
        OrderedSet<Item, int> set = [];
        set.UnionWith(Items(keys));
        return set;
    }

    private static ImmutableOrderedSet<Item, int> Immutable(int[] keys)
    {
        ImmutableOrderedSet<Item, int> set = ImmutableOrderedSet<Item, int>.Empty;
        foreach (Item item in Items(keys))
        {
            set = set.Add(item);
        }

        return set;
    }

    private static int[] Keys(IEnumerable<Item> items) => [.. items.Select(static item => item.StableKey)];

    private static int[] KeysAfter(int[] storedKeys, Action<HashSet<int>> mutate)
    {
        HashSet<int> keys = [.. storedKeys];
        mutate(keys);
        int[] sorted = [.. keys];
        Array.Sort(sorted);
        return sorted;
    }

    private static void AssertRelation(string pair, string name, bool expected, bool mutable, bool immutable)
    {
        Assert.True(expected == mutable, userMessage: $"OrderedSet.{name} on {pair} gave {mutable}, expected {expected}.");
        Assert.True(expected == immutable, userMessage: $"ImmutableOrderedSet.{name} on {pair} gave {immutable}, expected {expected}.");
    }

    private static void AssertMutation(string pair, string name, int[] storedKeys, int[] expected, Action<OrderedSet<Item, int>> mutate)
    {
        OrderedSet<Item, int> target = Mutable(storedKeys);
        mutate(target);
        int[] actual = Keys(target);
        Assert.True(expected.SequenceEqual(actual), userMessage: $"OrderedSet.{name} on {pair} gave [{string.Join(separator: ',', values: actual)}], expected [{string.Join(separator: ',', values: expected)}].");
    }

    private sealed class Item : IStableOrdered<int>
    {
        public required int StableKey { get; set; }
    }

    private sealed class Holder
    {
        public ImmutableOrderedSet<Item, int> Items { get; } = ImmutableOrderedSet<Item, int>.Empty;
    }

    private sealed class Unset
    {
        public ImmutableOrderedSet<Item, int>? Items { get; }
    }

    private readonly struct ThrowingKey(int value) : IComparable<ThrowingKey>
    {
        public int Value { get; } = value;

        public int CompareTo(ThrowingKey other) => Value.CompareTo(other.Value);

        public override bool Equals(object? obj) => throw new InvalidOperationException(message: "The set called Equals.");

        public override int GetHashCode() => throw new InvalidOperationException(message: "The set hashed a key.");
    }

    private sealed class ThrowingItem : IStableOrdered<ThrowingKey>
    {
        public required ThrowingKey StableKey { get; init; }

        public required string Name { get; init; }

        public override bool Equals(object? obj) => throw new InvalidOperationException(message: "The set called Equals.");

        public override int GetHashCode() => throw new InvalidOperationException(message: "The set hashed an element.");
    }
}
