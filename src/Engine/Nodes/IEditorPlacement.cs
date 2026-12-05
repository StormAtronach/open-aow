namespace Aow.Engine.Nodes;

/// <summary>
/// The map editor asks a resource how it is placed (0x10055, HSMEdit.pas:757, #349 group E1). The
/// editor sends it to the resource and the nodes below it, owned or shared. A node answers before
/// the nodes below it, and decides whether the walk goes below it, or after them, and the last
/// answer stands. The defaults pass the walk on and do nothing. The port has no sender yet: the
/// map editor (HSMEdit) is not ported, and the answers are kept for it (owner ruling of
/// 2026-11-26).
/// </summary>
public interface IEditorPlacement
{
    /// <summary>The notice of the walk.</summary>
    static EngineNotice PlaceOptionsNotice { get; } = new("PlaceOptions", ownedOnly: false);

    /// <summary>Answers before the nodes below this one.</summary>
    NodeWalk PlaceOptionsBeforeChildren(PlaceOptionsQuery query) => NodeWalk.Continue;

    /// <summary>Answers after the nodes below this one.</summary>
    void PlaceOptionsAfterChildren(PlaceOptionsQuery query)
    {
    }

    /// <summary>Asks <paramref name="resource"/> and the nodes below it how the editor places it.</summary>
    static PlaceOptions? WalkPlaceOptions(EngineObject resource)
    {
        PlaceOptionsQuery query = new();
        EngineWalk.Walk<IEditorPlacement>(
            resource,
            notice: PlaceOptionsNotice,
            before: receiver => receiver.PlaceOptionsBeforeChildren(query),
            after: receiver => receiver.PlaceOptionsAfterChildren(query));
        return query.Options;
    }
}
