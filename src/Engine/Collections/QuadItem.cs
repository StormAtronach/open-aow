// Translated from Engine.pas.
namespace Aow.Engine.Collections;

public struct QuadItem<TA> where TA : class
{
    public TA First { get; init; }
    public int Second { get; init; }
    public int Third { get; init; }
    public int Fourth { get; set; }

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override readonly bool Equals(object? obj)
        => throw new NotSupportedException("QuadItem does not support value equality or identity hashing (issue 417).");

    public override readonly int GetHashCode()
        => throw new NotSupportedException("QuadItem does not support identity hashing on the game thread (issue 417).");
}
