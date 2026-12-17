using Aow.Engine.Nodes;

namespace Aow.Game.Session;

/// <summary>
/// Notices that update what the seated player sees, owned children only (#349 group E5). A node
/// handles a notice before the nodes below it, and decides whether the walk goes below it, or
/// after them. The defaults pass the walk on and do nothing.
/// </summary>
public interface ISeatedPlayerView
{
    /// <summary>The seated player changed (0x20020006, AoWHSMap.PAS:1814).</summary>
    static EngineNotice UpdateForSeatedPlayerNotice { get; } = new("UpdateForSeatedPlayer", ownedOnly: true);

    /// <summary>Visibility ranges and exploration are recomputed (0x20020008, AoWHSMap.PAS:2806).</summary>
    static EngineNotice UpdateVisibilityNotice { get; } = new("UpdateVisibility", ownedOnly: true);

    /// <summary>What the seated player sees of each object is recomputed (0x20020009, AoWHSMap.PAS:1816).</summary>
    static EngineNotice UpdateVisibleForSeatedPlayerNotice { get; } = new("UpdateVisibleForSeatedPlayer", ownedOnly: true);

    /// <summary>Handles the seated player change before the nodes below this one.</summary>
    NodeWalk UpdateForSeatedPlayerBeforeChildren() => NodeWalk.Continue;

    /// <summary>Handles the seated player change after the nodes below this one.</summary>
    void UpdateForSeatedPlayerAfterChildren()
    {
    }

    /// <summary>Handles the visibility update before the nodes below this one.</summary>
    NodeWalk UpdateVisibilityBeforeChildren() => NodeWalk.Continue;

    /// <summary>Handles the visibility update after the nodes below this one.</summary>
    void UpdateVisibilityAfterChildren()
    {
    }

    /// <summary>Handles the seated player's view update before the nodes below this one.</summary>
    NodeWalk UpdateVisibleForSeatedPlayerBeforeChildren() => NodeWalk.Continue;

    /// <summary>Handles the seated player's view update after the nodes below this one.</summary>
    void UpdateVisibleForSeatedPlayerAfterChildren()
    {
    }

    /// <summary>Updates the nodes below <paramref name="root"/> for a seated player change.</summary>
    static void WalkUpdateForSeatedPlayerBelow(EngineObject root) => EngineWalk.WalkBelow<ISeatedPlayerView>(
        root,
        notice: UpdateForSeatedPlayerNotice,
        before: static receiver => receiver.UpdateForSeatedPlayerBeforeChildren(),
        after: static receiver => receiver.UpdateForSeatedPlayerAfterChildren());

    /// <summary>Updates the visibility of the nodes below <paramref name="root"/>.</summary>
    static void WalkUpdateVisibilityBelow(EngineObject root) => EngineWalk.WalkBelow<ISeatedPlayerView>(
        root,
        notice: UpdateVisibilityNotice,
        before: static receiver => receiver.UpdateVisibilityBeforeChildren(),
        after: static receiver => receiver.UpdateVisibilityAfterChildren());

    /// <summary>Updates what the seated player sees of the nodes below <paramref name="root"/>.</summary>
    static void WalkUpdateVisibleForSeatedPlayerBelow(EngineObject root) => EngineWalk.WalkBelow<ISeatedPlayerView>(
        root,
        notice: UpdateVisibleForSeatedPlayerNotice,
        before: static receiver => receiver.UpdateVisibleForSeatedPlayerBeforeChildren(),
        after: static receiver => receiver.UpdateVisibleForSeatedPlayerAfterChildren());

    /// <summary>
    /// Drops a remembered unfog radius without touching the fog plane. The default keeps none.
    /// </summary>
    void ForgetRememberedUnfog()
    {
    }

    /// <summary>The notice for <see cref="WalkForgetRememberedUnfogBelow"/>.</summary>
    static EngineNotice ForgetRememberedUnfogNotice { get; } = new("ForgetRememberedUnfog", ownedOnly: true);

    /// <summary>Drops remembered unfog radii on the nodes below <paramref name="root"/>.</summary>
    static void WalkForgetRememberedUnfogBelow(EngineObject root) => EngineWalk.WalkBelow<ISeatedPlayerView>(
        root,
        notice: ForgetRememberedUnfogNotice,
        before: static receiver =>
        {
            receiver.ForgetRememberedUnfog();
            return NodeWalk.Continue;
        },
        after: static _ =>
        {
        });
}
