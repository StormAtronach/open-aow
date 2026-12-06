using Aow.Game;

namespace Aow.Engine.Nodes;

/// <summary>
/// Notices that attach a loaded engine tree to its engine (#349 group E2). A node handles a
/// notice before the nodes below it, and decides whether the walk goes below it, or after them.
/// The defaults pass the walk on and do nothing.
/// </summary>
public interface IEngineAttachment
{
    /// <summary>The engine activates a loaded object (0x20000008, Engine.pas:8878), owned children only.</summary>
    static EngineNotice AttachToEngineNotice { get; } = new("AttachToEngine", ownedOnly: true);

    /// <summary>A loaded hexagon set registers its resources with their controls (0x10014, HSEngine.pas:5050).</summary>
    static EngineNotice RegisterWithControlsNotice { get; } = new("RegisterWithControls", ownedOnly: false);

    /// <summary>Handles the attach before the nodes below this one.</summary>
    NodeWalk AttachToEngineBeforeChildren(GameEngine engine) => NodeWalk.Continue;

    /// <summary>Handles the attach after the nodes below this one.</summary>
    void AttachToEngineAfterChildren(GameEngine engine)
    {
    }

    /// <summary>Handles the registration before the nodes below this one.</summary>
    NodeWalk RegisterWithControlsBeforeChildren() => NodeWalk.Continue;

    /// <summary>Handles the registration after the nodes below this one.</summary>
    void RegisterWithControlsAfterChildren()
    {
    }

    /// <summary>Attaches <paramref name="node"/> and the nodes below it to <paramref name="engine"/>.</summary>
    static void WalkAttachToEngine(EngineObject node, GameEngine engine) => EngineWalk.Walk<IEngineAttachment>(
        node,
        notice: AttachToEngineNotice,
        before: receiver => receiver.AttachToEngineBeforeChildren(engine),
        after: receiver => receiver.AttachToEngineAfterChildren(engine));

    /// <summary>Registers <paramref name="node"/> and the nodes below it with their controls.</summary>
    static void WalkRegisterWithControls(EngineObject node) => EngineWalk.Walk<IEngineAttachment>(
        node,
        notice: RegisterWithControlsNotice,
        before: static receiver => receiver.RegisterWithControlsBeforeChildren(),
        after: static receiver => receiver.RegisterWithControlsAfterChildren());
}
