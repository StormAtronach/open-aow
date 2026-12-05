using System.Runtime;

namespace Aow.Rtl;

/// <summary>
/// A short table from an object to a value with the lifetime of a <c>ConditionalWeakTable</c>
/// and without its identity hash (issue 417). Each entry is a <see cref="DependentHandle"/>: the
/// value lives while its key lives, and a value that refers to its key does not keep the key alive.
/// A lookup searches the entries by reference, so the table suits a handful of keys. A lock
/// guards the entries, and a key gets one value however many threads add it first, as with
/// <c>GetOrCreateValue</c>.
/// </summary>
public sealed class EphemeronList<TKey, TValue>
    where TKey : class
    where TValue : class
{
    private readonly List<DependentHandle> _entries = [];
    private readonly Lock _lock = new();

    // The handles are runtime handles. The finalizer frees the ones a dropped table still holds.
    // Each method keeps the table alive to its end, so no finalizer runs while a call works.
    ~EphemeronList()
    {
        lock (_lock)
        {
            foreach (DependentHandle entry in _entries)
            {
                entry.Dispose();
            }

            _entries.Clear();
        }
    }

    /// <summary>The entries whose key is still alive.</summary>
    public int Count
    {
        get
        {
            int count;
            lock (_lock)
            {
                count = _entries.Count(entry => entry.Target is not null);
            }

            GC.KeepAlive(this);
            return count;
        }
    }

    /// <summary>The value of the key, or null when the table holds none.</summary>
    public TValue? Find(TKey key)
    {
        TValue? found;
        lock (_lock)
        {
            found = FindLocked(key);
        }

        GC.KeepAlive(this);
        return found;
    }

    /// <summary>
    /// The value of the key, created and added when the table holds none. <paramref name="create"/>
    /// runs outside the lock: a slow factory holds no other caller out, and a factory can call into
    /// this table, the same key included. When two calls create a value for one key at once, the
    /// first added wins, both return it, and the other value is dropped. The factory contract
    /// follows: a factory makes its value and does nothing else a dropped value leaves behind.
    /// </summary>
    public TValue GetOrAdd(TKey key, Func<TValue> create)
    {
        TValue? existing = Find(key);
        if (existing is not null)
        {
            return existing;
        }

        TValue created = create();
        TValue result;
        lock (_lock)
        {
            if (FindLocked(key) is TValue found)
            {
                result = found;
            }
            else
            {
                RemoveCollected();
                _entries.Add(new DependentHandle(key, dependent: created));
                result = created;
            }
        }

        GC.KeepAlive(this);
        return result;
    }

    /// <summary>Drops every entry.</summary>
    public void Clear()
    {
        lock (_lock)
        {
            foreach (DependentHandle entry in _entries)
            {
                entry.Dispose();
            }

            _entries.Clear();
        }

        GC.KeepAlive(this);
    }

    private TValue? FindLocked(TKey key)
    {
        foreach (DependentHandle entry in _entries)
        {
            (object? target, object? dependent) = entry.TargetAndDependent;
            if (ReferenceEquals(target, key))
            {
                return (TValue?)dependent;
            }
        }

        return null;
    }

    private void RemoveCollected()
    {
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            if (_entries[i].Target is null)
            {
                _entries[i].Dispose();
                _entries.RemoveAt(i);
            }
        }
    }
}
