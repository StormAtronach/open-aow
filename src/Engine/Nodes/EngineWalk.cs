namespace Aow.Engine.Nodes;

/// <summary>Whether a tree walk continues below the receiver that returns it.</summary>
public enum NodeWalk
{
    Continue,
    StopBelow,
}

/// <summary>
/// A tree notification: whether it reaches owned children only (bit 0x2000_0000 of the original
/// id) and a name for traces. Each notice is one static instance on its family interface, and a
/// walk or a forward gate tells notices apart by reference, never by name.
/// </summary>
public sealed class EngineNotice
{
    internal EngineNotice(string name, bool ownedOnly)
    {
        Name = name;
        OwnedOnly = ownedOnly;
    }

    /// <summary>The name of the notice, for traces only.</summary>
    public string Name { get; }

    /// <summary>Whether the walk reaches owned children only.</summary>
    public bool OwnedOnly { get; }

    public override string ToString() => Name;
}

/// <summary>
/// Typed tree walks for engine notifications (#349). A walk keeps the order of the original
/// message procedures (Engine.pas:2720): a node handles a notice before the nodes below it (and
/// decides whether the walk goes below it) or after them, the nodes below it come from the last
/// child down, and the forwards a node keeps to nodes that are not its children come where its
/// message procedure called them.
/// </summary>
public static class EngineWalk
{
    /// <summary>
    /// Walks the node and the nodes below it. Inside the node's guard, a node that implements
    /// <typeparamref name="TReceiver"/> runs <paramref name="before"/> ahead of its children, the
    /// walk descends unless that call returns <see cref="NodeWalk.StopBelow"/>, and the node's
    /// forwards run around its <paramref name="after"/> step.
    /// </summary>
    public static void Walk<TReceiver>(
        EngineObject node,
        EngineNotice notice,
        Func<TReceiver, NodeWalk> before,
        Action<TReceiver> after)
        where TReceiver : class
        => node.GuardWalk(notice, walkNode: () => WalkNode(node, notice: notice, before: before, after: after));

    /// <summary>
    /// Walks only the nodes below <paramref name="node"/>: the sender that called SendMessage on
    /// the node, not its message procedure.
    /// </summary>
    public static void WalkBelow<TReceiver>(
        EngineObject node,
        EngineNotice notice,
        Func<TReceiver, NodeWalk> before,
        Action<TReceiver> after)
        where TReceiver : class => node.ForEachBelow(
            notice,
            visit: below => Walk(below, notice: notice, before: before, after: after));

    private static void WalkNode<TReceiver>(
        EngineObject node,
        EngineNotice notice,
        Func<TReceiver, NodeWalk> before,
        Action<TReceiver> after)
        where TReceiver : class
    {
        TReceiver? receiver = node as TReceiver;
        if (receiver is null || before(receiver) == NodeWalk.Continue)
        {
            node.ForEachBelow(notice, visit: below => Walk(below, notice: notice, before: before, after: after));
        }

        node.ForEachForward(
            notice,
            visit: forward => Walk(forward, notice: notice, before: before, after: after),
            runAfterChildren: receiver is null ? static () => { }
        : () => after(receiver));
    }
}
