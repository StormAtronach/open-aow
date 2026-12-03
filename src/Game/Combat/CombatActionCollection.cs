using System.Collections;
using Aow.Game.Combat.Actions;

namespace Aow.Game.Combat;

/// <summary>
/// The combat actions of a combat action list, in the list's child slots and their stored order.
/// The list holds references and does not dispose the actions. This collection reads them typed.
/// A default value has no list and throws on use, as a missing list does.
/// </summary>
public readonly struct CombatActionCollection : IReadOnlyList<CombatAction>
{
    internal CombatActionCollection(CombatActionList list) => Holder = list;

    /// <summary>The list that holds the actions.</summary>
    public CombatActionList Holder { get; }

    public int Count => Holder.GetCount();

    // The action in slot index, read as the original reads the list, without a range check. The
    // list admits only combat actions, so the read never fails.
    public CombatAction this[int index] => Holder.GetChild<CombatAction>(index);

    public IEnumerator<CombatAction> GetEnumerator()
    {
        for (int index = 0; index < Count; index++)
        {
            yield return this[index];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    // Combat2.pas:729
    public CombatAction GetCombatActions(int index) => this[index];

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override bool Equals(object? obj)
        => throw new NotSupportedException("CombatActionCollection does not support value equality or identity hashing (issue 417).");

    public override int GetHashCode()
        => throw new NotSupportedException("CombatActionCollection does not support identity hashing on the game thread (issue 417).");
}
