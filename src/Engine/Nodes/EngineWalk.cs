namespace Aow.Engine.Nodes;

/// <summary>Whether a tree walk continues below the receiver that returns it.</summary>
public enum NodeWalk
{
    Continue,
    StopBelow,
}

/// <summary>A tree notification: its name and whether it reaches owned children only (bit 0x2000_0000).</summary>
public readonly record struct EngineNotice(string Name, bool OwnedOnly)
{
    public override string ToString() => Name;
}

/// <summary>
/// Typed tree walk helpers for engine notifications (#349). Each helper visits a node and the
/// nodes below it in reverse child order, honoring before/after callbacks and StopBelow.
/// </summary>
public static class EngineWalk
{
    /// <summary>
    /// Walks the node and the nodes below it. A node that implements <typeparamref name="TReceiver"/>
    /// runs <paramref name="before"/> ahead of its children, descends unless that call returns
    /// <see cref="NodeWalk.StopBelow"/>, and then runs <paramref name="after"/>.
    /// </summary>
    public static void Walk<TReceiver>(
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

        if (receiver is not null)
        {
            after(receiver);
        }
    }

    /// <summary>
    /// Walks only the child nodes below <paramref name="node"/> (matching a child-list SendMessage
    /// call on CustomNode, ObservableNode, OwningNode, and MapField. StrategicMap and MessageProc
    /// forwards stay outside this helper until P6).
    /// </summary>
    public static void WalkBelow<TReceiver>(
        EngineObject node,
        EngineNotice notice,
        Func<TReceiver, NodeWalk> before,
        Action<TReceiver> after)
        where TReceiver : class => node.ForEachBelow(
            notice,
            visit: below => Walk(below, notice: notice, before: before, after: after));
}
