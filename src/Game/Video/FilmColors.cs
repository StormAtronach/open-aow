namespace Aow.Game.Video;

/// <summary>Turns a decoded picture into the 555 format of the back surface. The picture has one color
/// for four by four pixels, in the brightness and color difference values of digital television
/// (ITU-R BT.601), halved to seven bits.</summary>
internal static class FilmColors
{
    // Brightness times 1.164 plus the largest color difference stays inside these bounds.
    private const int Lowest = -320;
    private const int Highest = 640;

    private static readonly short[] s_brightness = CreateScaled(static value => 1.164 * ((value * 2) - 16));
    private static readonly short[] s_redOfRed = CreateScaled(static value => 1.596 * ((value * 2) - 128));
    private static readonly short[] s_greenOfRed = CreateScaled(static value => -0.813 * ((value * 2) - 128));
    private static readonly short[] s_greenOfBlue = CreateScaled(static value => -0.391 * ((value * 2) - 128));
    private static readonly short[] s_blueOfBlue = CreateScaled(static value => 2.018 * ((value * 2) - 128));

    // The upper five bits of a value that is first brought into 0 to 255. The game's own 24-bit pictures
    // lose their low bits the same way (PixelRemap).
    private static readonly byte[] s_fiveBits = CreateFiveBits();

    public static void ConvertRow(ReadOnlySpan<byte> luma, ReadOnlySpan<byte> blue, ReadOnlySpan<byte> red, Span<ushort> pixels)
    {
        ReadOnlySpan<short> brightness = s_brightness;
        ReadOnlySpan<byte> fiveBits = s_fiveBits;
        for (int x = 0; x < luma.Length; x += 4)
        {
            (int blueValue, int redValue) = (blue[x >> 2], red[x >> 2]);
            int redPart = s_redOfRed[redValue] - Lowest;
            int greenPart = s_greenOfRed[redValue] + s_greenOfBlue[blueValue] - Lowest;
            int bluePart = s_blueOfBlue[blueValue] - Lowest;
            ReadOnlySpan<byte> four = luma.Slice(x, length: 4);
            Span<ushort> target = pixels.Slice(x, length: 4);
            for (int i = 0; i < four.Length; i++)
            {
                int light = brightness[four[i]];
                target[i] = (ushort)((fiveBits[light + redPart] << 10) | (fiveBits[light + greenPart] << 5) | fiveBits[light + bluePart]);
            }
        }
    }

    private static short[] CreateScaled(Func<int, double> scale)
    {
        short[] values = new short[128];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = (short)Math.Round(scale(i));
        }

        return values;
    }

    private static byte[] CreateFiveBits()
    {
        byte[] values = new byte[Highest - Lowest];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = (byte)(Math.Clamp(i + Lowest, 0, 255) >> 3);
        }

        return values;
    }
}
