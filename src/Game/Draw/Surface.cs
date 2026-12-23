#nullable disable warnings
// Translated from GFXE.pas.
using Aow.Graphics;
using Aow.Rtl;
using static Aow.Rtl.DelphiAssert;

namespace Aow.Game.Draw;

// the abstract surface. GetWidth and GetHeight are abstract
public partial class Surface : IDisposable
{
    // GFXE.pas:11964
    public virtual Color? GetColor(int x, int y)
    {
        LockedSurface lockedSurface = default;
        if (Lock(ref lockedSurface).IsSuccess())
        {
            try
            {
                Assert(x >= 0 && x < lockedSurface.Width && y >= 0 && y < lockedSurface.Height, message: "Coordinates out of bounds!", file: "GFXE.pas", line: 11974);
                // { 8 bit pixels need the palette; 1555 and the TColor ordered 24 bit layout are not handled }
                ushort pixel;
                switch (lockedSurface.PixelFormatId)
                {
                    case PixelFormat.Rgb555:
                        pixel = lockedSurface.View().UInt16(x + x + (y * lockedSurface.Pitch));
                        return Color.FromPacked(((pixel & 0b0111_1100_0000_0000) >>> 7) + ((pixel & 0b0011_1110_0000) << 6) + ((pixel & 0b0001_1111) << 19));
                    case PixelFormat.Rgb565:
                        pixel = lockedSurface.View().UInt16(x + x + (y * lockedSurface.Pitch));
                        return Color.FromPacked(((pixel & 0b1111_1000_0000_0000) >>> 8) + ((pixel & 0b0111_1110_0000) << 5) + ((pixel & 0b0001_1111) << 19));
                    case PixelFormat.Pal8:
                        Assert(lockedSurface.Palette is not null, message: "Palette not found, cannot retrieve color (GetColor)", file: "GFXE.pas", line: 11986);
                        byte index = lockedSurface.View().Byte(x + (y * lockedSurface.Pitch));
                        Palette.Entry entry = lockedSurface.Palette[index];
                        return Color.FromPacked(entry.Red + (entry.Green << 8) + (entry.Blue << 16));
                    case PixelFormat.Rgb24:
                        SurfaceView pixelView = lockedSurface.View(x + x + x + (y * lockedSurface.Pitch));
                        return Color.FromPacked(pixelView[2] + (pixelView[1] << 8) + (pixelView[0] << 16));
                    case PixelFormat.Rgb32:
                        int widePixel = (int)lockedSurface.View().Dword((x << 2) + (y * lockedSurface.Pitch));
                        return Color.FromPacked(((widePixel & 0xFF_00_00) >>> 16) + (widePixel & 0xFF00) + ((widePixel & 0xFF) << 16));
                    case PixelFormat.None:
                    case PixelFormat.Argb1555:
                    case PixelFormat.Bgr24:
                    case PixelFormat.Xrgb32:
                    default:
                        Assert(false, message: "Pixel format not supported (GetColor)", file: "GFXE.pas", line: 11999);
                        return null;
                }
            }
            finally
            {
                _ = Unlock();
            }
        }
        else
        {
            Assert(false, message: "Cannot Lock Surface", file: "GFXE.pas", line: 12004);
            return null;
        }
    }

    // GFXE.pas:11924
    // { The original unit was longer: the line numbers compiled into the Assert calls (11932 for the next Assert below) prove that 737 more lines preceded this point. Their content is unknown; the blank lines below keep the Assert line numbers identical. }
    public virtual int GetPixelInfo(int x, int y)
    {
        LockedSurface lockedSurface = default;
        if (Lock(ref lockedSurface).IsSuccess())
        {
            try
            {
                Assert(x >= 0 && x < lockedSurface.Width && y >= 0 && y < lockedSurface.Height, message: "Coordinates out of bounds!", file: "GFXE.pas", line: 11932);
                switch (lockedSurface.BitCount)
                {
                    case 8:
                        return lockedSurface.View().Byte(x + (y * lockedSurface.Pitch));
                    case 16:
                        return lockedSurface.View().UInt16(x + x + (y * lockedSurface.Pitch));
                    case 24:
                        if (x + 1 < lockedSurface.Width)
                        {
                            return (int)lockedSurface.View().Dword(x + x + x + (y * lockedSurface.Pitch)) & 0xFF_FF_FF;
                        }
                        else
                        {
                            int offset = x + x + x + (y * lockedSurface.Pitch);
                            return lockedSurface.View().UInt16(offset) + (lockedSurface.View().Byte(offset + 2) << 16);
                        }
                    case 32:
                        return (int)lockedSurface.View().Dword((x << 2) + (y * lockedSurface.Pitch));
                    default:
                        Assert(false, message: "Pixel format not supported (GetColor)", file: "GFXE.pas", line: 11946);
                        return 0;
                }
            }
            finally
            {
                _ = Unlock();
            }
        }
        else
        {
            Assert(false, message: "Cannot Lock Surface", file: "GFXE.pas", line: 11951);
            return -1;
        }
    }

