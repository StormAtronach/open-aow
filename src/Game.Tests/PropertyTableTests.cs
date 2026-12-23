using Aow.Engine;
using Aow.Formats;

namespace Aow.Game.Tests;

public sealed class PropertyTableTests
{
    [Fact]
    public void ShortEntryReadsWithZeroFilledTail()
    {
        using PropertyTable table = new();
        using MemoryStream stream = new([1, 2]);
        table.LoadFromStream(stream);
        Assert.Equal(1, table.Count);
        Assert.Equal(2, table.Items[0].Id);
        Assert.Equal(0, table.Items[0].Offset);
    }

    [Fact]
    public void ChunkedTableReadsEveryEntryByte()
    {
        using PropertyTable written = new();
        written.Add(2, offset: 3);
        written.Add(4, offset: 5);
        using MemoryStream image = new();
        written.SaveToStream(image);
        using PropertyTable read = new();
        using ChunkedReadStream input = new(image.ToArray());
        read.LoadFromStream(input);
        Assert.Equal(2, read.Count);
        Assert.Equal([2, 4], read.Items.Take(2).Select(item => item.Id));
        Assert.Equal([3, 5], read.Items.Take(2).Select(item => item.Offset));
    }

    [Fact]
    public void ShortCountStopsAtTheEndOfTheStream()
    {
        using PropertyTable table = new();
        using MemoryStream stream = new([100, 7, 9]);
        table.LoadFromStream(stream);
        Assert.Equal(1, table.Count);
        Assert.Equal(7, table.Items[0].Id);
        Assert.Equal(9, table.Items[0].Offset);
    }

    [Fact]
    public void LongCountStopsAtTheEndOfTheStream()
    {
        using PropertyTable table = new();
        using MemoryStream stream = new();
        stream.WriteByte(0x80);
        stream.Write(BitConverter.GetBytes(100_000));
        stream.Write(BitConverter.GetBytes(7));
        stream.Write(BitConverter.GetBytes(9));
        stream.Position = 0;
        table.LoadFromStream(stream);
        Assert.Equal(1, table.Count);
        Assert.Equal(7, table.Items[0].Id);
        Assert.Equal(9, table.Items[0].Offset);
    }

    [Fact]
    public void CutLastLongEntryKeepsItsBytesAndZeroTail()
    {
        using PropertyTable table = new();
        using MemoryStream stream = new();
        stream.WriteByte(0x80);
        stream.Write(BitConverter.GetBytes(2));
        stream.Write(BitConverter.GetBytes(7));
        stream.Write(BitConverter.GetBytes(9));
        stream.Write([5, 0]);
        stream.Position = 0;
        table.LoadFromStream(stream);
        Assert.Equal(2, table.Count);
        Assert.Equal(7, table.Items[0].Id);
        Assert.Equal(9, table.Items[0].Offset);
        Assert.Equal(5, table.Items[1].Id);
        Assert.Equal(0, table.Items[1].Offset);
    }

    [Fact]
    public void MoreThan127ShortEntriesAreRefusedBeforeWriting()
    {
        using PropertyTable table = new();
        for (int i = 0; i < 128; i++)
        {
            table.Add(1, offset: 0);
        }

        table.Add(128, offset: 0);
        using MemoryStream stream = new();
        ConversionException error = Assert.Throws<ConversionException>(() => table.SaveToStream(stream));
        Assert.Equal(Codes.Unrepresentable, error.Diagnostic.Code);
        Assert.Equal("128", error.Diagnostic.Value);
        Assert.Equal("at most 127 short entries", error.Diagnostic.Constraint);
        Assert.Equal(DocumentNodePath.Root.ToString(), error.Diagnostic.Path);
        Assert.Equal(0, stream.Length);
    }
}
