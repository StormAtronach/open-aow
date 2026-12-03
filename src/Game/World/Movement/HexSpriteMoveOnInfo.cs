// Translated from HSEngine.pas.
using Aow.Game.World.Map;

namespace Aow.Game.World.Movement;

// { THexagonSprite.CanMoveOn (16 and 12 bytes) }
public struct HexSpriteMoveOnInfo
{
    public object Sender { get; init; }
    public MapField MapField { get; init; }
    public int MoveOverCode { get; init; }
    public sbyte HexNumber { get; set; }

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override readonly bool Equals(object? obj)
        => throw new NotSupportedException("HexSpriteMoveOnInfo does not support value equality or identity hashing (issue 417).");

    public override readonly int GetHashCode()
        => throw new NotSupportedException("HexSpriteMoveOnInfo does not support identity hashing on the game thread (issue 417).");
}
