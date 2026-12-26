
using System.Runtime.InteropServices;
using Aow.Graphics;

namespace Aow.Game.Draw;

internal static class PixelRemap
{
    internal static void RemapSurface24To565(SurfaceView source, SurfaceView destination, int width, int height)
    {
        for (int y = 0; y <= height - 1; y++)
        {
            Span<byte> sourceRow = source.Row(y, count: width * 3);
            Span<ushort> destinationRow = PixelFormats.Words(destination.Row(y, count: width * 2));
            for (int x = 0; x <= width - 1; x++)
            {
                int sourceOffset = x * 3;
                destinationRow[x] = (ushort)(((sourceRow[sourceOffset + 2] & 0b1111_1000) << 8) + ((sourceRow[sourceOffset + 1] & 0b1111_1100) << 3) + (sourceRow[sourceOffset] >> 3));
            }
        }
    }

    internal static void RemapSurface24To555(SurfaceView source, SurfaceView destination, int width, int height)
    {
        for (int y = 0; y <= height - 1; y++)
        {
            Span<byte> sourceRow = source.Row(y, count: width * 3);
            Span<ushort> destinationRow = PixelFormats.Words(destination.Row(y, count: width * 2));
            for (int x = 0; x <= width - 1; x++)
            {
                int sourceOffset = x * 3;
                destinationRow[x] = (ushort)(((sourceRow[sourceOffset + 2] & 0b1111_1000) << 7) + ((sourceRow[sourceOffset + 1] & 0b1111_1000) << 2) + (sourceRow[sourceOffset] >> 3));
            }
        }
    }

    internal static void RemapSurface555To24(SurfaceView source, SurfaceView destination, int width, int height)
    {
        for (int y = 0; y <= height - 1; y++)
        {
            Span<ushort> sourceRow = PixelFormats.Words(source.Row(y, count: width * 2));
            Span<byte> destinationRow = destination.Row(y, count: width * 3);
            for (int x = 0; x <= width - 1; x++)
            {
                int destinationOffset = x * 3;
                destinationRow[destinationOffset + 2] = (byte)((sourceRow[x] & 0b0111_1100_0000_0000) >> 7);
                destinationRow[destinationOffset + 1] = (byte)((sourceRow[x] & 0b0011_1110_0000) >> 2);
                destinationRow[destinationOffset] = (byte)((sourceRow[x] & 0b0001_1111) << 3);
            }
        }
    }

    internal static void RemapSurface565To24(SurfaceView source, SurfaceView destination, int width, int height)
    {
        for (int y = 0; y <= height - 1; y++)
        {
            Span<ushort> sourceRow = PixelFormats.Words(source.Row(y, count: width * 2));
            Span<byte> destinationRow = destination.Row(y, count: width * 3);
            for (int x = 0; x <= width - 1; x++)
            {
                int destinationOffset = x * 3;
                destinationRow[destinationOffset + 2] = (byte)((sourceRow[x] & 0b1111_1000_0000_0000) >> 8);
                destinationRow[destinationOffset + 1] = (byte)((sourceRow[x] & 0b0111_1110_0000) >> 3);
                destinationRow[destinationOffset] = (byte)((sourceRow[x] & 0b0001_1111) << 3);
            }
        }
    }

    internal static void RemapSurface32To565(SurfaceView source, SurfaceView destination, int width, int height) => RemapSurface32To555(source, destination, width, height);

    internal static void RemapSurface32To555(SurfaceView source, SurfaceView destination, int width, int height)
    {
        for (int y = 0; y <= height - 1; y++)
        {
            Span<byte> sourceRow = source.Row(y, count: width * 4);
            Span<ushort> destinationRow = PixelFormats.Words(destination.Row(y, count: width * 2));
            for (int x = 0; x <= width - 1; x++)
            {
                int sourceOffset = x * 4;
                destinationRow[x] = (ushort)(((sourceRow[sourceOffset + 1] & 0b1111_1000) << 7) + ((sourceRow[sourceOffset + 2] & 0b1111_1000) << 2) + (sourceRow[sourceOffset + 3] >> 3));
            }
        }
    }

    internal static void RemapSurface08To24(SurfaceView source, SurfaceView destination, int width, int height, Palette palette)
    {
        for (int y = 0; y <= height - 1; y++)
        {
            Span<byte> sourceRow = source.Row(y, count: width);
            Span<byte> destinationRow = destination.Row(y, count: width * 3);
            for (int x = 0; x <= width - 1; x++)
            {
                Palette.Entry entry = palette[sourceRow[x]];
                int destinationOffset = x * 3;
                destinationRow[destinationOffset + 2] = entry.Red;
                destinationRow[destinationOffset + 1] = entry.Green;
                destinationRow[destinationOffset] = entry.Blue;
            }
        }
    }

