#nullable disable warnings
// Translated from AOWInterfaceImgLib.pas.
using System.Globalization;
using Aow.Rtl;
using static Aow.Rtl.RtlHost;

namespace Aow.Game.Draw.Images;

// { The AOWInterfaceImgLib unit of aowInt.dpl: TInterfaceIL, the image library that holds the
//   pieces the controls are drawn from (frames, textures, lines, icons). Its Draw* methods draw a
//   frame, a texture tile, a single image or a horizontal or vertical line of images into a
//   SizedRectangle, clipped to the surface's clip rectangle, which they narrow while drawing and
//   restore. }
// no fields or virtual methods of its own
public sealed partial class InterfaceImageLibrary(Component? owner) : ImageLibrary(owner)
{

    // AOWInterfaceImgLib.pas:34
    // { CheckIL returns Self when the library holds the Count images from Index on, else nil after a
    //   message box that names the library and the component (Sender) that needs them }
    public InterfaceImageLibrary? CheckImageLibrary(int index, int count, Component sender)
    {
        InterfaceImageLibrary? result = this;
        if (index + count > Count)
        {
            result = null;
            _ = MessageBox(0, text: $"{Name} must have {(index + count).ToString(CultureInfo.InvariantCulture)} Images", caption: $"Error - {sender.Name}", flags: 0);
        }
        else
        {
            for (int i = index; i <= index + count - 1; i++)
            {
                if (!ImageExist(i))
                {
                    _ = MessageBox(0, text: $"{Name} Image # {i.ToString(CultureInfo.InvariantCulture)} is invalid", caption: $"Error - {sender.Name}", flags: 0);
                    result = null;
                }
            }
        }

        return result;
    }

    // AOWInterfaceImgLib.pas:58
    // { DrawILF draws a frame of 8 images: Index the top left corner, +1 the top edge, +2 the top right
    //   corner, +3 the left edge, +4 the right edge, +5 the bottom left corner, +6 the bottom edge, +7
    //   the bottom right corner }
    public void DrawFrame(int index, in SizedRectangle area, ref LockedSurface lockedSurface)
    {
        Rect oldClip = lockedSurface.ClipRectangle;
        int clipRight = area.Left + area.Width > lockedSurface.ClipRectangle.Right ? lockedSurface.ClipRectangle.Right : area.Left + area.Width;

        int clipBottom = area.Top + area.Height > lockedSurface.ClipRectangle.Bottom ? lockedSurface.ClipRectangle.Bottom : area.Top + area.Height;

        LibraryImage topLeft = ImageDraw.Required(this, index: index);
        LibraryImage topEdge = ImageDraw.Required(this, index: index + 1);
        LibraryImage topRight = ImageDraw.Required(this, index: index + 2);
        LibraryImage leftEdge = ImageDraw.Required(this, index: index + 3);
        LibraryImage rightEdge = ImageDraw.Required(this, index: index + 4);
        LibraryImage bottomLeft = ImageDraw.Required(this, index: index + 5);
        LibraryImage bottomEdge = ImageDraw.Required(this, index: index + 6);
        LibraryImage bottomRight = ImageDraw.Required(this, index: index + 7);
        Rect areaClipForLeft = new(lockedSurface.ClipRectangle.Left, lockedSurface.ClipRectangle.Top, clipRight, clipBottom);
        lockedSurface.ClipRectangle = areaClipForLeft;
        topLeft.ShowClipped(area.Left, area.Top, lockedSurface);
        bottomLeft.ShowClipped(area.Left, area.Top + area.Height - bottomLeft.Height, lockedSurface);
        if (area.Left + area.Width - rightEdge.Width < oldClip.Right)
        {
            Rect horizontalEdgesClip = lockedSurface.ClipRectangle;
            horizontalEdgesClip.Right = area.Left + area.Width - rightEdge.Width;
            lockedSurface.ClipRectangle = horizontalEdgesClip;
        }

        for (int tileIndex = 0, last = (area.Width - topLeft.Width - topRight.Width) / topEdge.Width; tileIndex <= last; tileIndex++)
        {
            topEdge.ShowClipped(area.Left + topLeft.Width + (topEdge.Width * tileIndex), area.Top, lockedSurface);
            bottomEdge.ShowClipped(area.Left + bottomLeft.Width + (bottomEdge.Width * tileIndex), area.Top + area.Height - bottomEdge.Height, lockedSurface);
        }

        Rect areaClipForSides = new(lockedSurface.ClipRectangle.Left, lockedSurface.ClipRectangle.Top, clipRight, clipBottom);
        lockedSurface.ClipRectangle = areaClipForSides;
        if (area.Top + area.Height - bottomEdge.Height < oldClip.Bottom)
        {
            Rect verticalEdgesClip = lockedSurface.ClipRectangle;
            verticalEdgesClip.Bottom = area.Top + area.Height - bottomEdge.Height;
            lockedSurface.ClipRectangle = verticalEdgesClip;
        }

        for (int tileIndex = 0, last = (area.Height - topLeft.Height - bottomLeft.Height) / leftEdge.Height; tileIndex <= last; tileIndex++)
        {
            leftEdge.ShowClipped(area.Left, area.Top + topLeft.Height + (leftEdge.Height * tileIndex), lockedSurface);
            rightEdge.ShowClipped(area.Left + area.Width - rightEdge.Width, area.Top + topRight.Height + (rightEdge.Height * tileIndex), lockedSurface);
        }

        Rect areaClipForRight = new(lockedSurface.ClipRectangle.Left, lockedSurface.ClipRectangle.Top, clipRight, clipBottom);
        lockedSurface.ClipRectangle = areaClipForRight;
        topRight.ShowClipped(area.Left + area.Width - topRight.Width, area.Top, lockedSurface);
        bottomRight.ShowClipped(area.Left + area.Width - bottomRight.Width, area.Top + area.Height - bottomRight.Height, lockedSurface);
        lockedSurface.ClipRectangle = oldClip;
    }

