using Aow.Rtl;

namespace Aow.Game.UI.Controls;

// The row a list action uses. A sort keeps that row and scrolls it into view.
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

    internal static void Show(int index, VerticalScrollBar bar, ListBox list, params ListBox[] linked)
    {
        if (index < 0)
        {
            return;
        }

        int rows = list.VisibleRows < 1 ? 1 : list.VisibleRows;
        int start = list.ListOffset;
        if (index < start)
        {
            start = index;
        }
        else if (index >= start + rows)
        {
            start = index - rows + 1;
        }

        if (start < 0)
        {
            start = 0;
        }

        list.ListOffset = start;
        foreach (ListBox linkedList in linked)
        {
            linkedList.ListOffset = start;
        }

        int max = list.Items.Count - 1;
        if (max < 0)
        {
            max = 0;
        }

        if (bar.Max < max)
        {
            bar.Max = max;
        }

        bar.Position = start;
    }
}
