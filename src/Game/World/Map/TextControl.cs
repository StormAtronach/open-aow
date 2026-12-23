// Translated from AoWE.pas.
using System.Globalization;
using Aow.Engine.Nodes;

using Aow.Rtl;

namespace Aow.Game.World.Map;

// inherits the children list
public sealed class TextControl(CustomNode? owner) : OwningNode(owner), IChildList<TextControlItem>
{
    private HashSet<int> _missingIds;
    private HashSet<int> _missingIndexes;

    // The child in slot index. An index past the end names this list and throws.
    // AcceptsChild admits only a TextControlItem, so the cast never fails.
    public TextControlItem this[int index] => (uint)index >= (uint)Count
        ? throw new ArgumentOutOfRangeException(paramName: null, message: MissingIndex(index))
        : GetChild<TextControlItem>(index);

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

    private string MissingIndex(int index)
    {
        string name = ListName();
        HashSet<int> seen = _missingIndexes ??= [];
        if (seen.Add(index))
        {
            HostLog.Warning(RtlHost.Logger, text: string.Create(CultureInfo.InvariantCulture, handler: $"{name} has no text at index {index}."));
        }

        return string.Create(CultureInfo.InvariantCulture, handler: $"List index out of bounds ({index}) in {name}.");
    }

    private string ListName()
    {
        GameEngine engine = FindEngine();
        if (engine is null)
        {
            return "TextControl";
        }

        if (ReferenceEquals(this, engine.GamePack.TextControl))
        {
            return "TEXT.PFS";
        }

        StrategicMap map = engine.StrategicMapOrNull;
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
