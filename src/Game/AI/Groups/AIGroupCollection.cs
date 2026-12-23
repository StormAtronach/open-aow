#nullable disable warnings
using System.Collections;

using Aow.Engine.Nodes;
using Aow.Rtl;

namespace Aow.Game.AI.Groups;

/// <summary>
/// The groups of an AI group list or an AI group manager, in the holder's child slots and their
/// stored order. The holder checks each group that enters and stores the slots. A list holds the
/// groups a player walks. A manager owns the groups it creates. This collection reads them typed
/// and sorts them. A default value has no holder and throws on use, as a missing list does.
/// </summary>
public readonly struct AIGroupCollection : IReadOnlyList<AIGroup>
{

    // Each holder admits only groups (AcceptsChild), so every slot holds a group or is empty.
    internal AIGroupCollection(AIGroupList holder) => Holder = holder;

    internal AIGroupCollection(AIGroupManager holder) => Holder = holder;

    /// <summary>The list or manager that holds the groups.</summary>
    public OwningNode Holder { get; }

    public int Count => Holder.GetCount();

    // The group in slot index, read as the original reads the list, without a range check. The
    // holder admits only groups.
    public AIGroup this[int index] => Holder.GetChild<AIGroup>(index);

    public IEnumerator<AIGroup> GetEnumerator()
    {
        for (int index = 0; index < Count; index++)
        {
            yield return this[index];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    // AIGroup.pas:526
    public AIGroup? GetGroups(int index) => index >= 0 && index < Count ? this[index] : null;

    // AIGroup.pas:533
    public int IndexOfId(int id) => this.FindLastIndex(group => id == group.GroupId);

    // AIGroup.pas:544
    public AIGroup? FindId(int id)
    {
        int index = IndexOfId(id);
        return index != -1 ? this[index] : null;
    }

    // AIGroup.pas:559
    public void SortOnProcessPriority() => Holder.SortChildren<AIGroup>(CompareProcessPriority);

    private static int CompareProcessPriority(AIGroup firstGroup, AIGroup secondGroup)
    {
        int comparison = secondGroup.GetProcessPriority() - firstGroup.GetProcessPriority();
        if (comparison == 0)
        {
            comparison = secondGroup.GroupId - firstGroup.GroupId;
        }

        return comparison;
    }

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override bool Equals(object? obj)
        => throw new NotSupportedException("AIGroupCollection does not support value equality or identity hashing (issue 417).");

    public override int GetHashCode()
        => throw new NotSupportedException("AIGroupCollection does not support identity hashing on the game thread (issue 417).");
}
