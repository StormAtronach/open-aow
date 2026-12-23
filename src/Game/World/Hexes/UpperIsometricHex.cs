// Translated from IsoHex.pas.
using Aow.Engine.Nodes;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;

using Aow.Game.World.Map;

namespace Aow.Game.World.Hexes;

public partial class UpperIsometricHex(CustomNode? owner) : IsometricHex(owner)
{
    public new const int ClassId = 131_440;

    // IsoHex.pas:355
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        if (Dynamic is null)
        {
            HexGeometry.HexToPixel(Owner.HexX, Owner.HexY, out int pixelX, out int pixelY);
            pixelX = pixelX - pixelXSurface - 8;
            pixelY -= pixelYSurface;
            // The hexagon resources of the game set all have image sequences.
            CustomImageLibrary? imageLibrary = base.Resource.ImageSequenceList!.ImageSequences[0].ImageLibrary;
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
    }

    public new class Resource(CustomNode? owner) : IsometricHexResource(owner)
    {
        public new const int ClassId = 131_441;

        // IsoHex.pas:443
        public override int ResourceUserClassId() => UpperIsometricHex.ClassId;

        // IsoHex.pas:448
        public override string ResourceEditName() => s_upperIsometricHexText;

        private static readonly string s_upperIsometricHexText = "Upper Isometric Hexagon";

    }
}
