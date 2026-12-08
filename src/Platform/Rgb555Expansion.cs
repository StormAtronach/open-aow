using System.Numerics;
using System.Runtime.InteropServices;

namespace Aow.Platform;

/// <summary>
/// Expands RGB555 pixels to XRGB8888 exactly as <c>SDL_ConvertPixels</c> does. Each 5-bit
/// channel becomes 8 bits by copying its top 3 bits into the low bits, and the X byte is 0. On
/// Windows with the Direct3D renderer the presenter writes that result straight into an XRGB8888
/// streaming texture, and SDL converts nothing more per frame. The conversion SDL did for an
/// XRGB1555 texture took a quarter of the game's CPU time on that renderer.
/// </summary>
public static class Rgb555Expansion
{
    private const uint ChannelMask = 0b1_1111;
    private const int RedShift = 10;
    private const int GreenShift = 5;

    /// <summary>Expands one row. <paramref name="destination"/> holds at least as many pixels as <paramref name="source"/>.</summary>
    public static void ExpandRow(ReadOnlySpan<ushort> source, Span<uint> destination)
    {
        if (destination.Length < source.Length)
        {
            throw new ArgumentException("The destination row is shorter than the source row.", paramName: nameof(destination));
        }

        destination = destination[..source.Length];
        int expandedCount = 0;
        if (Vector.IsHardwareAccelerated)
        {
            ReadOnlySpan<Vector<ushort>> sourceVectors = MemoryMarshal.Cast<ushort, Vector<ushort>>(source);
            Span<Vector<uint>> destinationVectors = MemoryMarshal.Cast<uint, Vector<uint>>(destination);
            for (int i = 0; i < sourceVectors.Length; i++)
            {
                Vector.Widen(sourceVectors[i], out Vector<uint> lowerPixels, out Vector<uint> upperPixels);
                destinationVectors[2 * i] = Expand(lowerPixels);
                destinationVectors[(2 * i) + 1] = Expand(upperPixels);
            }

            expandedCount = sourceVectors.Length * Vector<ushort>.Count;
        }

        for (int i = expandedCount; i < source.Length; i++)
        {
            destination[i] = Expand(source[i]);
        }
    }

    /// <summary>
    /// Expands each 555 row into an XRGB8888 buffer. <paramref name="destinationPitch"/> is the
    /// byte stride of a destination row, and bytes past the row stay untouched. The destination
    /// pitch is a multiple of 4 and at least <paramref name="width"/> times 4.
    /// </summary>
    internal static unsafe void ExpandFrame(byte[]? source, int sourceIndex, int sourcePitch, int width, int height, byte* destinationPixels, int destinationPitch)
    {
        int rowBytes = checked(width * 2);
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> sourceBytes = source.AsSpan(checked(sourceIndex + (y * sourcePitch)), length: rowBytes);
            Span<uint> destinationRow = new(destinationPixels + ((nint)y * destinationPitch), length: width);
            ExpandRow(MemoryMarshal.Cast<byte, ushort>(sourceBytes), destination: destinationRow);
        }
    }

    private static uint Expand(ushort pixel)
    {
        uint red = ExpandChannel((uint)(pixel >> RedShift) & ChannelMask);
        uint green = ExpandChannel((uint)(pixel >> GreenShift) & ChannelMask);
        uint blue = ExpandChannel(pixel & ChannelMask);
        return (red << 16) | (green << 8) | blue;
    }

    private static uint ExpandChannel(uint channel) => (channel << 3) | (channel >> 2);

    private static Vector<uint> Expand(Vector<uint> pixels)
    {
        Vector<uint> mask = new(ChannelMask);
        Vector<uint> red = ExpandChannel((pixels >>> RedShift) & mask);
        Vector<uint> green = ExpandChannel((pixels >>> GreenShift) & mask);
        Vector<uint> blue = ExpandChannel(pixels & mask);
        return (red << 16) | (green << 8) | blue;
    }

    private static Vector<uint> ExpandChannel(Vector<uint> channel) => (channel << 3) | (channel >>> 2);
}
