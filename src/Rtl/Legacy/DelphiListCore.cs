namespace Aow.Rtl;

// The TList algorithms of DelphiList<T>: the spare slot, the pointer index and the Delphi quicksort.
internal static class DelphiListCore
{
    private interface ICompare<T>
    {
        int Compare(T left, T right);
    }

    private readonly struct TypedCompare<T>(Comparison<T?> compare) : ICompare<T?>
        where T : class
    {
        // The default hash reaches the identity hash of a reference field, and game code takes no identity hash (issue 417).
        public override int GetHashCode()
            => throw new NotSupportedException("TypedCompare does not support identity hashing on the game thread (issue 417).");

        public int Compare(T? left, T? right) => compare(left, right);
    }

    // A comparer of a type derived from the element type, for a list whose owner admits only that
    // type. Each slot is such an item or empty, so the narrowing conversion holds.
    private readonly struct NarrowCompare<T, TItem>(Comparison<TItem?> compare) : ICompare<T?>
        where T : class
        where TItem : class, T
    {
        // The default hash reaches the identity hash of a reference field, and game code takes no identity hash (issue 417).
        public override int GetHashCode()
            => throw new NotSupportedException("NarrowCompare does not support identity hashing on the game thread (issue 417).");

        public int Compare(T? left, T? right) => compare((TItem?)left, (TItem?)right);
    }

    // CLASSES.PAS TList.Error.
    internal static void Error(string message, int value) => throw new ArgumentOutOfRangeException(paramName: null, message: DelphiFormat.Format(message, value));

    internal static int Growth(int capacity) => capacity > 64 ? capacity / 4 : capacity > 8 ? 16 : 4;

    internal static void Check(int index, int count)
    {
        if (index < 0 || index >= count)
        {
            Error("List index out of bounds (%d)", value: index);
        }
    }

    internal static void CheckInsert(int index, int count)
    {
        if (index < 0 || index > count)
        {
            Error("List index out of bounds (%d)", value: index);
        }
    }

    internal static void SetCount<T>(ref T[] items, ref int count, int newCount)
    {
        if (newCount is < 0 or > 134217727)
        {
            Error("List count out of bounds (%d)", value: newCount);
        }

        if (newCount > items.Length)
        {
            SetCapacity(ref items, count, newCapacity: newCount);
        }

        if (newCount > count)
        {
            Array.Clear(items, index: count, length: newCount - count);
        }

        count = newCount;
    }

    internal static void SetCapacity<T>(ref T[] items, int count, int newCapacity)
    {
        if (newCapacity < count || newCapacity > 134217727)
        {
            Error("List capacity out of bounds (%d)", value: newCapacity);
        }

        Array.Resize(ref items, newSize: newCapacity);
    }

    internal static void InsertAt<T>(T[] items, ref int count, int index, T item)
    {
        Array.Copy(items, sourceIndex: index, destinationArray: items, destinationIndex: index + 1, length: count - index);
        items[index] = item;
        count++;
    }

    // CLASSES.PAS TList.Delete leaves the spare slot at List[Count].
    internal static void Delete<T>(T[] items, ref int count, int index)
    {
        Check(index, count);
        count--;
        Array.Copy(items, sourceIndex: index + 1, destinationArray: items, destinationIndex: index, length: count - index);
    }

    internal static bool Same(object? left, object? right)
        => ReferenceEquals(left, right) || (left is IPointerBox leftBox && right is IPointerBox rightBox &&
        ReferenceEquals(leftBox.StorageIdentity, rightBox.StorageIdentity) && leftBox.ByteIndex == rightBox.ByteIndex);

    internal static int IndexOf<T>(T[] items, int count, T item)
    {
        for (int i = 0; i < count; i++)
        {
            if (Same(items[i], item))
            {
                return i;
            }
        }

        return -1;
    }

    internal static int Remove<T>(T[] items, ref int count, T item)
    {
        int index = IndexOf(items, count, item);
        if (index >= 0)
        {
            Delete(items, ref count, index);
        }

        return index;
    }

    internal static void Exchange<T>(T[] items, int count, int first, int second)
    {
        Check(first, count);
        Check(second, count);
        (items[first], items[second]) = (items[second], items[first]);
    }

    internal static void Pack<T>(T[] items, ref int count)
    {
        for (int i = count - 1; i >= 0; i--)
        {
            if (items[i] is null)
            {
                Delete(items, ref count, index: i);
            }
        }
    }

    internal static void Sort<T>(T?[] items, int count, Comparison<T?> compare)
        where T : class
    {
        if (count > 0)
        {
            QuickSort(items, first: 0, last: count - 1, compare: new TypedCompare<T>(compare));
        }
    }

    internal static void SortStable<T>(T?[] items, int count, Comparison<T?> compare)
        where T : class
        => SortStable(items, count, compare: new TypedCompare<T>(compare));

    internal static void SortAs<T, TItem>(T?[] items, int count, Comparison<TItem?> compare)
        where T : class
        where TItem : class, T
    {
        if (count > 0)
        {
            QuickSort(items, first: 0, last: count - 1, compare: new NarrowCompare<T, TItem>(compare));
        }
    }

    internal static void SortStableAs<T, TItem>(T?[] items, int count, Comparison<TItem?> compare)
        where T : class
        where TItem : class, T
        => SortStable(items, count, compare: new NarrowCompare<T, TItem>(compare));

    private static void SortStable<T, TCompare>(T[] items, int count, TCompare compare)
        where TCompare : ICompare<T>
    {
        for (int i = 1; i < count; i++)
        {
            T item = items[i];
            int position = i - 1;
            while (position >= 0 && compare.Compare(items[position], item) > 0)
            {
                items[position + 1] = items[position];
                position--;
            }

            items[position + 1] = item;
        }
    }

    // CLASSES.PAS TList.QuickSort. Pivot is the stored element. Equal keys keep the Delphi swap order.
    private static void QuickSort<T, TCompare>(T[] items, int first, int last, TCompare compare)
        where TCompare : ICompare<T>
    {
        int leftIndex;
        do
        {
            leftIndex = first;
            int rightIndex = last;
            T pivot = items[(first + last) >> 1];
            do
            {
                while (compare.Compare(items[leftIndex], pivot) < 0)
                {
                    leftIndex++;
                }

                while (compare.Compare(items[rightIndex], pivot) > 0)
                {
                    rightIndex--;
                }

                if (leftIndex <= rightIndex)
                {
                    (items[leftIndex], items[rightIndex]) = (items[rightIndex], items[leftIndex]);
                    leftIndex++;
                    rightIndex--;
                }
            }
            while (leftIndex <= rightIndex);
            if (first < rightIndex)
            {
                QuickSort(items, first, last: rightIndex, compare);
            }

            first = leftIndex;
        }
        while (leftIndex < last);
    }
}
