using Aow.Game.Draw;
using Aow.Game.Draw.Images;

using Aow.Game.Host;
using Aow.Game.World.Map;

namespace Aow.Game.World.Hexes;

public partial class UpperIsometricHex
{
    public override void ShowDynamic(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        HexGeometry.HexToPixel(Owner.HexX, Owner.HexY, out int pixelX, out int pixelY);
        pixelX = pixelX - pixelXSurface - 8;
        pixelY -= pixelYSurface;
        // The hexagon resources of the game set all have image sequences.
        CustomImageLibrary? imageLibrary = base.Resource.ImageSequenceList!.ImageSequences[0].ImageLibrary;
        int variant = FrameFixtureInputs.TextureVariant(this);
        if (variant == 3)
        {
            variant = 0;
        }
        ImageDraw.Required(imageLibrary, index: (Sides >>> 6) + 40).Show(pixelX, pixelY, lockedSurface);
        if (OpenSides != 0)
        {
            if ((OpenSides & 1) != 0)
            {
                if ((OpenSides & 0b0010_0000) == 0)
                {
                    ImageDraw.Required(imageLibrary, index: 18).Show(pixelX - 19, pixelY - 48 - 16, lockedSurface);
                }

                if ((OpenSides & 0b0010) == 0)
                {
                    ImageDraw.Required(imageLibrary, index: 19).Show(pixelX - 19, pixelY - 48 - 16, lockedSurface);
                }

                if ((OpenSides & 0b0010_0010) == 0b0010_0010)
                {
                    ImageDraw.Required(imageLibrary, index: 23).Show(pixelX - 20, pixelY - 48 - 16, lockedSurface);
                }
                else
                {
                    if ((OpenSides & 0b0010_0010) == 0)
                    {
                        ImageDraw.Required(imageLibrary, index: 20).Show(pixelX - 20, pixelY - 50 - 16, lockedSurface);
                    }
                }
            }

            if ((OpenSides & 0b1000) != 0)
            {
                if ((OpenSides & 0b0001_0000) != 0)
                {
                    if ((OpenSides & 0b0010_0000) != 0)
                    {
                        ImageDraw.Required(imageLibrary, index: 17).Show(pixelX - 19 - 32, pixelY - 16, lockedSurface);
                    }
                    else
                    {
                        ImageDraw.Required(imageLibrary, index: variant + 3).Show(pixelX - 19 - 32, pixelY - 16, lockedSurface);
                    }
                }

                if ((OpenSides & 0b0100) != 0)
                {
                    if ((OpenSides & 0b0010) != 0)
                    {
                        ImageDraw.Required(imageLibrary, index: 16).Show(pixelX - 19 + 16 + 16, pixelY - 16, lockedSurface);
                    }
                    else
                    {
                        ImageDraw.Required(imageLibrary, index: variant).Show(pixelX - 19 + 16 + 16, pixelY - 16, lockedSurface);
                    }
                }

                if ((OpenSides & 0b0001_0100) == 0b0001_0100)
                {
                    ImageDraw.Required(imageLibrary, index: 13).Show(pixelX - 19, pixelY, lockedSurface);
                }
                else
                {
                    if ((OpenSides & 0b0001_0100) == 0)
                    {
                        ImageDraw.Required(imageLibrary, index: 6).Show(pixelX - 19, pixelY, lockedSurface);
                    }
                }
            }
            else
            {
                if ((OpenSides & 0b0001_0000) != 0)
                {
                    if ((OpenSides & 0b0010_0000) == 0)
                    {
                        ImageDraw.Required(imageLibrary, index: 25).Show(pixelX - 19 - 32, pixelY - 16, lockedSurface);
                    }
                    else
                    {
                        if ((OpenSides & 1) != 0)
                        {
                            ImageDraw.Required(imageLibrary, index: 15).Show(pixelX - 19 - 32, pixelY - 16, lockedSurface);
                        }
                        else
                        {
                            ImageDraw.Required(imageLibrary, index: variant + 10).Show(pixelX - 19 - 32, pixelY - 16, lockedSurface);
                        }
                    }
                }

                if ((OpenSides & 0b0100) != 0)
                {
                    if ((OpenSides & 0b0010) == 0)
                    {
                        ImageDraw.Required(imageLibrary, index: 24).Show(pixelX - 19 + 32, pixelY - 16, lockedSurface);
                    }
                    else
                    {
                        if ((OpenSides & 1) != 0)
                        {
                            ImageDraw.Required(imageLibrary, index: 14).Show(pixelX - 19 + 32, pixelY - 16, lockedSurface);
                        }
                        else
                        {
                            ImageDraw.Required(imageLibrary, index: variant + 7).Show(pixelX - 19 + 32, pixelY - 16, lockedSurface);
                        }
                    }
                }
            }
        }
    }
}