    // AOWInterfaceImgLib.pas:105
    // { DrawILT tiles image Index over R }
    public void DrawTiled(int index, in SizedRectangle area, ref LockedSurface lockedSurface)
    {
        Rect oldClip = lockedSurface.ClipRectangle;
        int clipRight = area.Left + area.Width > lockedSurface.ClipRectangle.Right ? lockedSurface.ClipRectangle.Right : area.Left + area.Width;

        int clipBottom = area.Top + area.Height > lockedSurface.ClipRectangle.Bottom ? lockedSurface.ClipRectangle.Bottom : area.Top + area.Height;

        Rect areaClip = new(lockedSurface.ClipRectangle.Left, lockedSurface.ClipRectangle.Top, clipRight, clipBottom);
        lockedSurface.ClipRectangle = areaClip;
        if (area.Left + area.Width < oldClip.Right)
        {
            Rect narrowClip = lockedSurface.ClipRectangle;
            narrowClip.Right = area.Left + area.Width;
            lockedSurface.ClipRectangle = narrowClip;
        }

        if (area.Top + area.Height < oldClip.Bottom)
        {
            Rect shortClip = lockedSurface.ClipRectangle;
            shortClip.Bottom = area.Top + area.Height;
            lockedSurface.ClipRectangle = shortClip;
        }

        LibraryImage tile = ImageDraw.Required(this, index: index);
        int tileWidth = tile.Width;
        int tileHeight = tile.Height;
        for (int row = 0, lastRow = area.Height / tileHeight; row <= lastRow; row++)
        {
            for (int column = 0, lastColumn = area.Width / tileWidth; column <= lastColumn; column++)
            {
                tile.ShowClipped(area.Left + (tileWidth * column), area.Top + (tileHeight * row), lockedSurface);
            }
        }

        lockedSurface.ClipRectangle = oldClip;
    }

    // AOWInterfaceImgLib.pas:133
    // { DrawILI draws image Index at the top left corner of R, clipped to R }
    public void DrawImage(int index, in SizedRectangle area, ref LockedSurface lockedSurface)
    {
        Rect oldClip = lockedSurface.ClipRectangle;
        int clipRight = area.Left + area.Width > lockedSurface.ClipRectangle.Right ? lockedSurface.ClipRectangle.Right : area.Left + area.Width;

        int clipBottom = area.Top + area.Height > lockedSurface.ClipRectangle.Bottom ? lockedSurface.ClipRectangle.Bottom : area.Top + area.Height;

        Rect areaClip = new(lockedSurface.ClipRectangle.Left, lockedSurface.ClipRectangle.Top, clipRight, clipBottom);
        lockedSurface.ClipRectangle = areaClip;
        ImageDraw.Required(this, index: index).ShowClipped(area.Left, area.Top, lockedSurface);
        lockedSurface.ClipRectangle = oldClip;
    }

