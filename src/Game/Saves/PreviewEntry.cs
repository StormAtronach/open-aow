#nullable enable
using Aow.Formats;

namespace Aow.Game.Saves;

public sealed record PreviewEntry(byte[] Image, GameFileReport Report)
{
    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public bool Equals(PreviewEntry? other)
        => throw new NotSupportedException("PreviewEntry does not support value equality or identity hashing (issue 417).");

    public override int GetHashCode()
        => throw new NotSupportedException("PreviewEntry does not support identity hashing on the game thread (issue 417).");
}
