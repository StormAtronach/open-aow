#nullable disable warnings
using Aow.Rtl;

namespace Aow.Game.Draw;

internal static class MemorySurfaces
{
    public static LockedSurface Describe(int width, int height, int pitch, PixelFormat format, byte[]? bits, Palette? palette = null)
    {
        LockedSurface lockedSurface = new()
        {
            Width = width,
            Height = height,
            BitCount = format.BitCount(),
            Pitch = pitch,
            PixelFormatId = format,
            Data = bits,
            Palette = palette,
            ClipRectangle = new Rect(0, 0, width, height)
        };
        _ = lockedSurface.RMask;
        _ = lockedSurface.GMask;
        _ = lockedSurface.BMask;
        _ = lockedSurface.AMask;
        (_, int rMask, int gMask, int bMask, int aMask) = PixelFormatIdToMask(format);
        lockedSurface.RMask = rMask;
        lockedSurface.GMask = gMask;
        lockedSurface.BMask = bMask;
        lockedSurface.AMask = aMask;
        return lockedSurface;
    }

    public static (int Pitch, byte[] Bits) Allocate(int width, int height, PixelFormat format, int alignment)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        int pitch = checked((checked(width * ((format.BitCount() + 7) / 8)) + alignment - 1) & -alignment);
        return (pitch, new byte[checked(pitch * height)]);
    }

    // ReallocMem of a pixel buffer: byteCount 0 frees it, otherwise the new array keeps the bytes the
    // two sizes share.
    public static byte[]? Reallocate(byte[]? memory, int byteCount)
    {
        if (byteCount == 0)
        {
            return null;
        }

        byte[] result = new byte[byteCount];
        memory?.AsSpan(0, length: Math.Min(memory.Length, byteCount)).CopyTo(result);

        return result;
    }

    private static (int BitCount, int RMask, int GMask, int BMask, int AMask) PixelFormatIdToMask(PixelFormat pixelFormatId)
    {
        Span<byte> order = stackalloc byte[4];
        Span<int> masks = stackalloc int[4];
        int formatBits = (int)pixelFormatId;
        int bitCount = pixelFormatId.BitCount();
        int position = 0;
        order[(formatBits >>> 8) & 0b0011] = 0;
        order[(formatBits >>> 10) & 0b0011] = 1;
        order[(formatBits >>> 12) & 0b0011] = 2;
        order[(formatBits >>> 14) & 0b0011] = 3;
        for (int i = 0; i <= 3; i++)
        {
            int channelBitCount = (formatBits >>> ((order[i] * 4) + 16)) & 0xF;
            int remainingBitCount = channelBitCount;
            int channelMask = 0;
            while (remainingBitCount != 0)
            {
                channelMask = (channelMask * 2) + 1;
                remainingBitCount--;
            }

            channelMask <<= position;
            position += channelBitCount;
            masks[order[i]] = channelMask;
        }

        int aMask = masks[0];
        int bMask = masks[1];
        int gMask = masks[2];
        int rMask = masks[3];
        return (bitCount, rMask, gMask, bMask, aMask);
    }
}
