namespace Aow.Game.World.Map;

/// <summary>The changed map region reported by GameMap.MapChanged or ScannerIconsChanged (issue 326).</summary>
public sealed class MapChangedEventArgs(MapChangedInfo info) : EventArgs
{
    public MapChangedInfo Info { get; } = info;
}
