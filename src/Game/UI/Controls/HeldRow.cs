using Aow.Rtl;

namespace Aow.Game.UI.Controls;

// The row a list action uses. A sort scrolls that row into view. A rebuild scrolls it only when it
// was already visible, and otherwise leaves the offset, clamped to the new length.
internal static class HeldRow
{
    internal static int IndexOf(DelphiStringList items, Func<object?, bool> holds)
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (holds(items.Objects[i]))
            {
                return i;
            }
        }

        return -1;
    }

    internal static bool IsInView(int index, ListBox list)
    {
        if (index < 0)
        {
            return false;
        }

        int rows = list.VisibleRows < 1 ? 1 : list.VisibleRows;
        int start = list.ListOffset;
        return index >= start && index < start + rows;
    }

    internal static void Show(int index, VerticalScrollBar bar, ListBox list, bool intoView, params ListBox[] linked)
    {
        int start = list.ListOffset;
        if (intoView && index >= 0)
        {
            int rows = list.VisibleRows < 1 ? 1 : list.VisibleRows;
            if (index < start)
            {
                start = index;
            }
            else if (index >= start + rows)
            {
                start = index - rows + 1;
            }
        }

        if (start < 0)
        {
            start = 0;
        }

        int last = list.Items.Count - 1;
        if (last < 0)
        {
            last = 0;
        }

        if (start > last)
        {
            start = last;
        }

        list.ListOffset = start;
        foreach (ListBox linkedList in linked)
        {
            linkedList.ListOffset = start;
        }

        if (bar.Max < last)
        {
            bar.Max = last;
        }

        bar.Position = start;
    }
}
