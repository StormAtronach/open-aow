// Translated from GFXE.pas.

namespace Aow.Game.Draw;

// PixelFormatId, Width, Height
public sealed record class DisplayModeItem
{
    public PixelFormat PixelFormatId { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }

    // GetHashCode throws so a hash of this record cannot take an identity hash of its Type
    // through EqualityContract on the game thread (issue 417). Equals stays.
    public override int GetHashCode()
        => throw new NotSupportedException("DisplayModeItem does not support identity hashing on the game thread (issue 417).");
}
