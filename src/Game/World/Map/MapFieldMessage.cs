// Translated from HSEngine.pas.
using Aow.Rtl;

namespace Aow.Game.World.Map;

public struct MapFieldMessage
{
    public int MessageId { get; set; }
    public MapField MapField { get; set; }

    public MapFieldMessageParameters Param { get; internal set; }

    public int HexNumber { get; set; }
    public MsgArg Result { get; set; }

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override readonly bool Equals(object? obj)
        => throw new NotSupportedException("MapFieldMessage does not support value equality or identity hashing (issue 417).");

    public override readonly int GetHashCode()
        => throw new NotSupportedException("MapFieldMessage does not support identity hashing on the game thread (issue 417).");
}
