// Translated from Engine.pas.

namespace Aow.Engine.Nodes;

// { Engine.TEInverseSortNode: the same, sorted the other way }
public class InverseSortedNode(CustomNode? owner) : SortedNode(owner)
{
    public new const int ClassId = 262;

    // Engine.pas:1635
    public override int AddSortChild(EngineObject child, int sortValue)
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
            while (index > 0 && sortValue < Items[index - 1].SortValue)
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

    // Engine.pas:1658
    public override void Sort()
    {
        if (!Sorted && StoredCount > 0)
        {
            InverseSortItems(Items, first: 0, last: StoredCount - 1);
        }

        Sorted = true;
    }

    private static void InverseSortItems(Span<SortItem> sortList, int first, int last)
    {
        int leftIndex;
        do
        {
            leftIndex = first;
            int rightIndex = last;
            int sortValue = sortList[first + last >>> 1].SortValue;
            while (true)
            {
                if (sortValue < sortList[leftIndex].SortValue)
                {
                    leftIndex++;
                    continue;
                }
                while (sortValue > sortList[rightIndex].SortValue)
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
                InverseSortItems(sortList, first, last: rightIndex);
            }
            first = leftIndex;
        }
        while (leftIndex < last);
    }
}
