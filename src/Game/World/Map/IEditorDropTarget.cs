using Aow.Engine.Nodes;

namespace Aow.Game.World.Map;

/// <summary>
/// The map editor drops the selected place object on the map (0x10005, HSMEdit.pas:981, #349 group
/// E1). The editor sends it to its place control and the nodes below it, owned or shared. A node
/// handles the drop before the nodes below it, and decides whether the walk goes below it, or
/// after them, and answers in <see cref="EditorDrop.IsPlaced"/>. The defaults pass the walk on and
/// do nothing. The port has no sender yet: the map editor (HSMEdit) is not ported, and the
/// handlers are kept for it (owner ruling of 2026-11-26).
/// </summary>
public interface IEditorDropTarget
{
    /// <summary>The notice of the walk.</summary>
    static EngineNotice EditDropNotice { get; } = new("EditDrop", ownedOnly: false);

    /// <summary>Handles the drop before the nodes below this one.</summary>
    NodeWalk EditDropBeforeChildren(EditorDrop drop) => NodeWalk.Continue;

    /// <summary>Handles the drop after the nodes below this one.</summary>
    void EditDropAfterChildren(EditorDrop drop)
    {
    }

    /// <summary>Drops <paramref name="drop"/> on <paramref name="placeControl"/> and the nodes below it.</summary>
    static void WalkEditDrop(EngineObject placeControl, EditorDrop drop) => EngineWalk.Walk<IEditorDropTarget>(
        placeControl,
        notice: EditDropNotice,
        before: receiver => receiver.EditDropBeforeChildren(drop),
        after: receiver => receiver.EditDropAfterChildren(drop));
}
