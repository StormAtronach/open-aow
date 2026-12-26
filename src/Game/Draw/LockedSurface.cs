using Aow.Graphics;
using Aow.Rtl;

namespace Aow.Game.Draw;

// GFXE.pas: the description of a locked surface (graphics.md 3.1). The original record is 60
// bytes and its assembler readers use the field offsets. No reader in the port sees it as bytes,
// so it is a plain struct. The original's `Data: Pointer` is two fields: Data, the block of memory
// that holds the surface's rows, and DataIndex, the byte index of the first byte of row 0 in it.
// `Pointer(Integer(SD.Data) + n)` is DataIndex + n, and `SD.Data = nil` is a null Data.
public struct LockedSurface
{
    public int Width { get; set; }
    public int Height { get; set; }
    public int BitCount { get; set; }
    public int Pitch { get; set; }

    public Rect ClipRectangle { get; set; }

    /// <summary>The whole surface of a descriptor that <see cref="Surface.Lock"/> filled. A drawing clip that
    /// leaves it writes past the rows. It does not hold for a descriptor from <see cref="CreateFrom"/>:
    /// that one starts at its region and keeps the width and the height of its source, so its clip
    /// rectangle is the only bound.</summary>
    public readonly Rect Bounds => new(0, 0, Width, Height);

    /// <summary>Narrows the clip to its common part with a rectangle. Returns false and keeps the clip when
    /// there is none, and then nothing is to draw. A drawing routine that wants its own clip narrows the
    /// one it was given, because a clip past the surface writes past the rows (issue 663). The caller
    /// puts the old clip back.</summary>
    public bool TryNarrowClip(in Rect rectangle)
    {
        if (!ClipRectangle.Intersect(rectangle, result: out Rect narrowed))
        {
            return false;
        }

        ClipRectangle = narrowed;
        return true;
    }

    public byte[]? Data { get; set; }
    public int DataIndex { get; set; }
    public Palette? Palette { get; init; }
    public PixelFormat PixelFormatId { get; init; }

    public int RMask { get; internal set; }
    public int GMask { get; internal set; }
    public int BMask { get; internal set; }
    public int AMask { get; internal set; }

    // The view of the surface's rows for the blitters, moved by a byte offset from the first
    // pixel of row 0 (`Pointer(Integer(SD.Data) + Offset)` with `SD.Pitch` in the original), with
    // the descriptor's clip rectangle.
    public readonly SurfaceView View(int offset = 0) => new(Data, start: DataIndex + offset, Pitch, clip: ClipRectangle);

    internal static GraphicsResult BlitSprite16(in LockedSurface source, Rect sourceRectangle, in LockedSurface destination, int x, int y, Color colorKey)
    {
        if (source.BitCount == 16 && destination.PixelFormatId == source.PixelFormatId)
        {
            int key = PixelFormats.Color2PixelInfo(colorKey, source.PixelFormatId, palette: null);
            SurfaceView sourceView = source.View((source.Pitch * sourceRectangle.Top) + (sourceRectangle.Left * 2));
            SurfaceView destinationView = destination.View((destination.Pitch * y) + (x * 2));
            Blit.BlitColorKey16(sourceView, d: destinationView, w: sourceRectangle.Right - sourceRectangle.Left, h: sourceRectangle.Bottom - sourceRectangle.Top, key: key);
            return GraphicsResult.Ok;
        }
        else
        {
            return GraphicsResult.PixelFormatNotSupported;
        }
    }

    internal static GraphicsResult BlitSurfaceDescriptionRectangleClipped(in LockedSurface source, Rect sourceRectangle, in LockedSurface destination, int x, int y)
    {
        if (sourceRectangle.Right > source.ClipRectangle.Right)
        {
            sourceRectangle.Right = source.ClipRectangle.Right;
        }

        if (sourceRectangle.Left < source.ClipRectangle.Left)
        {
            x += source.ClipRectangle.Left - sourceRectangle.Left;
            sourceRectangle.Left = source.ClipRectangle.Left;
        }

        if (x < destination.ClipRectangle.Left)
        {
            sourceRectangle.Left += destination.ClipRectangle.Left - x;
            x = destination.ClipRectangle.Left;
        }

        int width = sourceRectangle.Right - sourceRectangle.Left;
        if (x + width > destination.ClipRectangle.Right)
        {
            width -= x + width - destination.ClipRectangle.Right;
        }

        if (sourceRectangle.Bottom > source.ClipRectangle.Bottom)
        {
            sourceRectangle.Bottom = source.ClipRectangle.Bottom;
        }

        if (sourceRectangle.Top < source.ClipRectangle.Top)
        {
            y += source.ClipRectangle.Top - sourceRectangle.Top;
            sourceRectangle.Top = source.ClipRectangle.Top;
        }

        if (destination.ClipRectangle.Top > y)
        {
            sourceRectangle.Top += destination.ClipRectangle.Top - y;
            y = destination.ClipRectangle.Top;
        }

        int height = sourceRectangle.Bottom - sourceRectangle.Top;
        if (y + height > destination.ClipRectangle.Bottom)
        {
            height -= y + height - destination.ClipRectangle.Bottom;
        }
        if (source.PixelFormatId == destination.PixelFormatId)
        {
            if (width > 0 && height > 0)
            {
                width = (source.BitCount * width) >>> 3;
                SurfaceView sourceView = source.View((source.Pitch * sourceRectangle.Top) + ((source.BitCount * sourceRectangle.Left) >>> 3));
                SurfaceView destinationView = destination.View((destination.Pitch * y) + ((destination.BitCount * x) >>> 3));
                Blit.BlitRectangle(sourceView, d: destinationView, w: width, h: height);
            }

            return GraphicsResult.Ok;
        }
        else
        {
            return GraphicsResult.PixelFormatNotSupported;
        }
    }

