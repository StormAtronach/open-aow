#nullable disable warnings
// The change an ObservableNode reports. A call site fills Index, Item and Previous only when it
// has them, and NewIndex only for a move. ItemChanged names a child whose own state changed.
namespace Aow.Engine.Nodes;

public enum ObservableChangeKind
{
    Added,
    Removed,
    Replaced,
    Moved,
    Reset,
    ItemChanged,
}

public readonly record struct ObservableChange(
    ObservableChangeKind Kind,
    int Index,
    EngineObject? Item,
    EngineObject? Previous,
    int NewIndex)
{
    public static ObservableChange Added(int index, EngineObject? item)
        => new(ObservableChangeKind.Added, Index: index, Item: item, Previous: null, NewIndex: -1);

    public static ObservableChange Removed(int index, EngineObject? item)
        => new(ObservableChangeKind.Removed, Index: index, Item: item, Previous: null, NewIndex: -1);

    public static ObservableChange Replaced(int index, EngineObject? item, EngineObject? previous)
        => new(ObservableChangeKind.Replaced, Index: index, Item: item, Previous: previous, NewIndex: -1);

    public static ObservableChange Moved(int index, int newIndex, EngineObject item)
        => new(ObservableChangeKind.Moved, Index: index, Item: item, Previous: null, NewIndex: newIndex);

    public static ObservableChange Reset()
        => new(ObservableChangeKind.Reset, Index: -1, Item: null, Previous: null, NewIndex: -1);

    public static ObservableChange ItemChanged(int index, EngineObject item)
        => new(ObservableChangeKind.ItemChanged, Index: index, Item: item, Previous: null, NewIndex: -1);

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public bool Equals(ObservableChange other)
        => throw new NotSupportedException("ObservableChange does not support value equality or identity hashing (issue 417).");

    public override int GetHashCode()
        => throw new NotSupportedException("ObservableChange does not support identity hashing on the game thread (issue 417).");
}
