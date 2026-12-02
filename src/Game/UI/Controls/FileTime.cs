// Translated from AoWWorldMap.pas.

namespace Aow.Game.UI.Controls;

public record class FileTime
{
    public double Time { get; init; }

    // GetHashCode throws so a hash of this record cannot take an identity hash of its Type
    // through EqualityContract on the game thread (issue 417). Equals stays.
    public override int GetHashCode()
        => throw new NotSupportedException("FileTime does not support identity hashing on the game thread (issue 417).");
}
