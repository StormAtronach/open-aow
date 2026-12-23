using System.Buffers.Binary;

namespace Aow.Game.Audio;

// The format of a WAVE sound: the fields of the RIFF "fmt " chunk that the decoder reads.
public readonly record struct WaveFormat(ushort FormatTag, ushort Channels, int SamplesPerSecond, ushort BlockAlign, ushort BitsPerSample)
{
    /// <summary>Reads the first 16 bytes of the format, which a WAVE file and an AVI film store alike.</summary>
    public static WaveFormat Read(ReadOnlySpan<byte> data) => new(
        FormatTag: BinaryPrimitives.ReadUInt16LittleEndian(data),
        Channels: BinaryPrimitives.ReadUInt16LittleEndian(data[2..]),
        SamplesPerSecond: BinaryPrimitives.ReadInt32LittleEndian(data[4..]),
        BlockAlign: BinaryPrimitives.ReadUInt16LittleEndian(data[12..]),
        BitsPerSample: BinaryPrimitives.ReadUInt16LittleEndian(data[14..]));
}