    // GFXE.pas:398
    public virtual int Width => throw AbstractErrorException.Create("Abstract Error");

    // GFXE.pas:399
    public virtual int Height => throw AbstractErrorException.Create("Abstract Error");

    // GFXE.pas:11954
    public virtual PixelFormat GetPixelFormatId()
    {
        PixelFormat result;
        LockedSurface lockedSurface = default;
        if (Lock(ref lockedSurface).IsSuccess())
        {
            result = lockedSurface.PixelFormatId;
            _ = Unlock();
        }
        else
        {
            return PixelFormat.None;
        }

        return result;
    }

    // GFXE.pas:12007
    public virtual GraphicsResult Blit(Surface? destination, Rect? sourceRectangle, int x, int y)
    {
        GraphicsResult result;
        Rect wholeRectangle = default;
        if (destination.PixelFormatId == PixelFormatId)
        {
            LockedSurface destinationSurface = default;
            if (destination.Lock(ref destinationSurface).IsSuccess())
            {
                LockedSurface sourceSurface = default;
                if (Lock(ref sourceSurface).IsSuccess())
                {
                    if (sourceRectangle is null)
                    {
                        wholeRectangle.Left = 0;
                        wholeRectangle.Right = sourceSurface.Width;
                        wholeRectangle.Top = 0;
                        wholeRectangle.Bottom = sourceSurface.Height;
                        sourceRectangle = wholeRectangle;
                    }

                    SurfaceView sourceView = sourceSurface.View((sourceRectangle.Value.Left * sourceSurface.BitCount / 8) + (sourceRectangle.Value.Top * sourceSurface.Pitch));
                    SurfaceView destinationView = destinationSurface.View((x * destinationSurface.BitCount / 8) + (y * destinationSurface.Pitch));
                    Graphics.Blit.BlitRectangle(sourceView, d: destinationView, w: (sourceRectangle.Value.Right - sourceRectangle.Value.Left) * destinationSurface.BitCount / 8, h: sourceRectangle.Value.Bottom - sourceRectangle.Value.Top);
                    _ = Unlock();
                    result = GraphicsResult.Ok;
                }
                else
                {
                    result = GraphicsResult.CannotLock;
                }

                _ = destination.Unlock();
            }
            else
            {
                return GraphicsResult.CannotLock;
            }
        }
        else
        {
            return GraphicsResult.PixelFormatNotSupported;
        }

        return result;
    }

