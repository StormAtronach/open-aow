// Translated from AoWE.pas.
using System.Globalization;
using Aow.Engine.Nodes;

using Aow.Rtl;

namespace Aow.Game.World.Map;

// inherits the children list
public sealed class TextControl(CustomNode? owner) : OwningNode(owner), IChildList<TextControlItem>
{
    private HashSet<int>? _missingIds;

    // The child in slot index, read as the original reads the list, without a range check.
    // AcceptsChild admits only a TextControlItem, so the cast never fails.
    public TextControlItem this[int index] => GetChild<TextControlItem>(index);

    protected sealed override bool AcceptsChild(EngineObject child) => child is TextControlItem;

    int IChildSink<TextControlItem>.AddChild(TextControlItem child) => AddChild(child);

    // Structur.PAS:4419
    public TextControlItem? GetItem(int index) => index >= 0 && index < Count ? this[index] : null;

    // Structur.PAS:4426
    public void Delete(int index)
    {
        if (GetItem(index) is not null)
        {
            GetItem(index)?.Dispose();
        }
    }

    // Structur.PAS:4431
    public TextControlItem New() => new(this);

    // Structur.PAS:4436
    public TextControlItem? FindId(int id)
    {
        int i = Count;
        return this.FindLast(item => item.Id == id);
    }

    // Structur.PAS:4458
    public void Sort() => SortChildrenStable<TextControlItem>(CompareTextControlItems);

    // Structur.PAS:4463
    public int IndexOf(TextControlItem item) => FindChildIndex(item);

    // Structur.PAS:4468
    public void RetrieveText(int id, DelphiStringCollection text)
    {
        text.Clear();
        TextControlItem? item = FindId(id);
        if (item is not null)
        {
            text.Text = item.Text.Text;
        }
        else
        {
            NoteMissingId(id);
        }
    }

    private void NoteMissingId(int id)
    {
        HashSet<int> seen = _missingIds ??= [];
        if (!seen.Add(id))
        {
            return;
        }

        string name = ListName();
        HostLog.Warning(RtlHost.Logger, text: string.Create(CultureInfo.InvariantCulture, handler: $"{name} has no text {id}."));
    }

    private string ListName()
    {
        GameEngine? engine = FindEngine();
        GamePack? pack = engine?.GamePackOrNull;
        if (pack is not null && ReferenceEquals(this, pack.TextControl))
        {
            return "TEXT.PFS";
        }

        StrategicMap? map = engine?.StrategicMapOrNull;
        if (map is not null && ReferenceEquals(this, map.TextControl))
        {
            string fileName = map.FileName;
            return fileName.Length == 0 ? "StrategicMap" : Path.GetFileName(fileName);
        }

        return "TextControl";
    }

    public static int CompareTextControlItems(TextControlItem item1, TextControlItem item2)
    {
        int number = item1.Id - item2.Id;
        if (number == 0)
        {
            number = item1.Text.Count - item2.Text.Count;
        }
        return number;
    }
}
