using Aow.Engine.Nodes;

namespace Aow.Game.World.Map;

/// <summary>
/// The notice a map sends below itself while it is destroyed (0x20010017, HSMAP.PAS:53, #349
/// group E3), owned children only. A node handles it before the nodes below it, and decides
/// whether the walk goes below it, or after them. The defaults pass the walk on and do nothing.
/// </summary>
public interface IMapRelease
{
    /// <summary>The notice of the walk.</summary>
    static EngineNotice ReleaseMapNotice { get; } = new("ReleaseMap", ownedOnly: true);

    /// <summary>Handles the release before the nodes below this one.</summary>
    NodeWalk ReleaseMapBeforeChildren() => NodeWalk.Continue;

    /// <summary>Handles the release after the nodes below this one.</summary>
    void ReleaseMapAfterChildren()
    {
    }

    /// <summary>Releases the nodes below <paramref name="map"/>.</summary>
    static void WalkReleaseMapBelow(EngineObject map) => EngineWalk.WalkBelow<IMapRelease>(
        map,
        notice: ReleaseMapNotice,
        before: static receiver => receiver.ReleaseMapBeforeChildren(),
        after: static receiver => receiver.ReleaseMapAfterChildren());
}
