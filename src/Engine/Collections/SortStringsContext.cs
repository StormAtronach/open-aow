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

    internal static void QuickSortStrings(ref SortStringsContext context, int L, int R)
    {
        int i;
        do
        {
            i = L;
            int j = R;
            int m = (L + R) >>> 1;
            string p = context.Strings[m];
            object? po = context.Strings.Objects[m];
            do
            {
                while (true)
                {
                    object? item = context.Strings.Objects[i];
                    string stringsItem = context.Strings[i];
                    if (!(context.Compare(stringsItem, p, item, po) < 0))
                    {
                        break;
                    }

                    i += 1;
                }

                while (true)
                {
                    object? item = context.Strings.Objects[j];
                    string stringsItem = context.Strings[j];
                    if (!(context.Compare(stringsItem, p, item, po) > 0))
                    {
                        break;
                    }

                    j -= 1;
                }

                if (i <= j)
                {
                    context.Strings.Exchange(i, second: j);
                    // SortStrings sets the data with the procedure.
                    context.ExchangeProc?.Invoke(context.ExchangeData!, i, j);

                    i += 1;
                    j -= 1;
                }
            }
            while (!(i > j));
            if (L < j)
            {
                QuickSortStrings(ref context, L, R: j);
            }

            L = i;
        }
        while (!(i >= R));
    }

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override readonly bool Equals(object? obj)
        => throw new NotSupportedException("SortStringsContext does not support value equality or identity hashing (issue 417).");

    public override readonly int GetHashCode()
        => throw new NotSupportedException("SortStringsContext does not support identity hashing on the game thread (issue 417).");
}
