using Aow.Engine.Nodes;

namespace Aow.Game.World.Map;

/// <summary>
/// The map validation notice (0x20020103, AoWHSMap.PAS:2092, #349 group E7), owned children
/// only. A node handles it before the nodes below it, and decides whether the walk goes below
/// it, or after them. The defaults pass the walk on and do nothing.
/// </summary>
public interface IMapValidation
{
    /// <summary>The notice of the walk.</summary>
    static EngineNotice ValidateMapNotice { get; } = new("ValidateMap", ownedOnly: true);

    /// <summary>Validates this node before the nodes below it, adding to <paramref name="report"/>.</summary>
    NodeWalk ValidateMapBeforeChildren(MapValidationReport report) => NodeWalk.Continue;

    /// <summary>Validates this node after the nodes below it, adding to <paramref name="report"/>.</summary>
    void ValidateMapAfterChildren(MapValidationReport report)
    {
    }

    /// <summary>Validates the nodes below <paramref name="root"/> into <paramref name="report"/>.</summary>
    static void WalkValidateMapBelow(EngineObject root, MapValidationReport report) => EngineWalk.WalkBelow<IMapValidation>(
        root,
        notice: ValidateMapNotice,
        before: receiver => receiver.ValidateMapBeforeChildren(report),
        after: receiver => receiver.ValidateMapAfterChildren(report));
}
