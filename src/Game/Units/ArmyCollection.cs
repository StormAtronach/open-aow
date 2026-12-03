using System.Collections;

using Aow.Engine.Nodes;

namespace Aow.Game.Units;

/// <summary>
/// The armies registered with a player, in the army list's child slots and their stored order.
/// The list owns the slots, notifies changes and brackets updates. This collection reads the
/// armies and adds and removes them through that list. A default value has no list and throws on
/// use, as a missing list does.
/// </summary>
public readonly struct ArmyCollection : IReadOnlyList<Army>
{
    internal ArmyCollection(ArmyList list) => Holder = list;

    /// <summary>The list that holds the armies.</summary>
    public ArmyList Holder { get; }

    public int Count => Holder.GetCount();

    // Callers of the original list ask for the count by method.
    public int GetCount() => Holder.GetCount();

    // Player.PAS:6. The army in slot index, read as the original reads the list, without a range
    // check.
    public Army GetArmy(int index) => Holder[index];

    public Army this[int index] => GetArmy(index);

    public IEnumerator<Army> GetEnumerator()
    {
        for (int index = 0; index < Count; index++)
        {
            yield return this[index];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public int AddChild(EngineObject child) => Holder.AddChild(child);

    public int RemoveChild(EngineObject child) => Holder.RemoveChild(child);

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override bool Equals(object? obj)
        => throw new NotSupportedException("ArmyCollection does not support value equality or identity hashing (issue 417).");

    public override int GetHashCode()
        => throw new NotSupportedException("ArmyCollection does not support identity hashing on the game thread (issue 417).");
}
