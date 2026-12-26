using System.Diagnostics.CodeAnalysis;
using Aow.Game.World.Hexes;
using Aow.Game.World.Map;

namespace Aow.Game.Draw;

public sealed partial class DynamicIsometricHex
{
    // The hexagon that owns the sprite. Dispose clears it, and no map shows the sprite after that. A second
    // Dispose asks HexOrNull.
    [AllowNull]
    private IsometricHex Hex { get; set; }

    private IsometricHex? HexOrNull => Hex;

    private MapField Field => Hex.Owner;

    // IsoHex.pas:109. The TEObject body runs with a null owner (the hexagon owns the sprite directly,
    // not as a child), then the sprite is attached and the field of the hexagon shows it.
    public DynamicIsometricHex(IsometricHex owner) : base(null)
    {
        Hex = owner;
        _ = Field.AddHexSprite(this, hexNumber: 0);
    }

    public override GameEngine GetEngine() => Hex.GetEngine();

    public override int Level => ((IsometricHexResource)Hex.Resource).DynamicLevel;
    public override sbyte HexX => (sbyte)Field.HexX;
    public override sbyte HexY => (sbyte)Field.HexY;
    public override sbyte HexLevel => (sbyte)Field.HexLevel;

    public override int GetShowPriority()
    {
        int x = (Field.HexX * 32) + 8;
        int y = ((Field.HexX & 1) * 16) + (Field.HexY * 32);
        return (Level << 26) + ((y + 32) << 13) + x + 8;
    }

    public override void Show(int x, int y, in LockedSurface surface) => Hex.ShowDynamic(x, y, lockedSurface: surface);

    public override void Dispose()
    {
        if (HexOrNull is not null)
        {
            if (Hex.Visible)
            {
                _ = Field.Owner.Map.DynamicVisibleHexSprite.RemoveChild(this);
            }

            _ = Field.RemoveHexSprite(this);
            Hex.Dynamic = null;
            Hex = null;
        }
        SetOwnerWithoutNotify(null);
        base.Dispose();
    }
}
