using System.Globalization;
using System.Runtime.InteropServices;

using Aow.Engine.Nodes;
using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Engine.Collections;

/// <summary>
/// The weighted pick of <c>RandomChanceItemB</c> and the quicksort of <c>QuickSortDoubleItem</c>
/// (Engine.pas). The pick draws once from the generator it is given and does not reseed. The sort swaps equal keys, and the pivot
/// index is <c>(left + right) &gt;&gt;&gt; 1</c>.
/// </summary>
public static class DelphiListOperations
{
    /// <summary>
    /// The index <c>RandomChanceItemB</c> returns. An empty list returns -1. A non-positive
    /// <c>weight(item) + bonus</c> adds nothing. The positive total is a checked sum. A non-empty
    /// list whose positive total is 0 throws, in place of the original read past the buffer.
    /// <paramref name="weight"/> returns the same value for the same item for the whole call, as the
    /// original stored column did.
    /// </summary>
    public static int PickWeightedIndex<T>(this IReadOnlyList<T> items, Func<T, int> weight, int bonus, DelphiRandomGenerator generator)
    {
        if (items.Count == 0)
        {
            return -1;
        }

        int total = 0;
        for (int i = 0; i < items.Count; i++)
        {
            int chance = unchecked(weight(items[i]) + bonus);
            if (chance > 0)
            {
                total = checked(total + chance);
            }
        }

        if (total == 0)
        {
            throw new InvalidOperationException("A non-empty weighted list has no positive weight.");
        }

        int draw = generator.Next(total);
        int result = 0;
        int runningTotal = 0;
        int firstChance = unchecked(weight(items[0]) + bonus);
        if (firstChance > 0)
        {
            runningTotal += firstChance;
        }

        while (runningTotal <= draw)
        {
            result += 1;
            int chance = unchecked(weight(items[result]) + bonus);
            if (chance > 0)
            {
                runningTotal += chance;
            }
        }

        return result;
    }

    /// <summary>
    /// Sorts <paramref name="items"/> with the quicksort of <c>QuickSortDoubleItem</c>. An integer
    /// key sort goes through <see cref="SortDelphiAscending"/> or <see cref="SortDelphiDescending"/>.
    /// This entry point serves a comparison that is not a single integer key.
    /// </summary>
    public static void SortDelphi<T>(this List<T> items, Comparison<T> compare)
    {
        if (items.Count == 0)
        {
            return;
        }

        QuickSort(CollectionsMarshal.AsSpan(items), first: 0, last: items.Count - 1, compare: compare);
    }

    /// <summary>
    /// Sorts by <paramref name="key"/> ascending. Under <see cref="GateSwitches.EmulateOriginalBugs"/>
    /// the order is the unchecked subtraction <c>key(left) - key(right)</c>. With the switch off the
    /// order is <see cref="int.CompareTo(int)"/>. <paramref name="key"/> returns the same value for
    /// the same item for the whole call, as the original stored column did.
    /// </summary>
    public static void SortDelphiAscending<T>(this List<T> items, Func<T, int> key)
        => items.SortDelphi((left, right) => GateSwitches.EmulateOriginalBugs
            ? unchecked(key(left) - key(right))
            : key(left).CompareTo(key(right)));

    /// <summary>
    /// Sorts by <paramref name="key"/> descending. Under <see cref="GateSwitches.EmulateOriginalBugs"/>
    /// the order is the unchecked subtraction <c>key(right) - key(left)</c>. With the switch off the
    /// order is <see cref="int.CompareTo(int)"/>. <paramref name="key"/> returns the same value for
    /// the same item for the whole call, as the original stored column did.
    /// </summary>
    public static void SortDelphiDescending<T>(this List<T> items, Func<T, int> key)
        => items.SortDelphi((left, right) => GateSwitches.EmulateOriginalBugs
            ? unchecked(key(right) - key(left))
            : key(right).CompareTo(key(left)));

    /// <summary>
    /// The item at <paramref name="index"/> when the index is inside the list, and
    /// <paramref name="defaultValue"/> otherwise, a negative index included. This is the read of
    /// the Delphi number lists (<c>TIntegerList.Get</c>, Engine.pas:3343), which returns the list's
    /// default past the end. It does not draw and it does not grow the list.
    /// </summary>
    public static T ItemOrDefault<T>(this IReadOnlyList<T> items, int index, T defaultValue)
        => index >= 0 && index < items.Count ? items[index] : defaultValue;

    /// <summary>
    /// Writes <paramref name="value"/> at <paramref name="index"/>. When the index is past the end
    /// the list first grows to <c>index + 1</c> items, each new item <paramref name="fill"/>. This
    /// is the write of the Delphi number lists (<c>TIntegerList.Put</c>, Engine.pas:3397, and
    /// <c>SetCount</c>, Engine.pas:3428, which fills the gap with the list's default). A negative
    /// index throws "List index out of bounds (N)", as <c>Put</c> does. An index at or above
    /// <see cref="EngineServices.MaxListSize"/> throws "List count out of bounds (N)" with the new
    /// count, as <c>SetCount</c> does when the new count passes that bound. Both throw before the
    /// list changes, with no parameter name, as the Delphi <c>Error</c> does.
    /// </summary>
    public static void SetGrowing<T>(this List<T> items, int index, T value, T fill)
    {
        if (index < 0)
        {
            throw new ArgumentOutOfRangeException(paramName: null, message: $"List index out of bounds ({index.ToString(CultureInfo.InvariantCulture)})");
        }

        if (index >= EngineServices.MaxListSize)
        {
            int count = unchecked(index + 1);
            throw new ArgumentOutOfRangeException(paramName: null, message: $"List count out of bounds ({count.ToString(CultureInfo.InvariantCulture)})");
        }

        while (items.Count <= index)
        {
            items.Add(fill);
        }

        items[index] = value;
    }

    // Engine.pas QuickSortDoubleItem. A compare of 0 stops both scans, then the two positions exchange.
    private static void QuickSort<T>(Span<T> items, int first, int last, Comparison<T> compare)
    {
        int leftIndex;
        do
        {
            leftIndex = first;
            int rightIndex = last;
            T pivot = items[(first + last) >>> 1];
            while (true)
            {
                if (compare(items[leftIndex], pivot) < 0)
                {
                    leftIndex++;
                    continue;
                }

                while (compare(items[rightIndex], pivot) > 0)
                {
                    rightIndex--;
                }

                if (leftIndex <= rightIndex)
                {
                    (items[rightIndex], items[leftIndex]) = (items[leftIndex], items[rightIndex]);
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
                QuickSort(items, first, last: rightIndex, compare: compare);
            }

            first = leftIndex;
        }
        while (leftIndex < last);
    }
}
