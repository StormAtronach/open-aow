namespace Aow.Game.World.Map;

/// <summary>The terrain region reported by GameMap.TerrainChanged (issue 326).</summary>
public sealed class TerrainChangedEventArgs(TerrainChangedNotification.TerrainChangedInfo info) : EventArgs
{
    public TerrainChangedNotification.TerrainChangedInfo Info { get; } = info;
}
