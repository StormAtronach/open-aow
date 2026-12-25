// Translated from IsoHex.pas.
using Aow.Engine.Nodes;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;

using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.World.Hexes;

// FDynamic, FOpenSides (bit HN-1: the neighbour HN is no hexagon of this kind), FSides (bits
// 0.5: the neighbour HN has another terrain, bits 6.7: the image variant)
public partial class IsometricHex(CustomNode? owner) : AbstractHexagon(owner)
{

    // IsoHex.pas:214
    public new const int ClassId = 131_437;

    protected internal DynamicIsometricHex? Dynamic { get; set; }
    protected internal int OpenSides { get; private set; }
    protected internal int Sides { get; protected set; } = (PresentationRandom.Draw(4) << 6).TruncateToByte();

    // IsoHex.pas:204
    public override void Dispose()
    {
        try
        {
            ReleaseDynamic();
        }
        finally
        {
            TeardownSequence.RunRelease("isometric hex", release: base.Dispose);
        }
    }

    // IsoHex.pas:224
    public override void Disconnect()
    {
        try
        {
            ReleaseDynamic();
        }
        finally
        {
            TeardownSequence.RunRelease("isometric hex", release: base.Disconnect);
        }
    }

    // The dynamic hex leaves this hex even when its disposal throws.
    private void ReleaseDynamic()
    {
        DynamicIsometricHex? dynamic = Dynamic;
        Dynamic = null;
        dynamic?.Dispose();
    }

    // IsoHex.pas:234
    public override void NeighbourTerrainChanged(int hexNumber, in HexSpriteTerrainInfo info) => UpdateTransitions();

    // IsoHex.pas:239
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        HexGeometry.HexToPixel(Owner.HexX, Owner.HexY, out int pixelX, out int pixelY);
        pixelX = pixelX - pixelXSurface - 8;
        pixelY -= pixelYSurface;
        // The hexagon resources of the game set all have image sequences.
        CustomImageLibrary? imageLibrary = Resource.ImageSequenceList!.ImageSequences[0].ImageLibrary;
        ImageDraw.Required(imageLibrary, index: (Sides >>> 6) + 40).Show(pixelX, pixelY, lockedSurface);
        pixelX -= 6;
        pixelY -= 9;
        if ((Sides & 1) != 0)
        {
            ImageDraw.Required(imageLibrary, index: 31).Show(pixelX, pixelY, lockedSurface);
        }

        if ((Sides & 0b0010) != 0)
        {
            ImageDraw.Required(imageLibrary, index: 32).Show(pixelX, pixelY, lockedSurface);
        }

        if ((Sides & 0b0010_0000) != 0)
        {
            ImageDraw.Required(imageLibrary, index: 30).Show(pixelX, pixelY, lockedSurface);
        }
    }

    // IsoHex.pas:256
    public virtual void ShowDynamic(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
    }
}
