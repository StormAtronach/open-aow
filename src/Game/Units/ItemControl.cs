// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Magic.Abilities;
using Aow.Rtl;

namespace Aow.Game.Units;

// items, change events, update lock, item change events, last ID, status
public sealed class ItemControl(CustomNode? owner) : EngineObject(owner)
{

    private readonly List<Item> _items = [];

    public event EventHandler? Changed;

    private int _updateLock;

    public event EventHandler<ItemEventArgs>? ItemChanged;

    private int _lastId;
    private Statuses _status;

    // Army.PAS:4647
    public override void Dispose()
    {
        BeginUpdate().KeepRaised();
        for (int i = _items.Count - 1; i >= 0; i--)
        {
            UnregisterItem(_items[i]);
        }

        _items.Clear();
        NotifyChanged();
        _items.Clear();
        ItemChanged = null;
        Changed = null;
        base.Dispose();
    }

    // Army.PAS:4660
    // The original ReadWrite reads ids 10 and on until the first absent or nil item, and writes the items
    // that have no owner at ids 10 and on. The slot is the id less 10. Preview and translate (smTextOnly)
    // skip unowned items (Army.PAS:4678).
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        _lastId = persister.Int32("LastId", _lastId);
        if (persister.Preview || persister.Translating())
        {
            persister.Skip("Items");
            return;
        }

        if (persister.Loading)
        {
            int slot = 0;
            Item? item;
            do
            {
                item = persister.CreatedSlot<Item>("Items", slot: slot, objectValue: null);
                if (item is not null)
                {
                    ValidateItem(item);
                    _items.Add(item);
                    item.Status |= ItemStatuses.Registered;
                }

                slot += 1;
            }
            while (item is not null);
            return;
        }