    internal static GraphicsResult BlitSpriteClipped16(in LockedSurface source, Rect sourceRectangle, in LockedSurface destination, int x, int y, Color colorKey)
    {
        if (source.BitCount == 16 && destination.BitCount == 16)
        {
            if (sourceRectangle.Right > source.ClipRectangle.Right)
            {
                sourceRectangle.Right = source.ClipRectangle.Right;
            }

            if (sourceRectangle.Left < source.ClipRectangle.Left)
            {
                x += source.ClipRectangle.Left - sourceRectangle.Left;
                sourceRectangle.Left = source.ClipRectangle.Left;
            }

            if (x < destination.ClipRectangle.Left)
            {
                sourceRectangle.Left += destination.ClipRectangle.Left - x;
                x = destination.ClipRectangle.Left;
            }

            int width = sourceRectangle.Right - sourceRectangle.Left;
            if (width + x > destination.ClipRectangle.Right)
            {
                width -= width + x - destination.ClipRectangle.Right;
            }

            if (sourceRectangle.Bottom > source.ClipRectangle.Bottom)
            {
                sourceRectangle.Bottom = source.ClipRectangle.Bottom;
            }

            if (sourceRectangle.Top < source.ClipRectangle.Top)
            {
                y += source.ClipRectangle.Top - sourceRectangle.Top;
                sourceRectangle.Top = source.ClipRectangle.Top;
            }

            if (y < destination.ClipRectangle.Top)
            {
                sourceRectangle.Top += destination.ClipRectangle.Top - y;
                y = destination.ClipRectangle.Top;
            }

            int height = sourceRectangle.Bottom - sourceRectangle.Top;
            if (y + height > destination.ClipRectangle.Bottom)
            {
                height -= y + height - destination.ClipRectangle.Bottom;
            }

            if (width > 0 && height > 0)
            {
                int key = PixelFormats.Color2PixelInfo(colorKey, source.PixelFormatId, palette: null);
                SurfaceView sourceView = source.View((source.Pitch * sourceRectangle.Top) + (sourceRectangle.Left * 2));
                SurfaceView destinationView = destination.View(destination.Pitch * y);
                x += x;
                destinationView = destinationView.At(x);
                Blit.BlitColorKey16(sourceView, d: destinationView, w: width, h: height, key: key);
            }

            return GraphicsResult.Ok;
        }
        else
        {
            return GraphicsResult.PixelFormatNotSupported;
        }
    }

    public static LockedSurface CreateFrom(in LockedSurface source, in Rect region)
    {
        LockedSurface destination = source;
        _ = destination.ClipRectangle;
        _ = source.ClipRectangle.Intersect(other: region, result: out Rect clipRectangle);
        destination.ClipRectangle = clipRectangle;
        destination.DataIndex = source.DataIndex + (region.Top * source.Pitch) + ((source.BitCount >>> 3) * region.Left);
        Rect clipRectangle2 = destination.ClipRectangle;
        clipRectangle2.Left -= region.Left;
        destination.ClipRectangle = clipRectangle2;
        Rect clipRectangle3 = destination.ClipRectangle;
        clipRectangle3.Right -= region.Left;
        destination.ClipRectangle = clipRectangle3;
        Rect clipRectangle4 = destination.ClipRectangle;
        clipRectangle4.Top -= region.Top;
        destination.ClipRectangle = clipRectangle4;
        Rect clipRectangle5 = destination.ClipRectangle;
        clipRectangle5.Bottom -= region.Top;
        destination.ClipRectangle = clipRectangle5;
        return destination;
    }

