
using System.Diagnostics.CodeAnalysis;
using Aow.Game.Draw;
using Aow.Game.World.Map;

namespace Aow.Game.Units;

public sealed partial class ItemHSList
{
    // The item sprite sets it in the initializer. Null while the base constructor runs, for which a reader
    // asks SpriteOrNull.
    [AllowNull]
    internal ItemHexSprite Sprite { get; init; }

    private ItemHexSprite? SpriteOrNull => Sprite;

    public override GameEngine GetEngine() => SpriteOrNull is not null ? Sprite.GetEngine() : base.GetEngine();

    public override MapCoordinate GetLocation() => new(
        Sprite.HexX,
        Sprite.HexY,
        Sprite.HexLevel);
}