        int next = 0;
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].Owner is null)
            {
                _ = persister.CreatedSlot("Items", slot: next, objectValue: _items[i]);
                next += 1;
            }
        }
    }

    // Army.PAS:4707
    public Item this[int index] => _items[index];

    // Army.PAS:4712
    public int GetCount() => _items.Count;

    // Army.PAS:4717
    public Item? FindItem(int itemId) => _items.FindLast(item => item.ItemId == itemId);

    // Army.PAS:4733
    public void NotifyItemChanged(Item item)
    {
        EventHandler<ItemEventArgs>? handlers = ItemChanged;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(ItemChanged));
        handlers?.Invoke(this, e: new ItemEventArgs(item));
    }

    // Army.PAS:4738
    public void NotifyChanged()
    {
        if (_updateLock == 0)
        {
            EventHandler? handlers = Changed;
            EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(Changed));
            handlers?.Invoke(this, e: EventArgs.Empty);
        }
    }

    // Army.PAS:4743
    public HeldLock BeginUpdate()
    {
        _updateLock += 1;
        return new HeldLock("item control update", release: EndUpdate);
    }

    // Army.PAS:4748
    private void EndUpdate()
    {
        _updateLock -= 1;
        if (_updateLock == 0)
        {
            NotifyChanged();
        }
    }

    // Army.PAS:4754
    public int CreateUniqueId()
    {
        do
        {
            _lastId += 1;
            if (_lastId > 268435455)
            {
                _lastId = 0;
            }
        }
        while (_items.FindIndex(item => item.ItemId == _lastId) >= 0);
        return _lastId;
    }

    // Army.PAS:4766
    public void ValidateItem(Item item)
    {
        if (FindItem(item.ItemId) is not null)
        {
            item.ItemId = CreateUniqueId();
        }
    }

    // Army.PAS:4771
    public void UpdateLibraryItems()
    {
        using HeldLock update = BeginUpdate();
        for (int i = GetCount() - 1; i >= 0; i--)
        {
            _items[i].UpdateFromLibrary();
        }
    }

    // Army.PAS:4779
    public void RegisterItem(Item item)
    {
        if (!item.Status.Contains(ItemStatuses.Registered))
        {
            Item? existing = FindItem(item.ItemId);
            if (existing is not null && existing.Compare(item, engine: GetEngine()) && !existing.IsSpawned)
            {
                UnregisterItem(existing);
            }

            ValidateItem(item);
            item.Status |= ItemStatuses.Registered;
            _items.Add(item);
            if (_status.Contains(Statuses.Activated) && !item.Status.Contains(ItemStatuses.Activated))
            {
                item.Activate();
                if (item.IsDisposed)
                {
                    return;
                }
            }

            NotifyChanged();
        }
    }

    // Army.PAS:4796
    public void UnregisterItem(Item item)
    {
        if (item.Status.Contains(ItemStatuses.Registered))
        {
            _ = _items.Remove(item);
            item.Status &= ~ItemStatuses.Registered;
            if (item.Owner is null && !item.IsDisposed)
            {
                item.Dispose();
            }

            NotifyChanged();
        }
    }

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    private readonly record struct ItemOffer(Item Item, int Availability)
    {
        public bool Equals(ItemOffer other)
            => throw new NotSupportedException("ItemOffer does not support value equality or identity hashing (issue 417).");

        public override int GetHashCode()
            => throw new NotSupportedException("ItemOffer does not support identity hashing on the game thread (issue 417).");
    }

    // Army.PAS:4807
    public Item? GenerateItem(ItemTypes types, int minValue, int maxValue)
    {
        List<ItemOffer> list = [];
        for (int i = 0, last = GetCount() - 1; i <= last; i++)
        {
            Item item = _items[i];
            if (!item.IsSpawned && types.Contains(item.ItemType.ToFlag()))
            {
                int itemValue = item.ObtainValue;
                if (itemValue >= minValue && itemValue <= maxValue)
                {
                    list.Add(new ItemOffer(item, Availability: (int)item.Availability));
                }
            }
        }

        Item? result = list.Count != 0 ? list[list.PickWeightedIndex(weight: offer => offer.Availability, bonus: 1, generator: GetEngine().Random)].Item : null;
        return result;
    }

    // Army.PAS:4826
    public int GenerateItems(ItemTypes types, CustomNode owner, int budget)
    {
        int result = 0;
        List<ItemOffer> list = [];
        Item item;
        for (int i = 0, last = GetCount() - 1; i <= last; i++)
        {
            item = _items[i];
            if (types.Contains(item.ItemType.ToFlag()) && !item.IsSpawned)
            {
                list.Add(new ItemOffer(item, Availability: (int)item.Availability));
            }
        }

        DelphiRandomGenerator generator = GetEngine().Random;
        bool done = false;
        while (!done && list.Count != 0)
        {
            Item? candidate = list[list.PickWeightedIndex(weight: offer => offer.Availability, bonus: 1, generator: generator)].Item;
            int itemValue = candidate.ObtainValue;
            if (itemValue > budget)
            {
                int attempts = 10;
                int difference = Math.Abs(itemValue - budget);
                do
                {
                    item = list[list.PickWeightedIndex(weight: offer => offer.Availability, bonus: 1, generator: generator)].Item;
                    int distance = Math.Abs(item.ObtainValue - budget);
                    if (distance < difference)
                    {
                        difference = distance;
                        candidate = item;
                    }

                    attempts -= 1;
                }
                while (!(attempts == 0));
                if (budget < difference)
                {
                    candidate = null;
                    done = true;
                }
            }

            if (candidate is not null)
            {
                candidate.SetOwner(owner);
                list.RemoveAt(list.FindIndex(offer => ReferenceEquals(offer.Item, candidate)));
                budget -= candidate.ObtainValue;
                result += 1;
            }
        }
        return result;
    }

    // Army.PAS:4877
    public void Activate()
    {
        if (!_status.Contains(Statuses.Activated))
        {
            _status |= Statuses.Activated;
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                _items[i].Activate();
            }
        }
    }

    // Army.PAS:4887
    public void Deactivate()
    {
        if (_status.Contains(Statuses.Activated))
        {
            _status &= ~Statuses.Activated;
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                _items[i].Deactivate();
            }
        }
    }

    [Flags]
    public enum Statuses : byte
    {
        None = 0,
        Activated = 1 << 0,
    }
}
