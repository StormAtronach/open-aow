namespace Aow.Game.Draw;

/// <summary>The hex sprite reported by a map or combat hover event (issue 326).</summary>
public sealed class HexSpriteEventArgs(HexSprite? hexSprite) : EventArgs
{
    public HexSprite? HexSprite { get; } = hexSprite;
}
