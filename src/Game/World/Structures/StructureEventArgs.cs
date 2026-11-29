namespace Aow.Game.World.Structures;

/// <summary>The structure reported by a strategic map event (issue 326).</summary>
public sealed class StructureEventArgs(Structure? structure) : EventArgs
{
    public Structure? Structure { get; } = structure;
}
