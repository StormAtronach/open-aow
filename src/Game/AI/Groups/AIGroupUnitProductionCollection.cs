using System.Collections;

namespace Aow.Game.AI.Groups;

/// <summary>
/// The unit productions of a unit production list, in the list's child slots and their stored
/// order. The list holds references and does not dispose the productions. This collection reads
/// them typed. A default value has no list and throws on use, as a missing list does.
/// </summary>
public readonly struct AIGroupUnitProductionCollection : IReadOnlyList<AIGroupUnitProduction>
{
    internal AIGroupUnitProductionCollection(AIGroupUnitProductionList list) => Holder = list;

    /// <summary>The list that holds the productions.</summary>
    public AIGroupUnitProductionList Holder { get; }

    public int Count => Holder.GetCount();

    // The production in slot index, read as the original reads the list, without a range check.
    // The list admits only unit productions.
    public AIGroupUnitProduction this[int index] => Holder.GetChild<AIGroupUnitProduction>(index);

    public IEnumerator<AIGroupUnitProduction> GetEnumerator()
    {
        for (int index = 0; index < Count; index++)
        {
            yield return this[index];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    // AIGroup.pas:2435. The original reads through the range-checked child.
    public AIGroupUnitProduction GetUnitProductions(int index) => Holder.GetChildInRange<AIGroupUnitProduction>(index);

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override bool Equals(object? obj)
        => throw new NotSupportedException("AIGroupUnitProductionCollection does not support value equality or identity hashing (issue 417).");

    public override int GetHashCode()
        => throw new NotSupportedException("AIGroupUnitProductionCollection does not support identity hashing on the game thread (issue 417).");
}
