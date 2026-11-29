using Aow.Game.Magic.Abilities;
using Aow.Game.Units;

namespace Aow.Game.Invariants;

/// <summary>
/// A set of object references indexed by a value key that the objects already carry, so lookups
/// never trigger the first identity hash of any object on the game thread (issue 404, issue 417).
/// Collisions under one key are compared by <see cref="object.ReferenceEquals"/> in a small list.
/// </summary>
internal sealed class KeyedReferenceSet<TKey, TValue>
    where TKey : struct, IEquatable<TKey>
    where TValue : class
{
    private readonly Dictionary<TKey, TValue> _first = [];
    private Dictionary<TKey, List<TValue>>? _overflow;

    public bool Add(TKey key, TValue value)
    {
        if (_first.TryAdd(key, value: value))
        {
            return true;
        }

        if (ReferenceEquals(_first[key], value))
        {
            return false;
        }

        _overflow ??= [];
        if (!_overflow.TryGetValue(key, out List<TValue>? bucket))
        {
            _overflow[key] = [value];
            return true;
        }

        for (int i = 0; i < bucket.Count; i++)
        {
            if (ReferenceEquals(bucket[i], value))
            {
                return false;
            }
        }

        bucket.Add(value);
        return true;
    }

    public bool Contains(TKey key, TValue value)
    {
        if (!_first.TryGetValue(key, out TValue? first))
        {
            return false;
        }

        if (ReferenceEquals(first, value))
        {
            return true;
        }

        if (_overflow is null || !_overflow.TryGetValue(key, out List<TValue>? bucket))
        {
            return false;
        }

        for (int i = 0; i < bucket.Count; i++)
        {
            if (ReferenceEquals(bucket[i], value))
            {
                return true;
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
        X: army.Location.X,
        Y: army.Location.Y,
        MapLevel: army.Location.MapLevel);
}
