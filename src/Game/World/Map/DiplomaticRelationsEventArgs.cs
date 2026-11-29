using Aow.Engine.Nodes;
namespace Aow.Game.World.Map;

/// <summary>The source of a diplomatic relations change on the strategic map (issue 326).</summary>
public sealed class DiplomaticRelationsEventArgs(EngineObject source) : EventArgs
{
    public EngineObject Source { get; } = source;
}
