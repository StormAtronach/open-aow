namespace Aow.Game.World.Map;

/// <summary>
/// One drop of the map editor (the original message's Param[0] to Param[2], Value, Data[0],
/// Data[1] and Result, HSMEdit.pas:981). It is mutable because the receivers answer in it.
/// </summary>
public sealed class EditorDrop(MapContainer map, int brushRadius, bool isOverwriting, int pixelX, int pixelY, int level)
{
    /// <summary>The map container the editor drops on (HSMEdit.pas:984).</summary>
    public MapContainer Map { get; } = map;

    /// <summary>The rings of hexagons around the drop point a brush fills, 0 for one hexagon.</summary>
    public int BrushRadius { get; } = brushRadius;

    /// <summary>Whether the drop clears the terrain it fills first.</summary>
    public bool IsOverwriting { get; } = isOverwriting;

    /// <summary>The horizontal pixel of the drop point.</summary>
    public int PixelX { get; } = pixelX;

    /// <summary>The vertical pixel of the drop point.</summary>
    public int PixelY { get; } = pixelY;

    /// <summary>The map level of the drop.</summary>
    public int Level { get; } = level;

    /// <summary>Whether a receiver placed the object (the original's Result 0), false until one answers (-1).</summary>
    public bool IsPlaced { get; set; }
}
