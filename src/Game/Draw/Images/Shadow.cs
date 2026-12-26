// Translated from ImageLib.pas.
using Aow.Graphics;

namespace Aow.Game.Draw.Images;

// a bit mask shown as a shadow, darkening the 16 bit surface under the set bits (ClassID $14)
public sealed class Shadow(CustomImageLibrary? owner) : BitMask(owner), ILibraryImageClass
{
    static int ILibraryImageClass.ClassId => 20;
    static string ILibraryImageClass.Name => "Shadow";

    static LibraryImage ILibraryImageClass.CreateInstance(CustomImageLibrary? owner) => new Shadow(owner);

    // ImageLib.pas:5106
    // { SupportShowMode asks TLibraryImage, which supports nothing. }
    public override bool SupportShowMode(ShowMode showMode, PixelFormat pixelFormatId) => (pixelFormatId is PixelFormat.Rgb565 or PixelFormat.Rgb555) && base.SupportShowMode(showMode, pixelFormatId);

    // ImageLib.pas:5122
    public override void ShowOpaque(int x, int y, in LockedSurface lockedSurface)
    {
        if (!DataLoaded)
        {
            LoadDiscardableImageData();
            switch (lockedSurface.PixelFormatId)
            {
                case PixelFormat.Rgb565:
                    ShowShadow565(x + Xshift + MaskLeft, y + Yshift + MaskTop, lockedSurface, mask: MaskData, MaskWidth, MaskHeight);
                    break;
                case PixelFormat.Rgb555:
                    ShowShadow555(x + Xshift + MaskLeft, y + Yshift + MaskTop, lockedSurface, mask: MaskData, MaskWidth, MaskHeight);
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
                    ShowShadow565(x + Xshift + MaskLeft, y + Yshift + MaskTop, lockedSurface, mask: MaskData, MaskWidth, MaskHeight);
                    break;
                case PixelFormat.Rgb555:
                    ShowShadow555(x + Xshift + MaskLeft, y + Yshift + MaskTop, lockedSurface, mask: MaskData, MaskWidth, MaskHeight);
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

    private static void ShowShadow565(int x, int y, in LockedSurface lockedSurface, ReadOnlySpan<byte> mask, int width, int height) => Blit.ShowShadow565(x, y, destination: lockedSurface.View(), data: mask, w: width, h: height);

    private static void ShowShadow555(int x, int y, in LockedSurface lockedSurface, ReadOnlySpan<byte> mask, int width, int height) => Blit.ShowShadow555(x, y, destination: lockedSurface.View(), data: mask, w: width, h: height);

}
