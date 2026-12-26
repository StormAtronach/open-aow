// Translated from AoWE.pas.
using Aow.Engine.Collections;
using Aow.Game.Magic;
using Aow.Rtl;

namespace Aow.Game.Units;

// CollectionSize. Units
public sealed class UnitIndexListCollection : IDisposable
{
    // Unit.PAS:2413
    public UnitIndexListCollection()
    {
        Units = new UnitIndexList();
        _collectionSize = 8;
    }

    private readonly int _collectionSize;

    /// <summary>The flat list the collection cuts into groups, which its stream stores.</summary>
    internal UnitIndexList Units { get; }

    // Unit.PAS:2419. TIntegerList.Dispose (Engine.pas:3268) clears the list.
    public void Dispose() => Units.Items.Clear();

    // Unit.PAS:2432
    public int GetCollectionCount(int index)
    {
        int result = 0;
        int start = index * _collectionSize;
        int last = _collectionSize + start;
        if (last > Units.Count)
        {
            last = Units.Count;
        }

        // Range requires a reference type. The window is the forward catalog order, and a slot before it is skipped.
        foreach (CatalogSlot<int> unitRow in CatalogSequence.Forward(Units.Items))
        {
            if (unitRow.Slot < start)
            {
                continue;
            }

            if (unitRow.Slot >= last || unitRow.Entry == -1)
            {
                break;
            }

            result += 1;
        }

        return result;
    }

    // Unit.PAS:2446
    public int GetCount() => (Units.Count + (_collectionSize - 1)) / _collectionSize;

    // Unit.PAS:2450
    // Every caller reads below GetCollectionCount, inside the stored items.
    public int GetU(int collectionIndex, int index) => Units.Items[index + (collectionIndex * _collectionSize)];

    // Unit.PAS:2454
    public bool AddUnit(int collectionIndex, int unitIndex)
    {
        int unitCount = GetCollectionCount(collectionIndex);
        if (unitCount < _collectionSize)
        {
            // A group past the stored items grows the list and fills the gap with the default, as TIntegerList.Put does.
            Units.Items.SetGrowing(unitCount + (collectionIndex * _collectionSize), value: unitIndex, fill: Units.Default);
            return true;
        }
        else
        {
            return false;
        }
    }

    // Unit.PAS:2466
    public void DeleteUnit(int collectionIndex, int index)
    {
        int unitCount = GetCollectionCount(collectionIndex);
        if (index < unitCount)
        {
            int offset = collectionIndex * _collectionSize;
            int unitIndex = offset + index;
            Units.Items.RemoveAt(unitIndex);
            Units.Items.Insert(offset + unitCount - 1, item: -1);
        }
    }

    // Unit.PAS:2477
    public int GetRandomCollection(DelphiRandomGenerator generator)
    {
        int tries = 10;
        int index;
        do
        {
            index = generator.Next(GetCount());
            tries -= 1;
        }
        while (!(GetCollectionCount(index) != 0 || tries == 0));
        if (GetCollectionCount(index) == 0)
        {
            index = 0;
            while (index < GetCount() && GetCollectionCount(index) == 0)
            {
                index += 1;
            }

            if (GetCollectionCount(index) == 0)
            {
                index = -1;
            }
        }

        return index;
    }
}
