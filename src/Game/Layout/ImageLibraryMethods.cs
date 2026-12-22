// Layout translated from recovered Delphi forms.
#nullable disable warnings
using System.Globalization;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Rtl;
using static Aow.Rtl.RtlHost;

namespace Aow.Game.Layout;

public static class ImageLibraryMethods
{
    public static ImageLibrary? CheckImageLibrary(this ImageLibrary library, int index, int count, Component sender)
    {
        ImageLibrary? result = library;
        if (index + count > library.Count)
        {
            result = null;
            _ = MessageBox(0, text: $"{library.Name} must have {(index + count).ToString(CultureInfo.InvariantCulture)} Images", caption: $"Error - {sender.Name}", flags: 0);
        }
        else
        {
            for (int i = index; i <= index + count - 1; i++)
            {
                if (!library.ImageExist(i))
                {
                    _ = MessageBox(0, text: $"{library.Name} Image # {i.ToString(CultureInfo.InvariantCulture)} is invalid", caption: $"Error - {sender.Name}", flags: 0);
                    result = null;
                }
            }
        }

        return result;
    }

    public static void DrawTiled(this ImageLibrary library, int index, in SizedRectangle area, ref LockedSurface lockedSurface)
    {
        Rect oldClip = lockedSurface.ClipRectangle;
        int clipRight = area.Left + area.Width > lockedSurface.ClipRectangle.Right ? lockedSurface.ClipRectangle.Right : area.Left + area.Width;
        int clipBottom = area.Top + area.Height > lockedSurface.ClipRectangle.Bottom ? lockedSurface.ClipRectangle.Bottom : area.Top + area.Height;
        Rect rectangle = new(lockedSurface.ClipRectangle.Left, lockedSurface.ClipRectangle.Top, clipRight, clipBottom);
        lockedSurface.ClipRectangle = rectangle;
        if (area.Left + area.Width < oldClip.Right)
        {
            Rect clipRectangle = lockedSurface.ClipRectangle;
            clipRectangle.Right = area.Left + area.Width;
            lockedSurface.ClipRectangle = clipRectangle;
        }

        if (area.Top + area.Height < oldClip.Bottom)
        {
            Rect clipRectangle2 = lockedSurface.ClipRectangle;
            clipRectangle2.Bottom = area.Top + area.Height;
            lockedSurface.ClipRectangle = clipRectangle2;
        }

        LibraryImage tile = ImageDraw.Required(library, index: index);
        int tileWidth = tile.Width;
        int tileHeight = tile.Height;
        for (int j = 0, last = area.Height / tileHeight; j <= last; j++)
        {
            for (int i = 0, lastI = area.Width / tileWidth; i <= lastI; i++)
            {
                tile.ShowClipped(area.Left + (tileWidth * i), area.Top + (tileHeight * j), lockedSurface);
            }
        }

        lockedSurface.ClipRectangle = oldClip;
    }
}