    internal static void MinimizeTransparentRectangle(in LockedSurface lockedSurface, in Rect searchRectangle, int transparentColor, out Rect opaqueRectangle)
    {
        LockedSurface surfaceCopy = lockedSurface;
        Rect rectangle;
        int GetPixel(int pixelX, int pixelY)
        {
            return surfaceCopy.BitCount switch
            {
                8 => surfaceCopy.View().Byte(pixelX + (surfaceCopy.Pitch * pixelY)),
                16 => surfaceCopy.View().UInt16(pixelX + pixelX + (surfaceCopy.Pitch * pixelY)),
                24 => (int)surfaceCopy.View().Dword((pixelX * 3) + (surfaceCopy.Pitch * pixelY)) & 0xFF_FF_FF,// Four bytes at the last pixel of a row too, as GFXEUnit.GetPixelInfo.
                32 => (int)surfaceCopy.View().Dword((pixelX * 4) + (surfaceCopy.Pitch * pixelY)),
                _ => throw new NotSupportedException("PixelFormat is not supported"),
            };
        }

        rectangle = searchRectangle;
        bool found = false;
        int x;
        while (!found && rectangle.Top < rectangle.Bottom)
        {
            x = rectangle.Left;
            while (!found && x != rectangle.Right)
            {
                found = GetPixel(x, rectangle.Top) != transparentColor;
                x += 1;
            }

            if (!found)
            {
                rectangle.Top += 1;
            }
        }

        found = false;
        while (!found && rectangle.Bottom > rectangle.Top)
        {
            x = rectangle.Left;
            while (!found && x != rectangle.Right)
            {
                found = GetPixel(x, rectangle.Bottom - 1) != transparentColor;
                x += 1;
            }

            if (!found)
            {
                rectangle.Bottom -= 1;
            }
        }

        found = false;
        int y;
        while (!found && rectangle.Left < rectangle.Right)
        {
            y = rectangle.Top;
            while (!found && y != rectangle.Bottom)
            {
                found = GetPixel(rectangle.Left, y) != transparentColor;
                y += 1;
            }

            if (!found)
            {
                rectangle.Left += 1;
            }
        }

        found = false;
        while (!found && rectangle.Right > rectangle.Left)
        {
            y = rectangle.Top;
            while (!found && y != rectangle.Bottom)
            {
                found = GetPixel(rectangle.Right - 1, y) != transparentColor;
                y += 1;
            }

            if (!found)
            {
                rectangle.Right -= 1;
            }
        }

        opaqueRectangle = rectangle;
    }

