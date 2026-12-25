using System.Buffers.Binary;
using System.Text;
using Aow.Formats.Original;

namespace Aow.Platform.Import;

/// <summary>
/// One header block of an Inno Setup installer, read from its start to its end. The block is a
/// length, then pieces of up to 4096 bytes with a checksum each. Together they are one LZMA stream.
/// </summary>
internal sealed class InnoSetupBlock
{
    private const int PieceLength = 4096;
    private const int MaximumStoredLength = 64 << 20;
    private const int MaximumLength = 256 << 20;

    private readonly byte[] _data;
    private readonly LzmaDecoder? _decoder;
    private int _position;

    public InnoSetupBlock(Stream installer)
    {
        Span<byte> header = stackalloc byte[9];
        installer.ReadExactly(header);
        uint storedLength = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        if (Crc32.Compute(header[4..]) != BinaryPrimitives.ReadUInt32LittleEndian(header) || storedLength > MaximumStoredLength)
        {
            throw new InvalidDataException("A header block of the installer is damaged.");
        }

        using MemoryStream data = new();
        byte[] piece = new byte[PieceLength];
        Span<byte> checksum = stackalloc byte[4];
        for (long remaining = storedLength; remaining > 0;)
        {
            installer.ReadExactly(checksum);
            int length = (int)Math.Min(remaining - checksum.Length, PieceLength);
            if (length <= 0)
            {
                throw new InvalidDataException("A header block of the installer has a wrong length.");
            }

            installer.ReadExactly(piece, offset: 0, count: length);
            if (Crc32.Compute(piece.AsSpan(0, length: length)) != BinaryPrimitives.ReadUInt32LittleEndian(checksum))
            {
                throw new InvalidDataException("A header block of the installer is damaged.");
            }

            data.Write(piece, offset: 0, count: length);
            remaining -= checksum.Length + length;
        }

        _data = data.ToArray();
        _decoder = header[8] != 0 ? new LzmaDecoder(_data, maximumLength: MaximumLength) : null;
    }

    public int Int32() => BinaryPrimitives.ReadInt32LittleEndian(Take(sizeof(int)));

    public long Int64() => BinaryPrimitives.ReadInt64LittleEndian(Take(sizeof(long)));

    public ushort UInt16() => BinaryPrimitives.ReadUInt16LittleEndian(Take(sizeof(ushort)));

    /// <summary>A number of entries that follow.</summary>
    public int Count() => Int32() is >= 0 and var count ? count : throw new InvalidDataException("The installer holds a negative count.");

    public string Text() => Encoding.Unicode.GetString(Take(Count()));

    public void Skip(int count) => _ = Take(count);

    public void SkipTexts(int count)
    {
        for (int i = 0; i < count; i++)
        {
            Skip(Count());
        }
    }

    private ReadOnlySpan<byte> Take(int count)
    {
        int end = _position > MaximumLength - count
            ? throw new InvalidDataException("A header block of the installer is too long.")
            : _position + count;
        ReadOnlySpan<byte> data = _decoder is { } decoder ? decoder.Decode(end) : _data;
        if (end > data.Length)
        {
            throw new InvalidDataException("A header block of the installer ends too early.");
        }

        ReadOnlySpan<byte> taken = data[_position..end];
        _position = end;
        return taken;
    }
}
