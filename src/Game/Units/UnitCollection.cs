using System.Collections;

using Aow.Engine.Nodes;

using Aow.Game.AI.Groups;
using Aow.Game.Combat;

using Aow.Game.Magic.Abilities;
using Aow.Rtl;

namespace Aow.Game.Units;

/// <summary>
/// The troops of an army, a unit list, a unit user list or an AI group, in the holder's child
/// slots and their stored order. The holder owns the slots. An army and a unit list own the troops
/// they add. A unit user list and an AI group hold references and release them. The holder checks
/// each troop that enters,
/// notifies its changes, routes messages to its troops and stores the slots. This collection reads
/// them typed and sorts them. A default value has no holder and throws on use, as a missing list
/// does.
/// </summary>
public readonly struct UnitCollection : IReadOnlyList<Troop>
{
    private readonly IUnitHolder _hooks;

    // An army, a unit list, a unit user list and an AI group admit only troops (AcceptsChild), so
    // every slot holds a troop or is empty.
    internal UnitCollection(Army holder)
    {
        Holder = holder;
        _hooks = holder;
    }

    internal UnitCollection(UnitList holder)
    {
        Holder = holder;
        _hooks = holder;
    }

    internal UnitCollection(AIGroup holder)
    {
        Holder = holder;
        _hooks = holder;
    }

    internal UnitCollection(UnitUserList holder)
    {
        Holder = holder;
        _hooks = holder;
    }

    /// <summary>The army, unit list, unit user list or AI group that holds the troops.</summary>
    public ObservableNode Holder { get; }

    // The holder's CanAddUnit, which an army and its kinds override.
    public bool CanAddUnit(Troop troop) => _hooks.CanAddUnit(troop);

    // The holder's AddUnit: the troop takes an army or a unit list as owner, and a unit user list
    // or an AI group holds a reference. The name is not Add, so a collection expression does not
    // build this view without a holder.
    public bool AddUnit(Troop troop) => _hooks.AddUnit(troop);

    public int Count => Holder.GetCount();

    // The troop in slot index, read as the original reads the list, without a range check. The
    // holder admits only troops, so the cast never fails.
    public Troop this[int index] => Holder.GetChild<Troop>(index);

    public IEnumerator<Troop> GetEnumerator()
    {
        for (int index = 0; index < Count; index++)
        {
            yield return this[index];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    // Unit.PAS:2366
    public int GetStrength(DamageType damageType)
    {
        int result = 0;
        for (int i = Count - 1; i >= 0; i--)
        {
            result += this[i].GetStrength(damageType);
        }

        return result;
    }

    // Unit.PAS:2373
    public int GetStrengthMax(DamageTypes damageTypes)
    {
        int result = 0;
        for (int i = Count - 1; i >= 0; i--)
        {
            result += this[i].GetStrengthMax(damageTypes);
        }

        return result;
    }

    // Unit.PAS:2338
    public void Sort()
    {
        using (Holder.BeginUpdate())
        {
            Holder.PackChildren();
            Holder.SortChildren<Troop>(CompareUnits);
        }
    }

    // Unit.PAS:2349
    public void SortOnMoves()
    {
        using (Holder.BeginUpdate())
        {
            Holder.PackChildren();
            Holder.SortChildren<Troop>(CompareUnitMoves);
        }
    }

    // Unit.PAS:2217
    public int IndexOf(Troop? troop) => Holder.IndexOfChild(troop);

    // Unit.PAS:2221
    public int IndexOfId(int id) => this.FindLastIndex(troop => troop.UnitId == id);

    // Unit.PAS:2231
    public int IndexOfBehavior(GroupBehavior behavior)
        => this.FindLastIndex(behavior, match: static (sought, troop) =>
            troop.Group is AIGroup group && group.GroupClass.Behavior == sought);

    // Unit.PAS:2243
    public int IndexOfGroup(AIGroup group) => this.FindLastIndex(troop => troop.Group == group);

    // Unit.PAS:2253
    public int IndexOfGroupId(int id)
        => this.FindLastIndex(id, match: static (sought, troop) =>
            troop.Group is AIGroup group && group.GroupId == sought);

    // Unit.PAS:2265
    public Troop? FindId(int id) => this.FindLast(troop => troop.UnitId == id);

    // Unit.PAS:2277
    // A caller passes a slot of the list. A slot past the end still reads as null, and a reader that
    // asks for one asks GetUnitOrNull.
    public Troop GetUnit(int index)
        // { Original accepts negative indexes and reads the backing array directly. }
        => (index < Count ? this[index] : null)!;

    /// <summary>The troop in the slot, or null when the slot is past the end of the list.</summary>
    public Troop? GetUnitOrNull(int index) => GetUnit(index);

    private static int CompareUnits(Troop leftTroop, Troop rightTroop)
    {
        Troop troop = leftTroop;
        int leftRank = troop.UnitLevel;
        if (troop.GetTransporter())
        {
            leftRank += 500;
        }

        if (leftTroop is Hero)
        {
            leftRank += 50;
            if (leftTroop is Leader)
            {
                leftRank += 100;
            }
        }

        Troop troop2 = rightTroop;
        int rightRank = troop2.UnitLevel;
        if (troop2.GetTransporter())
        {
            rightRank += 500;
        }

        if (rightTroop is Hero)
        {
            rightRank += 50;
            if (rightTroop is Leader)
            {
                rightRank += 100;
            }
        }

        int result = rightRank - leftRank;
        if (result == 0)
        {
            leftRank = leftTroop.UnitStatus.Contains(UnitStatuses.Enchanted) ? 1 : 0;

            rightRank = rightTroop.UnitStatus.Contains(UnitStatuses.Enchanted) ? 1 : 0;

            result = rightRank - leftRank;
        }

        if (result == 0)
        {
            result = rightTroop.UnitGraphicsResourceIndex - leftTroop.UnitGraphicsResourceIndex;
            if (result == 0)
            {
                return rightTroop.UnitId - leftTroop.UnitId;
            }
        }

        return result;
    }

    private static int CompareUnitMoves(Troop leftTroop, Troop rightTroop) => rightTroop.Moves - leftTroop.Moves;

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override bool Equals(object? obj)
        => throw new NotSupportedException("UnitCollection does not support value equality or identity hashing (issue 417).");

    public override int GetHashCode()
        => throw new NotSupportedException("UnitCollection does not support identity hashing on the game thread (issue 417).");
}
