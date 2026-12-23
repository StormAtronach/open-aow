// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.AI.Groups;
using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.World.Map;

namespace Aow.Game.Units;

// The original's TUnitUserList derives from TUnitList. The port's list holds its troops as
// references in its node children (it routes messages to them and notifies their changes) and
// reads them through Units. AddUnit does not set the owner. A troop's owner stays where the
// caller left it, including this list when the caller sets that owner. The members below that
// carry a Unit.PAS line are TUnitList's part, with the reference writes TUnitUserList overrides.
public sealed class UnitUserList(CustomNode? owner) : ObservableNode(owner), IChildList<Troop>, IUnitHolder
{
    // The troop in slot index, without a range check.
    public Troop this[int index] => Units[index];

    // A unit user list takes troops only.
    protected sealed override bool AcceptsChild(EngineObject child) => child is Troop;

    int IChildSink<Troop>.AddChild(Troop child) => AddChild(child);

    /// <summary>The troops of this list.</summary>
    public UnitCollection Units => new(this);

    // Unit.PAS:2294. The load releases the reference each loaded child took when it was created.
    public override void MainPersist(IPersister persister)
    {
        base.MainPersist(persister);
        if (persister.Loading)
        {
            for (int index = 0, last = Units.Count - 1; index <= last; index++)
            {
                _ = Units[index].Release();
            }
        }
    }

    // Unit.PAS:2380
    public override void Clear()
    {
        // Pop from the back before dropping so re-entrant SetOwner(null) or notification callbacks
        // cannot find the same slot again, and any troop a callback adds during Clear is also drained.
        // Terminates for any callback that inserts finitely many troops (no product subscriber adds).
        while (Count > 0)
        {
            int index = Count - 1;
            EngineObject? child = GetChild(index);
            DeleteChildAt(index);
            if (child is Troop troop)
            {
                DropHeldTroop(troop);
            }
            else if (child is not null)
            {
                _ = child.Release();
            }
        }
    }

    // Raw slot operations bypass holder pins and reference counts, so they are barred on this list.
    public override void SetChild(int index, EngineObject? child)
        => throw new NotSupportedException("UnitUserList manages troop slots through AddUnit, SetUnit, DeleteUnit, RemoveChild, and Clear.");

    public override int DropChild(EngineObject child)
        => throw new NotSupportedException("UnitUserList manages troop slots through DeleteUnit, RemoveChild, and Clear.");

    public override void ClearChildren()
        => throw new NotSupportedException("UnitUserList manages troop slots through Clear.");

    // A scope troop ends when this list is its holder. A retired troop disposes when its last pin
    // releases. A counted troop is released once. A scope troop another list owns stays alive.
    // Clear and SetUnit call this method. RemoveChild stays release-only, because SetOwner moves a
    // troop through it while the owner is still this list. The owner clear does not call SetOwner,
    // because SetOwner routes through RemoveChild.
    private void DropHeldTroop(Troop troop)
    {
        if (troop.IsDisposed)
        {
            troop.DropDisposedHolderPin();
            return;
        }

        if (troop.IsScopeTemporary && (troop.Owner is null || ReferenceEquals(troop.Owner, this)))
        {
            if (ReferenceEquals(troop.Owner, this))
            {
                troop.SetOwnerWithoutNotify(null);
            }

            troop.DiscardScope();
        }
        else
        {
            if (troop.IsRetired && ReferenceEquals(troop.Owner, this))
            {
                troop.SetOwnerWithoutNotify(null);
            }

            if (!troop.ReleaseHolderPin())
            {
                _ = troop.Release();
            }
        }
    }

    // Unit.PAS:2184
    public override void DestroyAllChildren() => Clear();

    // Unit.PAS:2162
    public override int RemoveChild(EngineObject? child)
    {
        int result = base.RemoveChild(child);
        if (result != -1)
        {
            if (child is Troop troop)
            {
                if (troop.IsDisposed)
                {
                    troop.DropDisposedHolderPin();
                    return result;
                }

                // Release-only. SetOwner moves a troop to a new owner through this path while the
                // owner is still this list, and the troop lives on with its new owner. A real
                // removal ends a scope troop through DeleteUnit, Clear or SetUnit instead.
                if (troop.IsScopeTemporary && troop.Owner is null)
                {
                    troop.DiscardScope();
                }
                else if (!troop.ReleaseHolderPin())
                {
                    _ = troop.Release();
                }
            }
            else
            {
                // Found in the list, so it is not empty.
                _ = child!.Release();
            }
        }

        return result;
    }

    // Unit.PAS:2167
    public override int AddChild(EngineObject? child)
    {
        // The check refuses a child that is not a troop before the troop is read.
        CheckChild(child);
        // A unit user list takes a troop, never an empty slot.
        if (CanAddUnit((Troop)child!))
        {
            _ = child!.AddRef();
            int index;
            try
            {
                index = AppendChild(child);
            }
            catch
            {
                _ = child.Release();
                throw;
            }

            if (child is Troop troop)
            {
                _ = troop.AddHolderPin();
            }

            if (UpdateCount == 0)
            {
                try
                {
                    RaiseChange(ObservableChange.Added(index, item: child));
                }
                catch
                {
                    if (IndexOfChild(child) != -1)
                    {
                        _ = base.DropChild(child);
                        if (child is Troop pinned)
                        {
                            if (pinned.IsDisposed)
                            {
                                pinned.DropDisposedHolderPin();
                            }
                            else if (!pinned.ReleaseHolderPin())
                            {
                                _ = pinned.Release();
                            }
                        }
                        else
                        {
                            _ = child.Release();
                        }
                    }

                    throw;
                }
            }

            return index;
        }

        return -1;
    }

