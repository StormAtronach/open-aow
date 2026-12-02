// Translated from HSEngine.pas.
using System.Runtime.CompilerServices;

using Aow.Rtl;

namespace Aow.Game.World.Map;

// The parameter slots of a map field message. The count is the arity of the message protocol
// (HSEngine.pas TMapFieldMsg.Param), not a count of content.
[InlineArray(Arity)]
public struct MapFieldMessageParameters
{
    public const int Arity = 4;

    private MsgArg _element0;

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override readonly bool Equals(object? obj)
        => throw new NotSupportedException("MapFieldMessageParameters does not support value equality or identity hashing (issue 417).");

    public override readonly int GetHashCode()
        => throw new NotSupportedException("MapFieldMessageParameters does not support identity hashing on the game thread (issue 417).");
}
