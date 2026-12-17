// Translated from AoWE.pas.

using Aow.Rtl.Host;

namespace Aow.Game.World.Structures;

// City and place production controls in the order structures register them. With the emulation
// switch off, one control has one slot and removal deletes every older duplicate.
public sealed class ProductionControlList : IDisposable
{
    private readonly List<ProductionControl> _items = [];

    public int Count => _items.Count;

    // Structur.PAS:929
    public ProductionControl this[int index] => _items[index];

    public int Add(ProductionControl Item)
    {
        int existing = IndexOf(Item);
        if (!GateSwitches.EmulateOriginalBugs && existing >= 0)
        {
            return existing;
        }

        _items.Add(Item);
        return _items.Count - 1;
    }

    public int IndexOf(ProductionControl Item) => _items.IndexOf(Item);

    public int Remove(ProductionControl Item)
    {
        int first = IndexOf(Item);
        if (GateSwitches.EmulateOriginalBugs)
        {
            if (first >= 0)
            {
                _items.RemoveAt(first);
            }

            return first;
        }

        for (int index = _items.Count - 1; index >= 0; index--)
        {
            if (ReferenceEquals(_items[index], Item))
            {
                _items.RemoveAt(index);
            }
        }

        return first;
    }

    // Removes the control at current and inserts it at target. A move toward the front uses the
    // index after the removal, which is the same index the caller passed.
    public void Move(int current, int target)
    {
        ProductionControl item = _items[current];
        _items.RemoveAt(current);
        _items.Insert(index: target, item: item);
    }

    public void Dispose() => _items.Clear();
}
