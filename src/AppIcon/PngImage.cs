using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Aow.AppIcon;

/// <summary>
/// Reads an 8-bit non-interlaced RGBA PNG. The build writes the icon with that subset.
/// </summary>
internal static class PngImage
{
    private static readonly byte[] s_signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static readonly uint[] s_crcTable = BuildCrcTable();

    public readonly record struct Header(int Width, int Height);

    public static Header ReadHeader(ReadOnlySpan<byte> png)
    {
        (int width, int height, _, _) = Walk(png, readPixels: false);
        return new Header(width, height);
    }

    public static IconBitmap Decode(ReadOnlySpan<byte> png)
    {
        (int width, int height, byte[] raw, _) = Walk(png, readPixels: true);
        int rowBytes = checked(width * 4);
        byte[] pixels = new byte[checked(height * rowBytes)];
        byte[] current = new byte[rowBytes];
        byte[] previous = new byte[rowBytes];
        int cursor = 0;
        for (int y = 0; y < height; y++)
        {
            if (cursor >= raw.Length)
            {
                throw new InvalidDataException("The PNG image data ended early.");
            }

            byte filter = raw[cursor];
            cursor++;
            if (raw.Length - cursor < rowBytes)
            {
                throw new InvalidDataException("The PNG image data ended early.");
            }

            Reconstruct(filter, scan: raw.AsSpan(cursor, length: rowBytes), previous, current);
            cursor += rowBytes;
            current.AsSpan().CopyTo(pixels.AsSpan(y * rowBytes));
            (previous, current) = (current, previous);
        }

        return cursor == raw.Length
            ? IconBitmap.Create(width, height, rgba: pixels)
            : throw new InvalidDataException("The PNG image data has bytes past the last row.");
    }

    private static (int Width, int Height, byte[] Raw, bool SawEnd) Walk(ReadOnlySpan<byte> png, bool readPixels)
    {
        if (!png.StartsWith(s_signature))
        {
            throw new InvalidDataException("The file is not a PNG.");
        }

        int offset = s_signature.Length;
        int width = 0;
        int height = 0;
        bool sawHeader = false;
        bool sawEnd = false;
        using MemoryStream imageData = new();
        while (offset < png.Length)
        {
            if (sawEnd)
            {
                throw new InvalidDataException("The PNG continues after IEND.");
            }

            if (png.Length - offset < 12)
            {
                throw new InvalidDataException("A PNG chunk header is truncated.");
            }

            int chunkLength = BinaryPrimitives.ReadInt32BigEndian(png.Slice(offset, length: 4));
            if (chunkLength < 0 || png.Length - offset - 12 < chunkLength)
            {
                throw new InvalidDataException("A PNG chunk extends past the file.");
            }

            ReadOnlySpan<byte> type = png.Slice(offset + 4, length: 4);
            ReadOnlySpan<byte> data = png.Slice(offset + 8, length: chunkLength);
            uint stored = BinaryPrimitives.ReadUInt32BigEndian(png.Slice(offset + 8 + chunkLength, length: 4));
            if (stored != Crc(type, data))
            {
                throw new InvalidDataException($"The PNG chunk {Encoding.ASCII.GetString(type)} has a bad checksum.");
            }

            string name = Encoding.ASCII.GetString(type);
            if (!sawHeader)
            {
                if (name != "IHDR")
                {
                    throw new InvalidDataException("The first PNG chunk is not IHDR.");
                }

                (width, height) = ReadIhdr(data);
                sawHeader = true;
            }
            else if (name == "IDAT")
            {
                if (readPixels)
                {
                    imageData.Write(data);
                }
            }
            else if (name == "IEND")
            {
                if (data.Length != 0)
                {
                    throw new InvalidDataException("The PNG IEND chunk is not empty.");
                }

                sawEnd = true;
            }
            else if ((name[0] & 0b0010_0000) == 0)
            {
                throw new InvalidDataException($"The PNG chunk {name} is not part of an RGBA icon.");
            }

            offset += 12 + chunkLength;
        }

        if (!sawHeader || !sawEnd || (readPixels && imageData.Length == 0))
        {
            throw new InvalidDataException("The PNG is missing IHDR, IDAT or IEND.");
        }

        if (!readPixels)
        {
            return (width, height, [], true);
        }

        int expected = checked(height * ((width * 4) + 1));
        byte[] raw = new byte[expected];
        using MemoryStream compressed = new(imageData.ToArray(), writable: false);
        using ZLibStream zlib = new(compressed, mode: CompressionMode.Decompress);
        int read = 0;
        while (read < expected)
        {
            int count = zlib.Read(raw, offset: read, count: expected - read);
            if (count == 0)
            {
                throw new InvalidDataException("The PNG image data ended early.");
            }

            read += count;
        }

        return zlib.ReadByte() < 0
            ? (width, height, raw, true)
            : throw new InvalidDataException("The PNG image data has bytes past the last row.");
    }

