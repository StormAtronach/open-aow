namespace Aow.Game.World.Map;

/// <summary>The map reported by a map lifecycle or selection event (issue 326).</summary>
public sealed class GameMapEventArgs(GameMap map) : EventArgs
{
    public GameMap Map { get; } = map;
}
