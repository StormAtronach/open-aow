namespace Aow.Game.Tests;

internal sealed class ChunkedReadStream(byte[] bytes) : MemoryStream(bytes)
{
    public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(buffer.Length, 1)]);

    public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, count: Math.Min(count, 1));
}
