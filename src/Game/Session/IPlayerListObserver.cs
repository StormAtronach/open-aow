using Aow.Engine.Nodes;

namespace Aow.Game.Session;

/// <summary>
/// The map editor changed the players of the map (0x20020005, MapSDlg.pas:331, #349 group E1),
/// owned children only. The editor sends it to the strategic map and the nodes below it. A node
/// handles it before the nodes below it, and decides whether the walk goes below it, or after
/// them. The defaults pass the walk on and do nothing. The port has no sender yet: the map
/// settings dialog of the editor (MapSDlg) is not ported, and the handlers are kept for it (owner
/// ruling of 2026-11-26).
/// </summary>
public interface IPlayerListObserver
{
    /// <summary>The notice of the walk.</summary>
    static EngineNotice PlayersChangedNotice { get; } = new("PlayersChanged", ownedOnly: true);

    /// <summary>Handles the change before the nodes below this one.</summary>
    NodeWalk PlayersChangedBeforeChildren() => NodeWalk.Continue;

    /// <summary>Handles the change after the nodes below this one.</summary>
    void PlayersChangedAfterChildren()
    {
    }

    /// <summary>Tells <paramref name="map"/> and the nodes below it that the players changed.</summary>
    static void WalkPlayersChanged(EngineObject map) => EngineWalk.Walk<IPlayerListObserver>(
        map,
        notice: PlayersChangedNotice,
        before: static receiver => receiver.PlayersChangedBeforeChildren(),
        after: static receiver => receiver.PlayersChangedAfterChildren());
}
