namespace Aow.Engine.Nodes;

/// <summary>
/// What the editor placement walk collects. Null is the original's unanswered Result of -1. It is
/// mutable because the walk accumulates into it.
/// </summary>
public sealed class PlaceOptionsQuery
{
    /// <summary>The place options of the last receiver that answered.</summary>
    public PlaceOptions? Options { get; set; }
}
