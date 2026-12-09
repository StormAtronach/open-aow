// Translated from ImageLib.pas.
using Aow.Graphics;

namespace Aow.Game.Draw.Images;

// a bit mask shown as a shadow, darkening the 16 bit surface under the set bits (ClassID $14)
public sealed class Shadow(CustomImageLibrary owner) : BitMask(owner), ILibraryImageClass
{
    static int ILibraryImageClass.ClassId => 20;
    static string ILibraryImageClass.Name => "Shadow";

    static LibraryImage ILibraryImageClass.CreateInstance(CustomImageLibrary owner) => new Shadow(owner);

    // ImageLib.pas:5106
    // { SupportShowMode asks TLibraryImage, which supports nothing. }
    public override bool SupportShowMode(ShowMode showMode, PixelFormat pixelFormatId) => (pixelFormatId is PixelFormat.Rgb565 or PixelFormat.Rgb555) && base.SupportShowMode(showMode, pixelFormatId);

    // ImageLib.pas:5122
    public override void ShowOpaque(int X, int Y, in LockedSurface lockedSurface)
    {
        if (!DataLoaded)
        {
            LoadDiscardableImageData();
            switch (lockedSurface.PixelFormatId)
            {
                case PixelFormat.Rgb565:
                    ShowShadow565(X + Xshift + MaskLeft, Y + Yshift + MaskTop, lockedSurface, data: MaskData, MaskWidth, MaskHeight);
                    break;
                case PixelFormat.Rgb555:
                    ShowShadow555(X + Xshift + MaskLeft, Y + Yshift + MaskTop, lockedSurface, data: MaskData, MaskWidth, MaskHeight);
                    break;
                case PixelFormat.None:
                case PixelFormat.Pal8:
                case PixelFormat.Argb1555:
                case PixelFormat.Rgb24:
                case PixelFormat.Bgr24:
                case PixelFormat.Rgb32:
                case PixelFormat.Xrgb32:
                default:
                    throw new NotSupportedException("Surface format not supported");
            }

            ReleaseAfterDraw();
        }
        else
        {
            switch (lockedSurface.PixelFormatId)
            {
                case PixelFormat.Rgb565:
                    ShowShadow565(X + Xshift + MaskLeft, Y + Yshift + MaskTop, lockedSurface, data: MaskData, MaskWidth, MaskHeight);
                    break;
                case PixelFormat.Rgb555:
                    ShowShadow555(X + Xshift + MaskLeft, Y + Yshift + MaskTop, lockedSurface, data: MaskData, MaskWidth, MaskHeight);
                    break;
                case PixelFormat.None:
                case PixelFormat.Pal8:
                case PixelFormat.Argb1555:
                case PixelFormat.Rgb24:
                case PixelFormat.Bgr24:
                case PixelFormat.Rgb32:
                case PixelFormat.Xrgb32:
                default:
                    throw new NotSupportedException("Surface format not supported");
            }
        }
    }

    private static void ShowShadow565(int X, int Y, in LockedSurface lockedSurface, ReadOnlySpan<byte> data, int width, int height) => Blit.ShowShadow565(X, Y, destination: lockedSurface.View(), data, w: width, h: height);

    private static void ShowShadow555(int X, int Y, in LockedSurface lockedSurface, ReadOnlySpan<byte> data, int width, int height) => Blit.ShowShadow555(X, Y, destination: lockedSurface.View(), data, w: width, h: height);

}
