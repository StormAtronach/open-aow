using Aow.Game.Video;

namespace Aow.Game.Tests;

/// <summary>The Indeo 3 decoder over small frames made by hand (issue 49).</summary>
public sealed class Indeo3DecoderTests
{
    [Fact]
    public void AStillFrameAddsItsDeltasToTheLineAbove()
    {
        Indeo3Decoder decoder = new(FilmData.Size, FilmData.Size);
        Assert.True(decoder.Decode(FilmData.KeyFrame));
        for (int y = 0; y < FilmData.Size; y++)
        {
            AssertRow(decoder.LumaRow(y), (66, 4), (64, 12));
        }

        for (int y = 0; y < FilmData.Size / 4; y++)
        {
            AssertRow(decoder.BlueRow(y), (64, 4));
            AssertRow(decoder.RedRow(y), (64, 4));
        }
    }

    [Fact]
    public void AMotionFrameCopiesFromTheLastPicture()
    {
        Indeo3Decoder decoder = new(FilmData.Size, FilmData.Size);
        Assert.True(decoder.Decode(FilmData.KeyFrame));
        Assert.True(decoder.Decode(FilmData.MotionFrame));
        for (int y = 0; y < FilmData.Size; y++)
        {
            AssertRow(decoder.LumaRow(y), (64, 8), (66, 4), (64, 4));
        }
    }

    // A cell of four by four blocks with one coded line pair in its first block. The delta is the second one of
    // table 0, which adds 2 to every pixel. The rest of the cell repeats its reference.
    [Theory]
    // Every line pair is one coded line and the average with the line above. The first line of a picture copies it.
    [InlineData(0x30, false, new[] { 66, 66, 66, 66, 66, 66, 66, 66 })]
    // The table pair of byte 0 names table 0 for both lines, so mode 4 gives the same picture.
    [InlineData(0x40, false, new[] { 66, 66, 66, 66, 66, 66, 66, 66 })]
    // Eight pixels are one block.
    [InlineData(0xA0, false, new[] { 66, 66, 66, 66, 66, 66, 66, 66 })]
    // With motion the deltas go to two lines of the copied picture, and the other lines keep it.
    [InlineData(0xA0, true, new[] { 68, 68, 66, 66, 66, 66, 66, 66 })]
    [InlineData(0xB0, true, new[] { 68, 68, 66, 66, 66, 66, 66, 66 })]
    // One line changes, and the block repeats the reference below it.
    [InlineData(0x00, true, new[] { 68, 66, 66, 66, 66, 66, 66, 66 })]
    public void EachCellModeDrawsItsLines(byte descriptor, bool hasMotion, int[] firstColumn)
    {
        Indeo3Decoder decoder = new(FilmData.Size, FilmData.Size);
        Assert.True(decoder.Decode(FilmData.KeyFrame));
        // The blocks after the first one: 4 wide by 4 high, 4 by 8, or 8 by 8 pixels.
        byte otherBlocks = descriptor switch { 0x00 => 15, 0xA0 => 3, _ => 7 };
        byte[] cell = [descriptor, 203, 0xFD, 0xFB, otherBlocks];
        byte[] luma = hasMotion
            ? FilmData.Plane([(0, 0)], data: [0b1111_0000, 0, .. cell])
            : FilmData.Plane([], data: [0b1011_0000, .. cell]);
        Assert.True(decoder.Decode(FilmData.Frame(buffer: 1, luma, blue: FilmData.SamePlane, red: FilmData.SamePlane)));
        int[] column = new int[firstColumn.Length];
        for (int y = 0; y < column.Length; y++)
        {
            column[y] = decoder.LumaRow(y)[0];
        }

        Assert.Equal(firstColumn, column);
    }

    [Fact]
    public void AFrameWithoutAPictureKeepsTheLastOne()
    {
        Indeo3Decoder decoder = new(FilmData.Size, FilmData.Size);
        Assert.True(decoder.Decode(FilmData.KeyFrame));
        byte[] empty = [.. FilmData.KeyFrame];
        // The length in bits that stands for no picture.
        empty[16 + 4] = 128;
        empty[16 + 5] = 0;
        Assert.False(decoder.Decode(empty));
        AssertRow(decoder.LumaRow(0), (66, 4), (64, 12));
    }

    [Fact]
    public void ATruncatedFrameIsRefused()
    {
        foreach (byte[] frame in new[] { FilmData.KeyFrame, FilmData.MotionFrame })
        {
            Indeo3Decoder decoder = new(FilmData.Size, FilmData.Size);
            // The last 17 bytes only fill the frame up to its smallest length.
            for (int length = 0; length <= frame.Length - 17; length++)
            {
                _ = Assert.Throws<InvalidDataException>(() => decoder.Decode(frame.AsSpan(0, length)));
            }
        }
    }

    [Fact]
    public void ADamagedFrameNeverReadsOutsideItsData()
    {
        Random random = new(49);
        Indeo3Decoder decoder = new(FilmData.Size, FilmData.Size);
        int refusedCount = 0;
        for (int i = 0; i < 20_000; i++)
        {
            byte[] frame = [.. (i & 1) == 0 ? FilmData.KeyFrame : FilmData.MotionFrame];
            for (int change = random.Next(1, 6); change > 0; change--)
            {
                // The bytes before belong to the header with the checksum, which refuses most changes.
                frame[random.Next(24, frame.Length)] = (byte)random.Next(256);
            }

            try
            {
                _ = decoder.Decode(frame);
            }
            catch (InvalidDataException)
            {
                refusedCount++;
            }
        }

        Assert.InRange(refusedCount, low: 1_000, high: 19_999);
    }

    [Theory]
    [InlineData(0, 16)]
    [InlineData(18, 16)]
    [InlineData(644, 480)]
    [InlineData(640, 484)]
    public void APictureSizeOutsideTheFormatIsRefused(int width, int height)
        => Assert.Throws<InvalidDataException>(() => new Indeo3Decoder(width, height));

    private static void AssertRow(ReadOnlySpan<byte> row, params (byte Value, int Count)[] parts)
        => Assert.Equal([.. parts.SelectMany(static part => Enumerable.Repeat(part.Value, part.Count))], row.ToArray());
}
