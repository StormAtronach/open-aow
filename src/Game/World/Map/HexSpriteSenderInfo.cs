// Translated from HSEngine.pas.
using System.Diagnostics.CodeAnalysis;

namespace Aow.Game.World.Map;

// { THexagonSprite.CanChangeTerrain, CanMoveOver, MoveExclusive (12 bytes): Sender is the object
//     that asks (the sprite that changes the terrain, the mover) }
public struct HexSpriteSenderInfo
{
    // Every move and every placed sprite sends itself. A terrain change that no object makes has no sender,
    // and CanChangeTerrain asks SenderOrNull for that.
    [AllowNull]
    public object Sender { readonly get => field!; init; }
    public readonly object? SenderOrNull => Sender;
    public MapField MapField { get; init; }
    public sbyte HexNumber { get; set; }

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override readonly bool Equals(object? obj)
        => throw new NotSupportedException("HexSpriteSenderInfo does not support value equality or identity hashing (issue 417).");

    public override readonly int GetHashCode()
        => throw new NotSupportedException("HexSpriteSenderInfo does not support identity hashing on the game thread (issue 417).");
}
