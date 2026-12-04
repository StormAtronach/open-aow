#nullable disable warnings
// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Magic.Abilities;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Units;

// inherited children, update lock. change event
public class ItemList(CustomNode? owner) : ObservableNode(owner), IChildList<Item>, IItemHolder
{
    /// <summary>The items of this list.</summary>
    public ItemCollection Items => new(this);

    // The child in slot index, read as the original reads the list, without a range check.
    public Item this[int index] => Items[index];

    // An item list takes items only. A list of one kind of item narrows that through AcceptsItem,
    // and cannot widen it.
    protected sealed override bool AcceptsChild(EngineObject child) => child is Item item && AcceptsItem(item);

    protected virtual bool AcceptsItem(Item item) => true;

    int IChildSink<Item>.AddChild(Item child) => AddChild(child);

    private NotifyEvent<object>? _changed;

    internal void SetChangedHandler(NotifyEvent<object>? handler) => _changed = handler;

    public override void MainPersist(IPersister persister)
    {
        base.MainPersist(persister);
        if (persister.Loading)
        {
            for (int i = 0, last = Count - 1; i <= last; i++)
            {
                if (GetChild(i) is Item loaded)
                {
                    loaded.DisposeIfUnheld();
                }
            }
        }
    }

    // Army.PAS:4546
    public override void Clear()
    {
        for (int i = Count - 1; i >= 0; i--)
        {
            if (GetChild(i) is not null)
            {
                EngineObject child = this[i];
                if (child is not null)
                {
                    if (child.Owner != this)
                    {
                        if (child is Item loose)
                        {
                            loose.DisposeIfUnheld();
                        }

                        DeleteChildAt(i);
                    }
                    else
                    {
                        child.SetOwner(null);
                    }
                }
            }
        }

        base.Clear();
    }

    // Army.PAS:4531
    public override void DestroyAllChildren()
    {
        Clear();
        base.DestroyAllChildren();
    }

    // Army.PAS:4564
    protected override void OnChange()
    {
        base.OnChange();
        _changed?.Invoke(this);
    }

    // Army.PAS:4587
    public virtual Item? GetItem(int index) => Items.GetItem(index);

    // Army.PAS:4596
    public virtual MapCoordinate GetLocation() => MapCoordinate.None;

    // Army.PAS:4570
    public Item? FindItem(int itemId) => Items.FindItem(itemId);

    // Army.PAS:4593
    public void Update() => Items.Update();

    // Army.PAS:4609
    public void SortOnName() => Items.SortOnName();

    // Army.PAS:4619
    public void SortOnType() => Items.SortOnType();

    // Army.PAS:4622
    public void RegisterItems() => Items.RegisterItems();

    // Army.PAS:4633
    public new void LockChanged() => base.LockChanged();

    // Army.PAS:4636
    public new void UnlockChanged() => base.UnlockChanged();

    public static int CompareItemNames(Item item1, Item item2) => item1 is not null && item2 is not null
        ? DelphiTextCompare.CompareText(item1.OwnerName, item2.OwnerName)
        : 0;
}
