using System.Text;
using Aow.Engine.Storage;
using Aow.Formats;
using Aow.Formats.Original;
using Aow.Formats.Schema;
using Aow.Game.Draw.Images;

namespace Aow.Game.Tests;

// A short read in each ReadExactly group raises EndOfStreamException.
// A short integer-list header is a truncated value of the run codec.
// CompressStream treats a stream without its complete magic as uncompressed.
public sealed class StreamReadTests
{
    [Fact]
    public void ShortHeaderReadsThrow()
    {
        string text = "old";
        using MemoryStream textStream = new([1, 2]);
        _ = Assert.Throws<EndOfStreamException>(() => GameEngine.StringFromStream(ref text, stream: textStream));
        Assert.Equal("old", text);
    }

    [Fact]
    public void ShortUncompressedStreamReadsAsPayload()
    {
        using CompressStream compressed = new();
        using MemoryStream input = new([1, 2, 3]);
        compressed.LoadFromStream(input);
        Assert.Equal(0, compressed.Position);
        Assert.Equal([1, 2, 3], compressed.ToArray());
    }

    [Fact]
    public void ChunkedCompressedStreamReadsAsPayload()
    {
        string line = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Probes", "issue-527.txt")).Single(line => line.StartsWith("stored_hex ", comparisonType: StringComparison.Ordinal));
        using CompressStream compressed = new();
        using ChunkedReadStream input = new(Convert.FromHexString(line.Split(' ', count: 2)[1]));
        compressed.LoadFromStream(input);
        Assert.Equal(256, compressed.Length);
        Assert.Equal(0, compressed.Position);
        Assert.All(compressed.ToArray(), (value, index) => Assert.Equal(index, value));
    }

    [Fact]
    public void UncompressedStreamHonorsItsByteLimit()
    {
        using CompressStream compressed = new();
        using MemoryStream input = new(new byte[100]);
        _ = Assert.Throws<InvalidDataException>(() => compressed.LoadFromStream(input, byteLimit: 99));
    }

    [Fact]
    public void CompressedStreamStopsAtItsByteLimit()
    {
        string line = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Probes", "issue-527.txt")).Single(line => line.StartsWith("stored_hex ", comparisonType: StringComparison.Ordinal));
        using CompressStream compressed = new();
        using ChunkedReadStream input = new(Convert.FromHexString(line.Split(' ', count: 2)[1]));
        _ = Assert.Throws<InvalidDataException>(() => compressed.LoadFromStream(input, byteLimit: 255));
    }

    [Fact]
    public void ShortImageDataThrows()
    {
        using LibraryImage image = new(null);
        using MemoryStream stream = new();
        _ = Assert.Throws<EndOfStreamException>(() => image.ReadImageData(stream));
    }

    [Fact]
    public void ShortStorageReadThrows()
    {
        // The integer list header is the run codec. A buffer shorter than the default and the count is truncated.
        RunListCodec codec = new(4);
        byte[] bytes = [];
        ConversionException error = Assert.Throws<ConversionException>(() => codec.Parse(Context(bytes), start: 0, end: bytes.Length, site: Site()));
        Assert.Equal(Codes.Truncated, error.Diagnostic.Code);
    }

    private const string IntegerListSchema = """
        {"version": 6, "classes": [
          {"name": "Holder", "id": 1, "engines": ["game"], "properties": [
            {"name": "Items", "id": 1, "codec": "int-list"}
          ]}
        ]}
        """;

    private static readonly FormatSchema s_schema = FormatSchema.Load(Encoding.UTF8.GetBytes(IntegerListSchema), file: "integer-list.json");

    private static ValueSite Site()
    {
        SchemaProperty property = s_schema.Get("Holder").PropertyByName("Items")!;
        return new()
        {
            Property = property,
            Id = property.Id ?? 0,
            Path = DocumentNodePath.Root.Member("Items"),
            Owner = new(),
        };
    }

    private static DecodeContext Context(byte[] bytes)
        => new(bytes, s_schema, engine: "game", profile: "game", file: null, limits: FormatLimits.Default);
}
