#nullable disable warnings
using System.Collections;
using Aow.Game.World.Structures;
using Aow.Rtl;

namespace Aow.Game.AI.Groups;

/// <summary>
/// The production locations of a production location list, in the list's child slots and their
/// stored order. The list holds references and does not dispose the locations. This collection
/// reads them typed and sorts them. A default value has no list and throws on use, as a missing
/// list does.
/// </summary>
public readonly struct AIGroupProductionLocationCollection : IReadOnlyList<AIGroupProductionLocation>
{
    internal AIGroupProductionLocationCollection(AIGroupProductionLocationList list) => Holder = list;

    /// <summary>The list that holds the locations.</summary>
    public AIGroupProductionLocationList Holder { get; }

    public int Count => Holder.GetCount();

    // The location in slot index, read as the original reads the list, without a range check.
    // The list admits only production locations.
    public AIGroupProductionLocation this[int index] => Holder.GetChild<AIGroupProductionLocation>(index);

    public IEnumerator<AIGroupProductionLocation> GetEnumerator()
    {
        for (int index = 0; index < Count; index++)
        {
            yield return this[index];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    // AIGroup.pas:907
    public AIGroupProductionLocation GetProductionLocation(int index)
    {
        DelphiAssert.Assert(index >= 0 && index < Count, message: "", file: "AIGroup.pas", line: 909);
        return this[index];
    }

    // AIGroup.pas:919
    public void SortOnMovePoints() => Holder.SortChildren<AIGroupProductionLocation>(CompareMovePoints);

    // AIGroup.pas:934
    // ProductionControl is a field. FindLastIndex keeps the last slot, the first hit of the backward walk.
    public int IndexOfPC(ProductionControl control) => this.FindLastIndex(location => location.ProductionControl == control);

    // AIGroup.pas:945
    public AIGroupProductionLocation? FindPC(ProductionControl control)
    {
        int index = IndexOfPC(control);
        return index != -1 ? this[index] : null;
    }

    private static int CompareMovePoints(AIGroupProductionLocation firstLocation, AIGroupProductionLocation secondLocation) => secondLocation.MovePoints - firstLocation.MovePoints;

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override bool Equals(object? obj)
        => throw new NotSupportedException("AIGroupProductionLocationCollection does not support value equality or identity hashing (issue 417).");

    public override int GetHashCode()
        => throw new NotSupportedException("AIGroupProductionLocationCollection does not support identity hashing on the game thread (issue 417).");
}
