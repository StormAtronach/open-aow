// Translated from Engine.pas.
using Aow.Rtl;

namespace Aow.Engine.Collections;

public struct SortStringsContext
{
    public DelphiStringCollection Strings { get; set; }
    public Func<string, string, object?, object?, int> Compare { get; set; }
    // The lists that move with the sorted one, and the step that moves them. Null when the sort has none.
    public Action<DelphiList<DelphiStringCollection>, int, int>? ExchangeProc { get; set; }
    public DelphiList<DelphiStringCollection>? ExchangeData { get; set; }

    internal static void QuickSortStrings(ref SortStringsContext context, int first, int last)
    {
        int leftIndex;
        do
        {
            leftIndex = first;
            int rightIndex = last;
            int middle = (first + last) >>> 1;
            string pivot = context.Strings[middle];
            object? pivotObject = context.Strings.Objects[middle];
            do
            {
                while (true)
                {
                    object? itemObject = context.Strings.Objects[leftIndex];
                    string itemText = context.Strings[leftIndex];
                    if (!(context.Compare(itemText, pivot, itemObject, pivotObject) < 0))
                    {
                        break;
                    }

                    leftIndex += 1;
                }

                while (true)
                {
                    object? itemObject = context.Strings.Objects[rightIndex];
                    string itemText = context.Strings[rightIndex];
                    if (!(context.Compare(itemText, pivot, itemObject, pivotObject) > 0))
                    {
                        break;
                    }

                    rightIndex -= 1;
                }

                if (leftIndex <= rightIndex)
                {
                    context.Strings.Exchange(leftIndex, second: rightIndex);
                    // SortStrings sets the data with the procedure.
                    context.ExchangeProc?.Invoke(context.ExchangeData!, leftIndex, rightIndex);

                    leftIndex += 1;
                    rightIndex -= 1;
                }
            }
            while (!(leftIndex > rightIndex));
            if (first < rightIndex)
            {
                QuickSortStrings(ref context, first, last: rightIndex);
            }

            first = leftIndex;
        }
        while (!(leftIndex >= last));
    }

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override readonly bool Equals(object? obj)
        => throw new NotSupportedException("SortStringsContext does not support value equality or identity hashing (issue 417).");

    public override readonly int GetHashCode()
        => throw new NotSupportedException("SortStringsContext does not support identity hashing on the game thread (issue 417).");
}