    // GFXE.pas:12045
    public virtual GraphicsResult BlitClipped(Surface destination, Rect? sourceRectangle, int x, int y)
    {
        Rect clippedRectangle = default;
        if (sourceRectangle is null)
        {
            clippedRectangle.Left = 0;
            int width = Width;
            clippedRectangle.Right = width;
            clippedRectangle.Top = 0;
            int height = Height;
            clippedRectangle.Bottom = height;
        }
        else
        {
            clippedRectangle = sourceRectangle.Value;
            int width = Width;
            if (clippedRectangle.Right > width)
            {
                int width2 = Width;
                clippedRectangle.Right = width2;
            }

            if (clippedRectangle.Left < 0)
            {
                x -= clippedRectangle.Left;
                clippedRectangle.Left = 0;
            }
        }

        if (x < 0)
        {
            clippedRectangle.Left -= x;
            x = 0;
        }

        int blitWidth = clippedRectangle.Right - clippedRectangle.Left;
        if (destination.Width < x + blitWidth)
        {
            blitWidth -= x + blitWidth - destination.Width;
        }

        int height2 = Height;
        if (clippedRectangle.Bottom > height2)
        {
            int height = Height;
            clippedRectangle.Bottom = height;
        }

        if (clippedRectangle.Top < 0)
        {
            y -= clippedRectangle.Top;
            clippedRectangle.Top = 0;
        }

        if (y < 0)
        {
            clippedRectangle.Top -= y;
            y = 0;
        }

        int blitHeight = clippedRectangle.Bottom - clippedRectangle.Top;
        if (destination.Height < blitHeight + y)
        {
            blitHeight -= blitHeight + y - destination.Height;
        }
        if (blitWidth > 0 && blitHeight > 0)
        {
            clippedRectangle.Right = blitWidth + clippedRectangle.Left;
            clippedRectangle.Bottom = clippedRectangle.Top + blitHeight;
            return Blit(destination, sourceRectangle: clippedRectangle, x, y);
        }
        else
        {
            return GraphicsResult.Ok;
        }
    }

    // GFXE.pas:12130
    public virtual GraphicsResult BlitColorKey(Surface destination, Rect? sourceRectangle, int x, int y, int colorKey)
    {
        GraphicsResult result;
        Rect wholeRectangle = default;
        if (destination.PixelFormatId == PixelFormatId && PixelFormatId.BitCount() == 16)
        {
            LockedSurface destinationSurface = default;
            if (destination.Lock(ref destinationSurface).IsSuccess())
            {
                LockedSurface sourceSurface = default;
                if (Lock(ref sourceSurface).IsSuccess())
                {
                    if (sourceRectangle is null)
                    {
                        wholeRectangle.Left = 0;
                        wholeRectangle.Right = sourceSurface.Width;
                        wholeRectangle.Top = 0;
                        wholeRectangle.Bottom = sourceSurface.Height;
                        sourceRectangle = wholeRectangle;
                    }

                    SurfaceView sourceView = sourceSurface.View((sourceRectangle.Value.Left * sourceSurface.BitCount / 8) + (sourceRectangle.Value.Top * sourceSurface.Pitch));
                    SurfaceView destinationView = destinationSurface.View((x * destinationSurface.BitCount / 8) + (y * destinationSurface.Pitch));
                    Graphics.Blit.BlitColorKey16(sourceView, d: destinationView, w: sourceRectangle.Value.Right - sourceRectangle.Value.Left, h: sourceRectangle.Value.Bottom - sourceRectangle.Value.Top, key: colorKey);
                    result = GraphicsResult.Ok;
                    _ = Unlock();
                }
                else
                {
                    result = GraphicsResult.CannotLock;
                }

                _ = destination.Unlock();
            }
            else
            {
                return GraphicsResult.CannotLock;
            }
        }
        else
        {
            return GraphicsResult.PixelFormatNotSupported;
        }

        return result;
    }

    // GFXE.pas:12168
    public virtual GraphicsResult BlitColorKeyClipped(Surface destination, Rect? sourceRectangle, int x, int y, int colorKey)
    {
        Rect clippedRectangle = default;
        if (sourceRectangle is null)
        {
            clippedRectangle.Left = 0;
            int width = Width;
            clippedRectangle.Right = width;
            clippedRectangle.Top = 0;
            int height = Height;
            clippedRectangle.Bottom = height;
        }
        else
        {
            clippedRectangle = sourceRectangle.Value;
            int width = Width;
            if (clippedRectangle.Right > width)
            {
                int width2 = Width;
                clippedRectangle.Right = width2;
            }

            if (clippedRectangle.Left < 0)
            {
                x -= clippedRectangle.Left;
                clippedRectangle.Left = 0;
            }
        }

        if (x < 0)
        {
            clippedRectangle.Left -= x;
            x = 0;
        }

        int blitWidth = clippedRectangle.Right - clippedRectangle.Left;
        if (destination.Width < x + blitWidth)
        {
            blitWidth -= x + blitWidth - destination.Width;
        }

        int height2 = Height;
        if (clippedRectangle.Bottom > height2)
        {
            int height = Height;
            clippedRectangle.Bottom = height;
        }

        if (clippedRectangle.Top < 0)
        {
            y -= clippedRectangle.Top;
            clippedRectangle.Top = 0;
        }

        if (y < 0)
        {
            clippedRectangle.Top -= y;
            y = 0;
        }

        int blitHeight = clippedRectangle.Bottom - clippedRectangle.Top;
        if (destination.Height < blitHeight + y)
        {
            blitHeight -= blitHeight + y - destination.Height;
        }
        if (blitWidth > 0 && blitHeight > 0)
        {
            clippedRectangle.Right = blitWidth + clippedRectangle.Left;
            clippedRectangle.Bottom = clippedRectangle.Top + blitHeight;
            return BlitColorKey(destination, sourceRectangle: clippedRectangle, x, y, colorKey);
        }
        else
        {
            return GraphicsResult.Ok;
        }
    }

