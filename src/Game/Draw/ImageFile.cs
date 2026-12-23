// Translated from GFXE.pas.
using Aow.Rtl;

namespace Aow.Game.Draw;

// an image file format, all class functions
public class ImageFile : IImageFileClass
{
    // GFXE.pas:693
    public static string Name => throw AbstractErrorException.Create("Abstract Error");

    // GFXE.pas:694
    public static string Extension => throw AbstractErrorException.Create("Abstract Error");

    // GFXE.pas:695
    public static string Description => throw AbstractErrorException.Create("Abstract Error");

    // GFXE.pas:696
    public static PixelFormat GetPixelFormatId(string fileName) => throw AbstractErrorException.Create("Abstract Error");

    // GFXE.pas:697
    public static Surface CreateSurface(string fileName) => throw AbstractErrorException.Create("Abstract Error");

    // GFXE.pas:698
    public static GraphicsResult LoadToSurfaceDescription(string fileName, ref readonly LockedSurface lockedSurface, int x, int y) => throw AbstractErrorException.Create("Abstract Error");

}