    // AOWInterfaceImgLib.pas:154
    // { DrawILLh draws a horizontal line of 3 images: Index the left end, +1 the middle (repeated),
    //   +2 the right end }
    public void DrawHorizontalStrip(int index, in SizedRectangle area, ref LockedSurface lockedSurface)
    {
        Rect oldClip = lockedSurface.ClipRectangle;
        int clipRight = area.Left + area.Width > lockedSurface.ClipRectangle.Right ? lockedSurface.ClipRectangle.Right : area.Left + area.Width;

        int clipBottom = area.Top + area.Height > lockedSurface.ClipRectangle.Bottom ? lockedSurface.ClipRectangle.Bottom : area.Top + area.Height;

        Rect areaClipForLeft = new(lockedSurface.ClipRectangle.Left, lockedSurface.ClipRectangle.Top, clipRight, clipBottom);
        lockedSurface.ClipRectangle = areaClipForLeft;
        LibraryImage leftEnd = ImageDraw.Required(this, index: index);
        LibraryImage middle = ImageDraw.Required(this, index: index + 1);
        LibraryImage rightEnd = ImageDraw.Required(this, index: index + 2);
        leftEnd.ShowClipped(area.Left, area.Top, lockedSurface);
        if (area.Left + area.Width - rightEnd.Width < oldClip.Right)
        {
            Rect middleClip = lockedSurface.ClipRectangle;
            middleClip.Right = area.Left + area.Width - rightEnd.Width;
            lockedSurface.ClipRectangle = middleClip;
        }

        for (int tileIndex = 0, last = (area.Width - leftEnd.Width - rightEnd.Width) / middle.Width; tileIndex <= last; tileIndex++)
        {
            middle.ShowClipped(area.Left + leftEnd.Width + (middle.Width * tileIndex), area.Top, lockedSurface);
        }

        Rect areaClipForRight = new(lockedSurface.ClipRectangle.Left, lockedSurface.ClipRectangle.Top, clipRight, clipBottom);
        lockedSurface.ClipRectangle = areaClipForRight;
        rightEnd.ShowClipped(area.Left + area.Width - rightEnd.Width, area.Top, lockedSurface);
        lockedSurface.ClipRectangle = oldClip;
    }

    // AOWInterfaceImgLib.pas:184
    // { DrawILLv draws a vertical line of 3 images: Index the top end, +1 the middle (repeated), +2
    //   the bottom end }
    public void DrawVerticalStrip(int index, in SizedRectangle area, ref LockedSurface lockedSurface)
    {
        Rect oldClip = lockedSurface.ClipRectangle;
        int clipRight = area.Left + area.Width > lockedSurface.ClipRectangle.Right ? lockedSurface.ClipRectangle.Right : area.Left + area.Width;

        int clipBottom = area.Top + area.Height > lockedSurface.ClipRectangle.Bottom ? lockedSurface.ClipRectangle.Bottom : area.Top + area.Height;

        Rect areaClipForTop = new(lockedSurface.ClipRectangle.Left, lockedSurface.ClipRectangle.Top, clipRight, clipBottom);
        lockedSurface.ClipRectangle = areaClipForTop;
        LibraryImage topEnd = ImageDraw.Required(this, index: index);
        LibraryImage middle = ImageDraw.Required(this, index: index + 1);
        LibraryImage bottomEnd = ImageDraw.Required(this, index: index + 2);
        topEnd.ShowClipped(area.Left, area.Top, lockedSurface);
        if (area.Top + area.Height - bottomEnd.Height < oldClip.Bottom)
        {
            Rect middleClip = lockedSurface.ClipRectangle;
            middleClip.Bottom = area.Top + area.Height - bottomEnd.Height;
            lockedSurface.ClipRectangle = middleClip;
        }

        for (int tileIndex = 0, last = (area.Height - topEnd.Height - bottomEnd.Height) / middle.Height; tileIndex <= last; tileIndex++)
        {
            middle.ShowClipped(area.Left, area.Top + topEnd.Height + (middle.Height * tileIndex), lockedSurface);
        }

        Rect areaClipForBottom = new(lockedSurface.ClipRectangle.Left, lockedSurface.ClipRectangle.Top, clipRight, clipBottom);
        lockedSurface.ClipRectangle = areaClipForBottom;
        bottomEnd.ShowClipped(area.Left, area.Top + area.Height - bottomEnd.Height, lockedSurface);
        lockedSurface.ClipRectangle = oldClip;
    }
}
