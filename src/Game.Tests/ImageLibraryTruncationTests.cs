using Aow.Game.Draw.Images;

namespace Aow.Game.Tests;

// Issue #83: a truncated ILB file raises EndOfStreamException in place of an endless index loop. The image
// classes are registered, so the reader reaches the index loop instead of failing on an empty registry.
public sealed class ImageLibraryTruncationTests
{
    private static readonly TimeSpan s_hangTimeout = TimeSpan.FromSeconds(30);

    private static byte[] Header(float version, int indexEnd = 24)
    {
        byte[] bytes = new byte[24];
        _ = BitConverter.TryWriteBytes(bytes.AsSpan(8), value: version);
        _ = BitConverter.TryWriteBytes(bytes.AsSpan(12), value: 24);
        _ = BitConverter.TryWriteBytes(bytes.AsSpan(16), value: indexEnd);
        _ = BitConverter.TryWriteBytes(bytes.AsSpan(20), value: indexEnd);
        return bytes;
    }

    public static IEnumerable<object[]> TruncatedFiles()
    {
        yield return new object[] { "three bytes", new byte[] { 3, (byte)'I', (byte)'L' } };
        yield return new object[] { "version 2 header only", Header(2) };
        yield return new object[] { "version 3 header only", Header(3) };
        // The four zero bytes are the palette count, so the index read sees the two bytes after them.
        yield return new object[] { "version 3 index cut short", Header(3).Concat(new byte[] { 0, 0, 0, 0, 0, 0 }).ToArray() };
        // A complete version 4 file whose index region holds only the palette count and no terminator.
        yield return new object[] { "version 4 index without terminator", Header(4, indexEnd: 28).Concat(new byte[] { 0, 0, 0, 0 }).ToArray() };
    }

    [Theory]
    [MemberData(nameof(TruncatedFiles))]
    public void TruncatedLibraryRaisesReadError(string name, byte[] contents)
    {
        MemoryStream stream = new();
        ImageLibrary library = new(null!);
        try
        {
            using (ImageClassListRestore.Replace([]))
            {
                ImageLibraries.RegisterLibraryImageClasses([LibraryImageClass.Of<Picture16>()]);
                stream.WriteBuffer(contents);
                stream.Position = 0;
                Task load = Task.Run(() => library.LoadFromStream(stream));
                Assert.True(((IAsyncResult)load).AsyncWaitHandle.WaitOne(s_hangTimeout), userMessage: $"{name}: the load did not end within {s_hangTimeout}");
                _ = Assert.IsType<EndOfStreamException>(load.Exception?.InnerException);
                Assert.Equal(0, library.Count);
            }
        }
        finally
        {
            library.Dispose();
            stream.Dispose();
        }
    }
}