    internal static GraphicsResult RemapSurfacePart(in LockedSurface source, int sourceX, int sourceY, int width, int height, in LockedSurface destination, int destinationX, int destinationY)
    {
        if (sourceX + width > source.Width)
        {
            width = source.Width - sourceX;
        }

        if (sourceY + height > source.Height)
        {
            height = source.Height - sourceY;
        }

        if (sourceX < 0)
        {
            destinationX -= sourceX;
            width += sourceX;
            sourceX = 0;
        }

        if (sourceY < 0)
        {
            destinationY -= sourceY;
            height += sourceY;
            sourceY = 0;
        }

        if (destinationX + width > destination.Width)
        {
            width = destination.Width - destinationX;
        }

        if (destinationY + height > destination.Height)
        {
            height = destination.Height - destinationY;
        }

        if (destinationX < 0)
        {
            sourceX -= destinationX;
            width += destinationX;
            destinationX = 0;
        }

        if (destinationY < 0)
        {
            sourceY -= destinationY;
            height += destinationY;
            destinationY = 0;
        }

        if (width > 0 && height > 0)
        {
            SurfaceView sourceView = source.View((source.Pitch * sourceY) + (((source.BitCount + 7) >>> 3) * sourceX));
            SurfaceView destinationView = destination.View((destination.Pitch * destinationY) + (((destination.BitCount + 7) >>> 3) * destinationX));
            switch (source.PixelFormatId)
            {
                case PixelFormat.Pal8:
                    // A surface with 8 bits for a pixel has a palette.
                    switch (destination.PixelFormatId)
                    {
                        case PixelFormat.Rgb565:
                            PixelRemap.RemapSurface08To565(sourceView, destination: destinationView, width, height, source.Palette!);
                            break;
                        case PixelFormat.Rgb555:
                            PixelRemap.RemapSurface08To555(sourceView, destination: destinationView, width, height, source.Palette!);
                            break;
                        case PixelFormat.Rgb24:
                            PixelRemap.RemapSurface08To24(sourceView, destination: destinationView, width, height, source.Palette!);
                            break;
                        case PixelFormat.Pal8:
                            Blit.BlitRectangle(sourceView, d: destinationView, w: width, h: height);
                            break;
                        case PixelFormat.None:
                        case PixelFormat.Argb1555:
                        case PixelFormat.Bgr24:
                        case PixelFormat.Rgb32:
                        case PixelFormat.Xrgb32:
                        default:
                            return GraphicsResult.NotSupported;
                    }

                    break;
                case PixelFormat.Rgb555:
                case PixelFormat.Argb1555:
                    switch (destination.PixelFormatId)
                    {
                        case PixelFormat.Rgb24:
                            PixelRemap.RemapSurface555To24(sourceView, destination: destinationView, width, height);
                            break;
                        case PixelFormat.Rgb32:
                            Blit.RemapSurface555To32(sourceView, d: destinationView, w: width, h: height);
                            break;
                        case PixelFormat.Rgb565:
                            Blit.RemapSurface555To565(sourceView, d: destinationView, w: width, h: height);
                            break;
                        case PixelFormat.Rgb555:
                            Blit.BlitRectangle(sourceView, d: destinationView, w: width * 2, h: height);
                            break;
                        case PixelFormat.None:
                        case PixelFormat.Pal8:
                        case PixelFormat.Argb1555:
                        case PixelFormat.Bgr24:
                        case PixelFormat.Xrgb32:
                        default:
                            return GraphicsResult.NotSupported;
                    }

                    break;
                case PixelFormat.Rgb565:
                    switch (destination.PixelFormatId)
                    {
                        case PixelFormat.Rgb24:
                            PixelRemap.RemapSurface565To24(sourceView, destination: destinationView, width, height);
                            break;
                        case PixelFormat.Rgb32:
                            Blit.RemapSurface565To32(sourceView, d: destinationView, w: width, h: height);
                            break;
                        case PixelFormat.Rgb555:
                            Blit.RemapSurface565To555(sourceView, d: destinationView, w: width, h: height);
                            break;
                        case PixelFormat.Rgb565:
                            Blit.BlitRectangle(sourceView, d: destinationView, w: width * 2, h: height);
                            break;
                        case PixelFormat.None:
                        case PixelFormat.Pal8:
                        case PixelFormat.Argb1555:
                        case PixelFormat.Bgr24:
                        case PixelFormat.Xrgb32:
                        default:
                            return GraphicsResult.NotSupported;
                    }

                    break;
                case PixelFormat.Rgb24:
                    switch (destination.PixelFormatId)
                    {
                        case PixelFormat.Rgb565:
                            PixelRemap.RemapSurface24To565(sourceView, destination: destinationView, width, height);
                            break;
                        case PixelFormat.Rgb555:
                            PixelRemap.RemapSurface24To555(sourceView, destination: destinationView, width, height);
                            break;
                        case PixelFormat.Rgb24:
                            Blit.BlitRectangle(sourceView, d: destinationView, w: width * 3, h: height);
                            break;
                        case PixelFormat.None:
                        case PixelFormat.Pal8:
                        case PixelFormat.Argb1555:
                        case PixelFormat.Bgr24:
                        case PixelFormat.Rgb32:
                        case PixelFormat.Xrgb32:
                        default:
                            return GraphicsResult.NotSupported;
                    }

                    break;
                case PixelFormat.Rgb32:
                    switch (destination.PixelFormatId)
                    {
                        case PixelFormat.Rgb565:
                            PixelRemap.RemapSurface32To555(sourceView, destination: destinationView, width, height);
                            break;
                        case PixelFormat.Rgb555:
                            PixelRemap.RemapSurface32To555(sourceView, destination: destinationView, width, height);
                            break;
                        case PixelFormat.Rgb32:
                            Blit.BlitRectangle(sourceView, d: destinationView, w: width * 4, h: height);
                            break;
                        case PixelFormat.None:
                        case PixelFormat.Pal8:
                        case PixelFormat.Argb1555:
                        case PixelFormat.Rgb24:
                        case PixelFormat.Bgr24:
                        case PixelFormat.Xrgb32:
                        default:
                            return GraphicsResult.NotSupported;
                    }

                    break;
                case PixelFormat.None:
                case PixelFormat.Bgr24:
                case PixelFormat.Xrgb32:
                default:
                    return GraphicsResult.NotSupported;
            }
        }

        return GraphicsResult.Ok;
    }

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override readonly bool Equals(object? obj)
        => throw new NotSupportedException("LockedSurface does not support value equality or identity hashing (issue 417).");

    public override readonly int GetHashCode()
        => throw new NotSupportedException("LockedSurface does not support identity hashing on the game thread (issue 417).");
}
