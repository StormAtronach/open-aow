// Translated from AoWE.pas.
using Aow.Rtl;

namespace Aow.Game.World.Map;

// current/seated player, message events, message text, message frame, FPS, map-event lock, map
// events, scanner events, scanner lock, fog/exploration, selectors, selector visibility
public struct MapChangedInfo
{
    public Rect Bounds { get; set; }
    public int Level { get; set; }
    public MapLevel MapLevel { get; set; }

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override readonly bool Equals(object? obj)
        => throw new NotSupportedException("MapChangedInfo does not support value equality or identity hashing (issue 417).");

    public override readonly int GetHashCode()
        => throw new NotSupportedException("MapChangedInfo does not support identity hashing on the game thread (issue 417).");
}
