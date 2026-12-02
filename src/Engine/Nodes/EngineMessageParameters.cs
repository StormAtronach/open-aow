// Translated from Engine.pas.
using System.Runtime.CompilerServices;

using Aow.Rtl;

namespace Aow.Engine.Nodes;

// The parameter slots of an engine message. The count is the arity of the message protocol
// (Engine.pas TEMsg.Param), not a count of content.
[InlineArray(Arity)]
public struct EngineMessageParameters
{
    public const int Arity = 3;

    private MsgArg _element0;

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override readonly bool Equals(object? obj)
        => throw new NotSupportedException("EngineMessageParameters does not support value equality or identity hashing (issue 417).");

    public override readonly int GetHashCode()
        => throw new NotSupportedException("EngineMessageParameters does not support identity hashing on the game thread (issue 417).");
}