    // GFXE.pas:12102
    public virtual GraphicsResult BlitStretch(Surface? destination, Rect? sourceRectangle, Rect? destinationRectangle)
    {
        Rect wholeSource = default;
        Rect wholeDestination = default;
        if (sourceRectangle is null)
        {
            wholeSource.Left = 0;
            int width = Width;
            wholeSource.Right = width;
            wholeSource.Top = 0;
            int height = Height;
            wholeSource.Bottom = height;
            sourceRectangle = wholeSource;
        }

        if (destinationRectangle is null)
        {
            wholeDestination.Left = 0;
            int width = destination.Width;
            wholeDestination.Right = width;
            wholeDestination.Top = 0;
            int height = destination.Height;
            wholeDestination.Bottom = height;
            destinationRectangle = wholeDestination;
        }

        return sourceRectangle.Value.Right - sourceRectangle.Value.Left == destinationRectangle.Value.Right - destinationRectangle.Value.Left && sourceRectangle.Value.Bottom - sourceRectangle.Value.Top == destinationRectangle.Value.Bottom - destinationRectangle.Value.Top
            ? Blit(destination, sourceRectangle, destinationRectangle.Value.Left, destinationRectangle.Value.Top)
            : GraphicsResult.NotSupported;
    }

    // GFXE.pas:12225
    public virtual GraphicsResult Lock(ref LockedSurface lockedSurface) => GraphicsResult.NotSupported;

    // GFXE.pas:12248
    public virtual GraphicsResult Unlock() => GraphicsResult.NotSupported;

    // GFXE.pas:12230
    public virtual GraphicsResult Lock(ref LockedSurface lockedSurface, in Rect rectangle)
    {
        bool fitsVertically = rectangle.Left >= 0 && rectangle.Top >= 0;
        if (fitsVertically)
        {
            int height = Height;
            fitsVertically = rectangle.Bottom <= height;
        }

        bool isInside = fitsVertically;
        if (isInside)
        {
            int width = Width;
            isInside = rectangle.Right <= width;
        }

        GraphicsResult result;
        if (isInside)
        {
            result = Lock(ref lockedSurface);
            if (result.IsSuccess())
            {
                lockedSurface.DataIndex = lockedSurface.DataIndex + ((rectangle.Left * lockedSurface.BitCount) >>> 3) + (rectangle.Top * lockedSurface.Pitch);
                lockedSurface.Width = rectangle.Right - rectangle.Left;
                lockedSurface.Height = rectangle.Bottom - rectangle.Top;
                Rect clipRectangle = lockedSurface.ClipRectangle;
                clipRectangle.Right = lockedSurface.Width;
                lockedSurface.ClipRectangle = clipRectangle;
                Rect clipRectangle2 = lockedSurface.ClipRectangle;
                clipRectangle2.Bottom = lockedSurface.Height;
                lockedSurface.ClipRectangle = clipRectangle2;
            }
        }
        else
        {
            return GraphicsResult.Error;
        }

        return result;
    }

    // GFXE.pas:12253
    public virtual GraphicsResult Unlock(in LockedSurface lockedSurface) => Unlock();

    // GFXE.pas:12220
    public virtual GraphicsResult UpdatePalette() => GraphicsResult.NotSupported;

    // GFXE.pas:12258
    public virtual GraphicsResult Resize(int width, int height) => GraphicsResult.NotSupported;

    public PixelFormat PixelFormatId => GetPixelFormatId();

    public virtual void Dispose()
    {
    }
}