    // Unit.PAS:2362
    public PlayerId? GetPlayer() => null;

    // Unit.PAS:2366
    public int GetStrength(DamageType damageType) => Units.GetStrength(damageType);

    // Unit.PAS:2373
    public int GetStrengthMax(DamageTypes damageTypes) => Units.GetStrengthMax(damageTypes);

    // Unit.PAS:2356
    public MapCoordinate GetLocation() => MapCoordinate.None;

    void IUnitHolder.NotifyChildChanged(Troop child) => NotifyChildChanged(child);

    // Unit.PAS:2338
    public void SortUnits() => Units.Sort();

    // Unit.PAS:2349
    public void SortOnMoves() => Units.SortOnMoves();

    // Unit.PAS:2188
    public bool CanAddUnit(Troop troop) => troop.CanAddToList(Units);

    // Unit.PAS:2192
    public bool CanDeleteUnit(Troop troop) => true;

    // Unit.PAS:2386
    public bool AddUnit(Troop troop)
    {
        if (CanAddUnit(troop))
        {
            _ = AddChild(troop);
            return true;
        }

        return false;
    }

    // Unit.PAS:2396
    public bool DeleteUnit(Troop troop)
    {
        if (CanDeleteUnit(troop))
        {
            int removed = RemoveChild(troop);
            if (removed != -1 && troop is not null && troop.IsScopeTemporary && ReferenceEquals(troop.Owner, this))
            {
                // A real removal ends a scope troop this list owns. The owner clear does not call
                // SetOwner, because SetOwner routes through RemoveChild.
                troop.SetOwnerWithoutNotify(null);
                troop.DiscardScope();
            }

            return true;
        }

        return false;
    }

    // Unit.PAS:2201
    public bool AddUnits(UnitCollection units)
    {
        for (int index = units.Count - 1; index >= 0; index--)
        {
            _ = AddUnit(units.GetUnit(index));
        }

        return true;
    }

    // Unit.PAS:2406
    public void AddUnits(UnitCollection units, int selection)
    {
        for (int index = 0, last = units.Count - 1; index <= last; index++)
        {
            if (((1 << index) & selection) != 0)
            {
                _ = AddUnit(units.GetUnit(index));
            }
        }
    }

    // Unit.PAS:2217
    public int IndexOf(Troop? troop) => Units.IndexOf(troop);

    // Unit.PAS:2221
    public int IndexOfId(int id) => Units.IndexOfId(id);

    // Unit.PAS:2231
    public int IndexOfBehavior(GroupBehavior behavior) => Units.IndexOfBehavior(behavior);

    // Unit.PAS:2243
    public int IndexOfGroup(AIGroup group) => Units.IndexOfGroup(group);

    // Unit.PAS:2253
    public int IndexOfGroupId(int id) => Units.IndexOfGroupId(id);

    // Unit.PAS:2265
    public Troop? FindId(int id) => Units.FindId(id);

    // Unit.PAS:2277
    public Troop GetUnit(int index) => Units.GetUnit(index);

    // Unit.PAS:2287
    public void SetUnit(int index, Troop troop)
    {
        CheckChild(troop);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        if (troop is not null && troop.IsDisposed)
        {
            throw new ObjectDisposedException(troop.GetType().FullName);
        }

        EngineObject? previous = index < Count ? GetChild(index) : null;
        if (index < Count && ReferenceEquals(previous, troop))
        {
            return;
        }

        if (index >= Count)
        {
            // Pads the slots up to index with empty ones, as the original adds nil slots.
            PlaceChild(index, child: null);
        }

        if (GetChild(index) is Troop occupied)
        {
            PlaceChild(index, child: null);
            DropHeldTroop(occupied);
            // Re-read the slot so any troop a disposal callback wrote into this slot is dropped cleanly
            // before PlaceChild writes the incoming troop. Terminates for any finite callback chain.
            while (index < Count && GetChild(index) is Troop callbackTroop)
            {
                PlaceChild(index, child: null);
                DropHeldTroop(callbackTroop);
            }
        }

        PlaceChild(index, child: troop);
        _ = troop?.AddHolderPin();
        if (UpdateCount == 0)
        {
            try
            {
                RaiseChange(ObservableChange.Replaced(index, item: troop, previous: previous));
            }
            catch
            {
                if (index < Count && ReferenceEquals(GetChild(index), troop))
                {
                    PlaceChild(index, child: null);
                    if (troop is not null)
                    {
                        if (troop.IsDisposed)
                        {
                            troop.DropDisposedHolderPin();
                        }
                        else
                        {
                            _ = troop.ReleaseHolderPin();
                        }
                    }
                }

                throw;
            }
        }
    }
}
