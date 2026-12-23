#nullable disable warnings

using System.Runtime.InteropServices;
using Aow.Graphics;
using Aow.Rtl;
using static Aow.Rtl.RtlHost;

namespace Aow.Game.Draw;

public static class PixelFormats
{
    internal static int ElapsedMilliseconds => (int)Clock.TickCount;

    internal static int ElapsedMicroseconds => (int)Clock.TickCount * 1_000;

    internal static Span<ushort> Words(Span<byte> row) => MemoryMarshal.Cast<byte, ushort>(row);

    internal static IReadOnlyList<(int Width, int Height)> IntegerScaleSizes(int desktopWidth, int desktopHeight)
    {
        List<(int Width, int Height)> sizes = [];
        for (int scale = 8; scale >= 1; scale--)
        {
            (int, int) size = (desktopWidth / scale, desktopHeight / scale);
            if (size.Item1 >= 640 && size.Item2 >= 480 && !sizes.Contains(size))
            {
                sizes.Add(size);
            }
        }
        return sizes;
    }

    internal static int Color2PixelInfo(Color color, PixelFormat pixelFormatId, Palette? palette)
    {
        int red = color.R, green = color.G, blue = color.B;
        return pixelFormatId switch
        {
            PixelFormat.Pal8 => palette is null ? throw new InvalidOperationException("Palette required") : palette.GetNearestColor(color),
            PixelFormat.Rgb555 or PixelFormat.Argb1555 => ((red & 0b1111_1000) << 7) + ((green & 0b1111_1000) << 2) + (blue >> 3),
            PixelFormat.Rgb565 => ((red & 0b1111_1000) << 8) + ((green & 0b1111_1100) << 3) + (blue >> 3),
            PixelFormat.Rgb24 or PixelFormat.Rgb32 or PixelFormat.Xrgb32 => (red << 16) + (green << 8) + blue,
            PixelFormat.Bgr24 => color.ToPacked(),
            PixelFormat.None => throw new NotSupportedException("Pixel format"),
            _ => throw new NotSupportedException("Pixel format")
        };
    }

    public static GraphicsResult ColorFillSurfaceDescription(Rect rectangle, Color color, in LockedSurface lockedSurface)
    {
        if (lockedSurface.PixelFormatId is not PixelFormat.Rgb555 and not PixelFormat.Argb1555 and not PixelFormat.Rgb565)
        {
            return GraphicsResult.NotSupported;
        }

        int left = Math.Max(rectangle.Left, lockedSurface.ClipRectangle.Left), right = Math.Min(rectangle.Right, lockedSurface.ClipRectangle.Right);
        int top = Math.Max(rectangle.Top, lockedSurface.ClipRectangle.Top), bottom = Math.Min(rectangle.Bottom, lockedSurface.ClipRectangle.Bottom);
        if (left >= right || top >= bottom)
        {
            return GraphicsResult.Ok;
        }

        int pixel = Color2PixelInfo(color, lockedSurface.PixelFormatId, palette: null);
        for (int y = top; y < bottom; y++)
        {
            Blit.FillWord(lockedSurface.Data.AsSpan(lockedSurface.DataIndex + (y * lockedSurface.Pitch) + (left * 2)), count: right - left, value: pixel);
        }

        return GraphicsResult.Ok;
    }
}
