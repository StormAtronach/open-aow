using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;

namespace Aow.Rtl;

// Explicit registrations publish a snapshot that readers use without taking the write lock.
public sealed class Catalog<[HashKey] TKey, TValue>(string kind) where TKey : notnull where TValue : class
{
    private sealed record Snapshot(Dictionary<TKey, TValue> Entries, ReadOnlyCollection<TValue> All)
    {
        // The synthesized hash takes the identity hash of the record's EqualityContract type, and game code takes no identity hash (issue 417).
        public override int GetHashCode()
            => throw new NotSupportedException("Snapshot does not support identity hashing on the game thread (issue 417).");
    }

    private readonly Lock _writeLock = new();
    private Snapshot _snapshot = new([], All: Array.AsReadOnly(Array.Empty<TValue>()));

    public TValue Add(TKey key, TValue value)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(value);
        lock (_writeLock)
        {
            Snapshot previous = _snapshot;
            if (previous.Entries.ContainsKey(key))
            {
                throw new InvalidOperationException($"Duplicate {kind} key: {key}.");
            }

            Dictionary<TKey, TValue> entries = new(previous.Entries) { [key] = value };
            TValue[] values = new TValue[previous.All.Count + 1];
            previous.All.CopyTo(values, index: 0);
            values[^1] = value;
            Volatile.Write(ref _snapshot, value: new Snapshot(entries, All: Array.AsReadOnly(values)));
        }
        return value;
    }

    public TValue this[TKey key] => TryGet(key, out TValue? value) ? value
        : throw new InvalidOperationException($"Absent {kind} key: {key}.");

    public bool TryGet(TKey key, [MaybeNullWhen(false)] out TValue value)
        => Volatile.Read(ref _snapshot).Entries.TryGetValue(key, out value);

    public IReadOnlyList<TValue> All => Volatile.Read(ref _snapshot).All;
}