    internal static int RemapPixelInfo(int pixelInfo, PixelFormat sourcePixelFormatId, Palette? sourcePalette, PixelFormat destinationPixelFormatId, Palette? destinationPalette)
    {
        byte red;
        byte green;
        byte blue;
        int alpha;
        switch (sourcePixelFormatId)
        {
            case PixelFormat.Pal8:
                if (sourcePalette is not null)
                {
                    (red, green, blue) = (sourcePalette[pixelInfo].Red, sourcePalette[pixelInfo].Green, sourcePalette[pixelInfo].Blue);
                    alpha = 0;
                }
                else
                {
                    throw new InvalidOperationException("Source Palette needed (GFXE)");
                }

                break;
            case PixelFormat.Rgb565:
                red = (byte)((pixelInfo >>> 8) & 0b1111_1000);
                green = (byte)((pixelInfo >>> 3) & 0b1111_1100);
                blue = (byte)((pixelInfo << 3) & 0b1111_1000);
                alpha = 0;
                break;
            case PixelFormat.Rgb555:
                red = (byte)((pixelInfo >>> 7) & 0b1111_1000);
                green = (byte)((pixelInfo >>> 2) & 0b1111_1000);
                blue = (byte)((pixelInfo << 3) & 0b1111_1000);
                alpha = 0;
                break;
            case PixelFormat.Argb1555:
                red = (byte)((pixelInfo >>> 7) & 0b1111_1000);
                green = (byte)((pixelInfo >>> 2) & 0b1111_1000);
                blue = (byte)((pixelInfo << 3) & 0b1111_1000);
                alpha = (pixelInfo >>> 8) & 1;
                break;
            case PixelFormat.Rgb24:
                red = (byte)((pixelInfo >>> 16) & 0xFF);
                green = (byte)((pixelInfo >>> 8) & 0xFF);
                blue = (byte)(pixelInfo & 0xFF);
                alpha = 0;
                break;
            case PixelFormat.Bgr24:
                red = (byte)(pixelInfo & 0xFF);
                green = (byte)((pixelInfo >>> 8) & 0xFF);
                blue = (byte)((pixelInfo >>> 16) & 0xFF);
                alpha = 0;
                break;
            case PixelFormat.Rgb32:
                alpha = (pixelInfo >>> 24) & 0xFF;
                red = (byte)((pixelInfo >>> 16) & 0xFF);
                green = (byte)((pixelInfo >>> 8) & 0xFF);
                blue = (byte)(pixelInfo & 0xFF);
                break;
            case PixelFormat.None:
            case PixelFormat.Xrgb32:
            default:
                throw new NotSupportedException("Source PixelFormat not supported");
        }

        return destinationPixelFormatId switch
        {
            PixelFormat.Pal8 => destinationPalette is not null
                                ? destinationPalette.GetNearestColor(Color.FromPacked(red + (green << 8) + (blue << 16)))
                                : throw new InvalidOperationException("Destination Palette needed"),
            PixelFormat.Rgb565 => ((red & 0b1111_1000) << 8) + ((green & 0b1111_1100) << 3) + ((blue & 0b1111_1000) >>> 3),
            PixelFormat.Rgb555 => ((red & 0b1111_1000) << 7) + ((green & 0b1111_1000) << 2) + ((blue & 0b1111_1000) >>> 3),
            PixelFormat.Argb1555 => ((alpha & 0b1000_0000) << 8) + ((red & 0b1111_1000) << 7) + ((green & 0b1111_1000) << 2) + ((blue & 0b1111_1000) >>> 3),
            PixelFormat.Rgb24 => (red << 16) + (green << 8) + blue,
            PixelFormat.Bgr24 => red + (green << 8) + (blue << 16),
            PixelFormat.Rgb32 => (alpha << 24) + (red << 16) + (green << 8) + blue,
            PixelFormat.None => throw new NotSupportedException("Destination PixelFormat not supported"),
            PixelFormat.Xrgb32 => throw new NotSupportedException("Destination PixelFormat not supported"),
            _ => throw new NotSupportedException("Destination PixelFormat not supported"),
        };
    }

    internal static void RemapSurface08To555(SurfaceView source, SurfaceView destination, int width, int height, Palette palette)
            => RemapIndexedSurface(source, destination, width, height, palette, isRgb565: false);

    internal static void RemapSurface08To565(SurfaceView source, SurfaceView destination, int width, int height, Palette palette)
            => RemapIndexedSurface(source, destination, width, height, palette, isRgb565: true);

    internal static void RemapIndexedSurface(SurfaceView source, SurfaceView destination, int width, int height, Palette palette, bool isRgb565)
    {
        for (int y = 0; y < height; y++)
        {
            Span<byte> sourceRow = source.Row(y, count: width);
            Span<ushort> destinationRow = MemoryMarshal.Cast<byte, ushort>(destination.Row(y, count: width * 2));
            for (int x = 0; x < width; x++)
            {
                Palette.Entry entry = palette[sourceRow[x]];
                destinationRow[x] = (ushort)(isRgb565
                    ? ((entry.Red & 0b1111_1000) << 8) + ((entry.Green & 0b1111_1100) << 3) + (entry.Blue >> 3)
                    : ((entry.Red & 0b1111_1000) << 7) + ((entry.Green & 0b1111_1000) << 2) + (entry.Blue >> 3));
            }
        }
    }
}
