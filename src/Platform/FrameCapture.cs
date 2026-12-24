using System.Buffers.Binary;
using Aow.Game.Draw;

namespace Aow.Platform;

/// <summary>iOS prototype: writes a 555 back surface as a 24-bit bottom-up BMP.</summary>
internal static class FrameCapture
{
    public static void WriteBitmap(string path, in LockedSurface surface)
    {
        int width = surface.Width;
        int height = surface.Height;
        byte[] data = surface.Data ?? throw new ArgumentException("The surface has no pixels.", paramName: nameof(surface));
        int rowLength = ((width * 3) + 3) & ~3;
        int imageLength = checked(rowLength * height);
        byte[] bytes = new byte[54 + imageLength];
        Span<byte> header = bytes.AsSpan(0, length: 54);
        header[0] = (byte)'B';
        header[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(header[2..], value: bytes.Length);
        BinaryPrimitives.WriteInt32LittleEndian(header[10..], value: 54);
        BinaryPrimitives.WriteInt32LittleEndian(header[14..], value: 40);
        BinaryPrimitives.WriteInt32LittleEndian(header[18..], value: width);
        BinaryPrimitives.WriteInt32LittleEndian(header[22..], value: height);
        BinaryPrimitives.WriteInt16LittleEndian(header[26..], value: 1);
        BinaryPrimitives.WriteInt16LittleEndian(header[28..], value: 24);
        BinaryPrimitives.WriteInt32LittleEndian(header[34..], value: imageLength);
        for (int y = 0; y < height; y++)
        {
            int source = surface.DataIndex + (y * surface.Pitch);
            int destination = 54 + ((height - 1 - y) * rowLength);
            for (int x = 0; x < width; x++)
            {
                int pixel = data[source + (2 * x)] | (data[source + (2 * x) + 1] << 8);
                bytes[destination + (3 * x)] = Expand(pixel & 0x1F);
                bytes[destination + (3 * x) + 1] = Expand((pixel >> 5) & 0x1F);
                bytes[destination + (3 * x) + 2] = Expand((pixel >> 10) & 0x1F);
            }
        }

        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    private static byte Expand(int component) => (byte)((component << 3) | (component >> 2));
}
