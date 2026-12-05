using Aow.Engine.Nodes;

namespace Aow.Game.World.Map;

/// <summary>
/// A child of a sprite set: a resource list, a hexagon or road terrain control, or a control
/// object (the resource edit settings, the pad and flag controls). The set takes no other child,
/// so a read of a child slot is one of these or empty.
/// </summary>
public readonly union GamePackChild(ResourceCollection, MapObjectResourceTerrainControl, ControlStyleObject)
{
    // The default hash reaches the identity hash of the case object, and game code takes no identity hash (issue 417).
    public override int GetHashCode()
        => throw new NotSupportedException("GamePackChild does not support identity hashing on the game thread (issue 417).");

    /// <summary>
    /// The child a set slot holds, read from the untyped storage. The set admits only these
    /// kinds, so another kind is an error in the set and throws.
    /// </summary>
    internal static GamePackChild Of(object child) => child switch
    {
        null => default,
        ResourceCollection list => list,
        MapObjectResourceTerrainControl control => control,
        ControlStyleObject controlObject => controlObject,
        _ => throw new InvalidCastException($"A sprite set does not hold a child of type {child.GetType().Name}."),
    };

    /// <summary>The child as the engine object the untyped child list stores.</summary>
    public readonly EngineObject Node => (EngineObject)Value;
}
