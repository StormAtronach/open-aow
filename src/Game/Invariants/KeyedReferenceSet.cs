using Aow.Game.Magic.Abilities;
using Aow.Game.Units;
using Aow.Rtl;

namespace Aow.Game.Invariants;

/// <summary>
/// A set of object references indexed by a value key that the objects already carry, so lookups
/// never trigger the first identity hash of any object on the game thread (issue 404, issue 417).
/// Collisions under one key are compared by <see cref="object.ReferenceEquals"/> in a small list.
/// </summary>
internal sealed class KeyedReferenceSet<[HashKey] TKey, TValue>
    where TKey : struct, IEquatable<TKey>
    where TValue : class
{
    // Plain readonly struct whose Equals and GetHashCode throw so ValueType.GetHashCode never
    // hashes TValue by identity on the game thread (issue 417).
    private readonly struct Entry(TValue value, bool isMarked)
    {
        public TValue Value { get; } = value;

        public bool IsMarked { get; } = isMarked;

        public override bool Equals(object? obj)
            => throw new NotSupportedException("KeyedReferenceSet.Entry does not support value equality or identity hashing (issue 417).");

        public override int GetHashCode()
            => throw new NotSupportedException("KeyedReferenceSet.Entry does not support identity hashing on the game thread (issue 417).");
    }

    private readonly Dictionary<TKey, Entry> _first = [];
    private Dictionary<TKey, List<Entry>>? _overflow;

    public bool Add(TKey key, TValue value)
    {
        if (_first.TryAdd(key, value: new Entry(value, isMarked: false)))
        {
            return true;
        }

        if (ReferenceEquals(_first[key].Value, value))
        {
            return false;
        }

        _overflow ??= [];
        if (!_overflow.TryGetValue(key, out List<Entry>? bucket))
        {
            _overflow[key] = [new Entry(value, isMarked: false)];
            return true;
        }

        for (int i = 0; i < bucket.Count; i++)
        {
            if (ReferenceEquals(bucket[i].Value, value))
            {
                return false;
            }
        }

        bucket.Add(new Entry(value, isMarked: false));
        return true;
    }

    public bool Contains(TKey key, TValue value)
    {
        if (!_first.TryGetValue(key, out Entry first))
        {
            return false;
        }

        if (ReferenceEquals(first.Value, value))
        {
            return true;
        }

        if (_overflow is null || !_overflow.TryGetValue(key, out List<Entry>? bucket))
        {
            return false;
        }

        for (int i = 0; i < bucket.Count; i++)
        {
            if (ReferenceEquals(bucket[i].Value, value))
            {
                return true;
            }
        }

        return false;
    }

    public bool TryMark(TKey key, TValue value)
    {
        if (!_first.TryGetValue(key, out Entry first))
        {
            return false;
        }

        if (ReferenceEquals(first.Value, value))
        {
            if (!first.IsMarked)
            {
                _first[key] = new Entry(first.Value, isMarked: true);
            }

            return true;
        }

        if (_overflow is null || !_overflow.TryGetValue(key, out List<Entry>? bucket))
        {
            return false;
        }

        for (int i = 0; i < bucket.Count; i++)
        {
            if (ReferenceEquals(bucket[i].Value, value))
            {
                if (!bucket[i].IsMarked)
                {
                    bucket[i] = new Entry(bucket[i].Value, isMarked: true);
                }

                return true;
            }
        }

        return false;
    }

    public bool IsMarked(TKey key, TValue value)
    {
        if (!_first.TryGetValue(key, out Entry first))
        {
            return false;
        }

        if (ReferenceEquals(first.Value, value))
        {
            return first.IsMarked;
        }

        if (_overflow is null || !_overflow.TryGetValue(key, out List<Entry>? bucket))
        {
            return false;
        }

        for (int i = 0; i < bucket.Count; i++)
        {
            if (ReferenceEquals(bucket[i].Value, value))
            {
                return bucket[i].IsMarked;
            }
        }

        return false;
    }
}

/// <summary>A value snapshot key for an army, taken from its first unit id and map location.</summary>
internal readonly record struct ArmyKey(int FirstUnitId, sbyte X, sbyte Y, sbyte MapLevel)
{
    public static ArmyKey Of(Army army) => new(
        FirstUnitId: army.IsDisposed || army.Count <= 0 ? -1 : army.GetChild(0) is Troop first ? first.UnitId : -1,
        X: checked((sbyte)army.Location.X),
        Y: checked((sbyte)army.Location.Y),
        MapLevel: checked((sbyte)army.Location.MapLevel));
}
