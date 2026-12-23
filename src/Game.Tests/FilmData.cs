using System.Buffers.Binary;
using System.Text;

namespace Aow.Game.Tests;

/// <summary>Films of 16 by 16 pixels for the video tests, written byte by byte: Indeo 3 frames and the
/// AVI file around them.</summary>
internal static class FilmData
{
    public const int Size = 16;

    // The two-bit codes of a tree whose only cell has no motion and holds deltas: 2, 3.
    private const byte StillCell = 0b1011_0000;

    /// <summary>A brightness plane without motion: 64 everywhere, and 66 in the first four columns.</summary>
    /// <remarks>The cell takes mode 0 and delta table 0. Its first line adds (2, 2) to both pixel pairs of
    /// the first block, the code 195 + 1 * 7 + 1. The block repeats that line three times (FD), and the other 15
    /// blocks repeat the line above them (FB).</remarks>
    public static byte[] StripedPlane { get; } = Plane([], StillCell, 0x00, 203, 0xFD, 0xFB, 15);

    /// <summary>A color plane without color: one block that repeats the 64 above the picture.</summary>
    public static byte[] GrayPlane { get; } = Plane([], StillCell, 0x00, 0xFB, 1);

    /// <summary>A color plane that copies the last picture.</summary>
    public static byte[] SamePlane { get; } = Plane([(0, 0)], 0b1110_0000, 0);

    /// <summary>A brightness plane that swaps the left and the right half of the last picture. The codes
    /// are a split into columns and twice a motion vector with a copy.</summary>
    public static byte[] SwappedPlane { get; } = Plane([(8, 0), (-8, 0)], 0b0111_1000, 0, 0b1110_0000, 1);

    /// <summary>A whole picture.</summary>
    public static byte[] KeyFrame { get; } = Frame(buffer: 0, luma: StripedPlane, blue: GrayPlane, red: GrayPlane);

    /// <summary>The picture of <see cref="KeyFrame"/> with its halves swapped.</summary>
    public static byte[] MotionFrame { get; } = Frame(buffer: 1, luma: SwappedPlane, blue: SamePlane, red: SamePlane);

    public static byte[] Plane((sbyte X, sbyte Y)[] vectors, params byte[] data)
    {
        List<byte> plane = [(byte)vectors.Length, 0, 0, 0];
        foreach ((sbyte x, sbyte y) in vectors)
        {
            plane.Add((byte)y);
            plane.Add((byte)x);
        }

        plane.AddRange(data);
        return [.. plane];
    }

    public static byte[] Frame(int buffer, byte[] luma, byte[] blue, byte[] red)
    {
        const int planes = 48;
        // The last plane starts 17 bytes before the end at the latest.
        byte[] picture = new byte[planes + luma.Length + blue.Length + red.Length + 17];
        BinaryPrimitives.WriteUInt16LittleEndian(picture, value: 32);
        BinaryPrimitives.WriteUInt16LittleEndian(picture.AsSpan(2), value: (ushort)(buffer << 9));
        BinaryPrimitives.WriteInt32LittleEndian(picture.AsSpan(4), value: picture.Length * 8);
        BinaryPrimitives.WriteUInt16LittleEndian(picture.AsSpan(12), value: Size);
        BinaryPrimitives.WriteUInt16LittleEndian(picture.AsSpan(14), value: Size);
        BinaryPrimitives.WriteInt32LittleEndian(picture.AsSpan(16), value: planes);
        BinaryPrimitives.WriteInt32LittleEndian(picture.AsSpan(20), value: planes + luma.Length + blue.Length);
        BinaryPrimitives.WriteInt32LittleEndian(picture.AsSpan(24), value: planes + luma.Length);
        luma.CopyTo(picture, index: planes);
        blue.CopyTo(picture, index: planes + luma.Length);
        red.CopyTo(picture, index: planes + luma.Length + blue.Length);

        byte[] frame = new byte[16 + picture.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(8), value: picture.Length ^ 0x4652_4D48);
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(12), value: picture.Length);
        picture.CopyTo(frame, index: 16);
        return frame;
    }

    /// <summary>An AVI film of ten frames a second with PCM sound of 8,000 samples a second, one channel
    /// and 16 bits. Each frame is followed by its part of the sound.</summary>
    public static byte[] Avi(IReadOnlyList<byte[]> frames, byte[] sound, bool hasIndex = true, bool countsFromFile = false)
    {
        byte[] videoHeader = new byte[56];
        "vidsIV32"u8.CopyTo(videoHeader);
        BinaryPrimitives.WriteInt32LittleEndian(videoHeader.AsSpan(20), value: 1);
        BinaryPrimitives.WriteInt32LittleEndian(videoHeader.AsSpan(24), value: 10);
        byte[] videoFormat = new byte[40];
        BinaryPrimitives.WriteInt32LittleEndian(videoFormat.AsSpan(4), value: Size);
        BinaryPrimitives.WriteInt32LittleEndian(videoFormat.AsSpan(8), value: Size);
        "IV32"u8.CopyTo(videoFormat.AsSpan(16));
        byte[] soundHeader = new byte[56];
        "auds"u8.CopyTo(soundHeader);
        byte[] soundFormat = [1, 0, 1, 0, 0x40, 0x1F, 0, 0, 0x80, 0x3E, 0, 0, 2, 0, 16, 0];
        byte[] headers = List("hdrl",
            Chunk("avih", data: new byte[56]),
            List("strl", Chunk("strh", data: videoHeader), Chunk("strf", data: videoFormat)),
            List("strl", Chunk("strh", data: soundHeader), Chunk("strf", data: soundFormat)));

        List<byte> parts = [];
        List<byte> index = [];
        // The RIFF header, the headers and the header of this list come before the first part.
        int firstPart = 12 + headers.Length + 12;
        void Add(string id, byte[] data, bool isKey)
        {
            int position = parts.Count + (countsFromFile ? firstPart : 4);
            index.AddRange([.. Encoding.ASCII.GetBytes(id), .. Number(isKey ? 0x10 : 0), .. Number(position), .. Number(data.Length)]);
            parts.AddRange(Chunk(id, data));
        }

        int soundLength = frames.Count == 0 ? 0 : sound.Length / frames.Count / 2 * 2;
        for (int i = 0; i < frames.Count; i++)
        {
            Add("00dc", data: frames[i], isKey: ReferenceEquals(frames[i], KeyFrame));
            Add("01wb", data: i == frames.Count - 1 ? sound[(i * soundLength)..] : sound.AsSpan(i * soundLength, length: soundLength).ToArray(), isKey: true);
        }

        byte[] body = [.. "AVI "u8, .. headers, .. List("movi", [.. parts]), .. hasIndex ? Chunk("idx1", data: [.. index]) : []];
        return Chunk("RIFF", data: body);
    }

    private static byte[] Number(int value)
    {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] List(string name, params byte[][] parts) => Chunk("LIST", data: [.. Encoding.ASCII.GetBytes(name), .. parts.SelectMany(static part => part)]);

    private static byte[] Chunk(string id, byte[] data) => [.. Encoding.ASCII.GetBytes(id), .. Number(data.Length), .. data, .. new byte[data.Length & 1]];
}
