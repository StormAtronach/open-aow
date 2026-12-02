// Translated from Engine.pas.

namespace Aow.Engine.Collections;

public readonly struct DoubleItem<TA> where TA : class
{
    public TA First { get; init; }
    public int Second { get; init; }

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override bool Equals(object? obj)
        => throw new NotSupportedException("DoubleItem does not support value equality or identity hashing (issue 417).");

    public override int GetHashCode()
        => throw new NotSupportedException("DoubleItem does not support identity hashing on the game thread (issue 417).");
}
