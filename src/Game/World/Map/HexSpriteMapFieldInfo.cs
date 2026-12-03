// Translated from HSEngine.pas.

namespace Aow.Game.World.Map;

// { The records a map field passes by reference to the methods of its sprites. }
// { THexagonSprite.UpdateMapField (8 bytes) }
public struct HexSpriteMapFieldInfo
{
    public MapField MapField { get; init; }
    public sbyte HexNumber { get; set; }

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override readonly bool Equals(object? obj)
        => throw new NotSupportedException("HexSpriteMapFieldInfo does not support value equality or identity hashing (issue 417).");

    public override readonly int GetHashCode()
        => throw new NotSupportedException("HexSpriteMapFieldInfo does not support identity hashing on the game thread (issue 417).");
}