    private static (int Width, int Height) ReadIhdr(ReadOnlySpan<byte> data)
    {
        if (data.Length != 13)
        {
            throw new InvalidDataException("The PNG IHDR chunk has the wrong length.");
        }

        int width = BinaryPrimitives.ReadInt32BigEndian(data);
        int height = BinaryPrimitives.ReadInt32BigEndian(data.Slice(4, length: 4));
        byte bitDepth = data[8];
        byte colorType = data[9];
        byte compression = data[10];
        byte filter = data[11];
        byte interlace = data[12];
        bool supported = width is >= 1 and <= 4_096
            && height is >= 1 and <= 4_096
            && bitDepth == 8
            && colorType == 6
            && compression == 0
            && filter == 0
            && interlace == 0;
        return supported
            ? (width, height)
            : throw new InvalidDataException("The PNG is not 8-bit non-interlaced RGBA within the icon limit.");
    }

    private static void Reconstruct(byte filter, ReadOnlySpan<byte> scan, ReadOnlySpan<byte> previous, Span<byte> current)
    {
        const int bytesPerPixel = 4;
        for (int i = 0; i < scan.Length; i++)
        {
            int left = i >= bytesPerPixel ? current[i - bytesPerPixel] : 0;
            int up = previous[i];
            int upLeft = i >= bytesPerPixel ? previous[i - bytesPerPixel] : 0;
            int predictor = filter switch
            {
                0 => 0,
                1 => left,
                2 => up,
                3 => (left + up) / 2,
                4 => Paeth(left, up, upLeft),
                _ => throw new InvalidDataException($"The PNG filter {filter} is unknown."),
            };
            current[i] = (byte)((scan[i] + predictor) & 0xFF);
        }
    }

    private static int Paeth(int left, int up, int upLeft)
    {
        int estimate = left + up - upLeft;
        int distanceLeft = Math.Abs(estimate - left);
        int distanceUp = Math.Abs(estimate - up);
        int distanceUpLeft = Math.Abs(estimate - upLeft);
        return distanceLeft <= distanceUp && distanceLeft <= distanceUpLeft
            ? left
            : distanceUp <= distanceUpLeft ? up : upLeft;
    }

    private static uint Crc(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFF_FFFF;
        crc = Advance(crc, data: type);
        crc = Advance(crc, data);
        return crc ^ 0xFFFF_FFFF;
    }

    private static uint Advance(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (byte value in data)
        {
            crc = s_crcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        return crc;
    }

    private static uint[] BuildCrcTable()
    {
        uint[] table = new uint[256];
        for (uint index = 0; index < table.Length; index++)
        {
            uint crc = index;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 0b0001) != 0 ? 0xEDB8_8320 ^ (crc >> 1) : crc >> 1;
            }

            table[index] = crc;
        }

        return table;
    }
}
