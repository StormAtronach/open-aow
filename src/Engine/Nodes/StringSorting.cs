using Aow.Engine.Collections;

using Aow.Rtl;
using static Aow.Rtl.DelphiConversions;
using static Aow.Rtl.DelphiTextCompare;

namespace Aow.Engine.Nodes;

internal static class StringSorting
{
    internal static void SortStrings(this DelphiStringCollection strings, Func<string, string, object?, object?, int> compare, ReadOnlySpan<DelphiStringCollection> linkedStrings)
    {
        if (strings.Count == 0)
        {
            return;
        }

        // A compare that throws used to return with the lists still in update mode.
        strings.BeginUpdate();
        DelphiList<DelphiStringCollection>? lists = null;
        try
        {
            SortStringsContext context = default;
            context.Strings = strings;
            context.Compare = compare;
            // { Original unsigned test also takes an empty array. }
            if ((uint)(linkedStrings.Length - 1) >= 0)
            {
                lists = [];
                for (int i = 0, last = linkedStrings.Length - 1; i <= last; i++)
                {
                    linkedStrings[i].BeginUpdate();
                    _ = lists.Add(linkedStrings[i]);
                }

                context.ExchangeProc = EngineServices.ExchangeLinkedStrings;
                context.ExchangeData = lists;
            }

            int count = strings.Count;
            SortStringsContext.QuickSortStrings(ref context, first: 0, last: count - 1);
        }
        finally
        {
            if (lists is not null)
            {
                for (int i = 0, last = lists.Count - 1; i <= last; i++)
                {
                    if (lists[i] is { } linked)
                    {
                        linked.EndUpdate();
                    }
                }

                lists.Dispose();
            }

            strings.EndUpdate();
        }
    }

    internal static void SortStringsAscending(this DelphiStringCollection strings, ReadOnlySpan<DelphiStringCollection> linkedStrings) => strings.SortStrings(compare: CompareAscending, linkedStrings: linkedStrings);

    internal static void SortStringsDescending(this DelphiStringCollection strings, ReadOnlySpan<DelphiStringCollection> linkedStrings) => strings.SortStrings(compare: CompareDescending, linkedStrings: linkedStrings);

    internal static void SortStringsNumericalAscending(this DelphiStringCollection strings, ReadOnlySpan<DelphiStringCollection> linkedStrings) => strings.SortStrings(compare: CompareNumericalAscending, linkedStrings: linkedStrings);

    internal static void SortStringsNumericalDescending(this DelphiStringCollection strings, ReadOnlySpan<DelphiStringCollection> linkedStrings) => strings.SortStrings(compare: CompareNumericalDescending, linkedStrings: linkedStrings);

    internal static int CompareAscending(string firstText, string secondText, object? firstObject, object? secondObject)
    {
        int result = CompareText(firstText, secondText);
        return result == 0 ? firstText.Length - secondText.Length : result;
    }

    internal static int CompareDescending(string firstText, string secondText, object? firstObject, object? secondObject)
    {
        int result = CompareText(secondText, firstText);
        return result == 0 ? secondText.Length - firstText.Length : result;
    }

    internal static int CompareNumericalAscending(string firstText, string secondText, object? firstObject, object? secondObject)
    {
        int firstNumber = StrToIntDef(firstText, fallback: -1);
        int secondNumber = StrToIntDef(secondText, fallback: -1);
        return firstNumber - secondNumber;
    }

    internal static int CompareNumericalDescending(string firstText, string secondText, object? firstObject, object? secondObject)
    {
        int firstNumber = StrToIntDef(firstText, fallback: -1);
        int secondNumber = StrToIntDef(secondText, fallback: -1);
        return secondNumber - firstNumber;
    }
}
