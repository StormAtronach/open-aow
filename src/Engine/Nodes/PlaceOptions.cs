namespace Aow.Engine.Nodes;

/// <summary>How the map editor places an object (HSMEdit.pas:172).</summary>
[Flags]
public enum PlaceOptions
{
    None = 0,
    Brush = 0x01,
    Cursor = 0x02,
    DropWhileDown = 0x04,
    ShowPlaceHexSprite = 0x08,
    DeselectAfterDrop = 0x10,
    SnapToHexagon = 0x20,
}
