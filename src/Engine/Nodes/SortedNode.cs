// Translated from Engine.pas.
using Aow.Formats.Tree;

namespace Aow.Engine.Nodes;

public class SortedNode(CustomNode? owner) : CustomNode(owner)
{

    // Engine.pas:1478
    public new const int ClassId = 260;

    protected internal int StoredCount { get; protected set; }

    protected internal int Capacity { get; private set; }

    protected internal SortItem[] Items { get; protected set; } = [];

    // Engine.pas:1513
    protected internal void Resize(int newCapacity)
    {
        SortItem[] items = Items;
        Array.Resize(ref items, newSize: newCapacity);
        Items = items;
        Capacity = newCapacity;
        if (Capacity < StoredCount)
        {
            StoredCount = Capacity;
        }
    }

    // Engine.pas:1498
    internal int GetSortValue(int index) => Items[index].SortValue;

    // Engine.pas:1503
    internal void SetSortValue(int index, int sortValue)
    {
        SortItem[] items = Items;
        items[index].SortValue = sortValue;
        Items = items;
    }

    // Engine.pas:1472
    public override void Dispose()
    {
        base.Dispose();
        Resize(0);
    }

    // Engine.pas:1483
    public override void QuickClear() => Resize(0);

    // Engine.pas:1488
    public override EngineObject GetChild(int index) => Items[index].Child;

    // Engine.pas:1493
    public override void SetChild(int index, EngineObject? child)
    {
        CheckChild(child);
        SortItem[] items = Items;
        // SetArrayOwner is the caller, and it passes the node it places.
        items[index].Child = child!;
        Items = items;
    }

    // Engine.pas:1508
    public override int GetCount() => StoredCount;

    // Engine.pas:1520
    public virtual void Grow() => Resize(Capacity + 2);

    // Engine.pas:1525
    public override int RemoveChild(EngineObject? child)
    {
        int result = StoredCount - 1;
        while (result >= 0 && child != Items[result].Child)
        {
            result -= 1;
        }

        if (result >= 0)
        {
            StoredCount -= 1;
            if (result < StoredCount)
            {
                Array.Copy(Items, sourceIndex: result + 1, destinationArray: Items, destinationIndex: result, length: StoredCount - result);
            }
        }

        return result;
    }

    // Engine.pas:1537
    // A sorted list takes no empty slot.
    public override int AddChild(EngineObject? child) => AddSortChild(child!, sortValue: 0);

    // Engine.pas:1542
    public virtual int AddSortChild(EngineObject child, int sortValue)
    {
        CheckChild(child);
        if (StoredCount >= Capacity)
        {
            Grow();
        }

        int result;
        if (Sorted)
        {
            int index = StoredCount;
            while (index > 0 && sortValue > Items[index - 1].SortValue)
            {
                index -= 1;
            }

            if (index != StoredCount)
            {
                Array.Copy(Items, sourceIndex: index, destinationArray: Items, destinationIndex: index + 1, length: StoredCount - index);
            }

            SortItem[] items = Items;
            items[index].Child = child;
            Items = items;
            SortItem[] items2 = Items;
            items2[index].SortValue = sortValue;
            Items = items2;
            result = index;
        }
        else
        {
            SortItem[] items3 = Items;
            items3[StoredCount].Child = child;
            Items = items3;
            SortItem[] items4 = Items;
            items4[StoredCount].SortValue = sortValue;
            Items = items4;
            result = StoredCount;
        }

        StoredCount += 1;
        return result;
    }

    // Engine.pas:1565
    public override void PersistFields(IPersister persister) => throw new NotSupportedException("Read/Write not supported (TESortNode)");

    // Engine.pas:1596
    public virtual void Sort()
    {
        if (!Sorted && StoredCount > 0)
        {
            SortItems(Items, first: 0, last: StoredCount - 1);
        }

        Sorted = true;
    }

    public bool Sorted { get; protected internal set; }

    private static void SortItems(Span<SortItem> sortList, int first, int last)
    {
        int leftIndex;
        do
        {
            leftIndex = first;
            int rightIndex = last;
            int sortValue = sortList[first + last >>> 1].SortValue;
            while (true)
            {
                if (sortValue > sortList[leftIndex].SortValue)
                {
                    leftIndex++;
                    continue;
                }
                while (sortValue < sortList[rightIndex].SortValue)
                {
                    rightIndex--;
                }
                if (leftIndex <= rightIndex)
                {
                    (sortList[rightIndex], sortList[leftIndex]) = (sortList[leftIndex], sortList[rightIndex]);
                    leftIndex++;
                    rightIndex--;
                }
                if (leftIndex > rightIndex)
                {
                    break;
                }
            }
            if (first < rightIndex)
            {
                SortItems(sortList, first, last: rightIndex);
            }
            first = leftIndex;
        }
        while (leftIndex < last);
    }

    public struct SortItem
    {
        public int SortValue { get; set; }
        public EngineObject Child { get; set; }

        // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
        public override readonly bool Equals(object? obj)
            => throw new NotSupportedException("SortItem does not support value equality or identity hashing (issue 417).");

        public override readonly int GetHashCode()
            => throw new NotSupportedException("SortItem does not support identity hashing on the game thread (issue 417).");
    }
}
