using Aow.Engine.Nodes;

using Aow.Game.World.Map;

namespace Aow.Game;

/// <summary>
/// A child of the engine: its control node, its sprite set or one of its maps. The engine takes
/// no other child, so a read of a child slot is one of these or empty.
/// </summary>
public readonly union GameEngineChild(ControlStyleNode, GamePack, GameMap)
{
    // The default hash reaches the identity hash of the case object, and game code takes no identity hash (issue 417).
    public override int GetHashCode()
        => throw new NotSupportedException("GameEngineChild does not support identity hashing on the game thread (issue 417).");

    /// <summary>
    /// The child an engine slot holds, read from the untyped storage. The engine admits only
    /// these kinds, so another kind is an error in the engine and throws.
    /// </summary>
    internal static GameEngineChild Of(object child) => child switch
    {
        null => default,
        ControlStyleNode node => node,
        GamePack set => set,
        GameMap map => map,
        _ => throw new InvalidCastException($"An engine does not hold a child of type {child.GetType().Name}."),
    };

    /// <summary>The child as the engine object the untyped child list stores.</summary>
    public readonly EngineObject Node => (EngineObject)Value;
}
