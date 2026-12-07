using System.Buffers.Binary;
using System.Text;

namespace Aow.AppIcon;

/// <summary>One image inside an Apple icon container. The payload is a PNG.</summary>
internal readonly record struct AppleIconElement(string Code, int Edge, ReadOnlyMemory<byte> Png);

/// <summary>
/// Writes and reads an <c>.icns</c> container. Each element is a PNG, so the file is valid
/// on any host without <c>iconutil</c>.
/// </summary>
internal static class AppleIcon
{
    /// <summary>Type code and pixel edge. Two codes can share one PNG when one is the Retina size of a smaller point size.</summary>
    private static readonly (string Code, int Edge)[] s_elements =
    [
        ("icp4", 16),
        ("icp5", 32),
        ("ic11", 32),
        ("icp6", 64),
        ("ic12", 64),
        ("ic07", 128),
        ("ic08", 256),
        ("ic13", 256),
        ("ic09", 512),
        ("ic14", 512),
        ("ic10", 1_024),
    ];

    public static IReadOnlyList<int> Edges { get; } = [16, 32, 64, 128, 256, 512, 1_024];

    public static byte[] FromDirectory(string iconDirectory)
    {
        Dictionary<int, byte[]> pngByEdge = [];
        foreach (int edge in Edges)
        {
            string path = Path.Combine(iconDirectory, $"{edge}.png");
            if (!File.Exists(path))
            {
                throw new FileNotFoundException($"The icon set has no {edge}.png.", fileName: path);
            }

            pngByEdge[edge] = File.ReadAllBytes(path);
        }

        return Write(pngByEdge);
    }

    public static byte[] Write(IReadOnlyDictionary<int, byte[]> pngByEdge)
    {
        foreach (int edge in Edges)
        {
            if (!pngByEdge.TryGetValue(edge, out byte[]? png))
            {
                throw new InvalidOperationException($"The icon set has no {edge} pixel PNG.");
            }

            PngImage.Header header = PngImage.ReadHeader(png);
            if (header.Width != edge || header.Height != edge)
            {
                throw new InvalidDataException($"The {edge} pixel icon PNG is {header.Width} by {header.Height}.");
            }
        }

        int total = 8;
        foreach ((string _, int edge) in s_elements)
        {
            total = checked(total + 8 + pngByEdge[edge].Length);
        }

        byte[] file = new byte[total];
        "icns"u8.CopyTo(file);
        BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(4, length: 4), value: total);
        int offset = 8;
        foreach ((string code, int edge) in s_elements)
        {
            byte[] png = pngByEdge[edge];
            Encoding.ASCII.GetBytes(code).CopyTo(file.AsSpan(offset, length: 4));
            BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(offset + 4, length: 4), value: checked(8 + png.Length));
            png.CopyTo(file.AsSpan(offset + 8));
            offset += 8 + png.Length;
        }

        return file;
    }

    public static IReadOnlyList<AppleIconElement> Read(ReadOnlySpan<byte> file)
    {
        if (file.Length < 8 || !file.StartsWith("icns"u8))
        {
            throw new InvalidDataException("The file is not an Apple icon container.");
        }

        int declared = BinaryPrimitives.ReadInt32BigEndian(file.Slice(4, length: 4));
        if (declared != file.Length)
        {
            throw new InvalidDataException("The Apple icon container length does not match the file.");
        }

        List<AppleIconElement> elements = [];
        int offset = 8;
        while (offset < file.Length)
        {
            if (file.Length - offset < 8)
            {
                throw new InvalidDataException("An Apple icon element header is truncated.");
            }

            string code = Encoding.ASCII.GetString(file.Slice(offset, length: 4));
            int length = BinaryPrimitives.ReadInt32BigEndian(file.Slice(offset + 4, length: 4));
            if (length < 8 || file.Length - offset < length)
            {
                throw new InvalidDataException($"The Apple icon element {code} extends past the file.");
            }

            byte[] png = file.Slice(offset + 8, length: length - 8).ToArray();
            PngImage.Header header = PngImage.ReadHeader(png);
            int edge = EdgeOf(code);
            if (edge != 0 && (header.Width != edge || header.Height != edge))
            {
                throw new InvalidDataException($"The Apple icon element {code} is {header.Width} by {header.Height}, not {edge}.");
            }

            elements.Add(new AppleIconElement(code, Edge: edge == 0 ? header.Width : edge, png));
            offset += length;
        }

        return elements.Count == 0
            ? throw new InvalidDataException("The Apple icon container has no images.")
            : elements;
    }

    private static int EdgeOf(string code)
    {
        foreach ((string elementCode, int edge) in s_elements)
        {
            if (elementCode == code)
            {
                return edge;
            }
        }

        return 0;
    }
}
