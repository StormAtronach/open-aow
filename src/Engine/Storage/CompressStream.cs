// Translated from Engine.pas.
using System.IO.Compression;

using Aow.Rtl;

using static Aow.Rtl.DelphiRounding;
using static Aow.Rtl.DelphiStreams;

namespace Aow.Engine.Storage;

public sealed class CompressStream : MemoryStream
{

    public const long DefaultLoadLimit = 128L * 1024 * 1024;

    // Engine.pas:1715
    public void LoadFromStream(Stream stream) => LoadFromStream(stream, byteLimit: DefaultLoadLimit);

    public void LoadFromStream(Stream stream, long byteLimit)
    {
        if (byteLimit < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(byteLimit));
        }
        bool compressed = default;
        Span<byte> magic = stackalloc byte[4];
        _ = stream.ReadAtLeast(magic, minimumBytes: magic.Length, throwOnEndOfStream: false);
        _ = stream.ReadAtLeast(Bytes.Of(ref compressed), minimumBytes: 1, throwOnEndOfStream: false);
        if (!magic.SequenceEqual(CompressMagic))
        {
            compressed = false;
            _ = stream.Seek(0, origin: SeekOrigin.Begin);
        }

        if (compressed)
        {
            byte[]? buffer = default;
            Array.Resize(ref buffer, newSize: 8_096);
            ZLibStream d = new(stream, mode: CompressionMode.Decompress, leaveOpen: true);
            try
            {
                int count = -1;
                while (count != 0)
                {
                    count = d.Read(buffer.AsSpan(0, length: 8_096));
                    if (count != 0)
                    {
                        if (Length + count > byteLimit)
                        {
                            throw new InvalidDataException($"The decompressed stream exceeds {byteLimit} bytes.");
                        }
                        this.WriteBuffer(buffer.AsSpan(0, length: count));
                    }
                }
            }
            finally
            {
                Array.Resize(ref buffer, newSize: 0);
                d.Dispose();
            }
        }
        else
        {
            if (stream.Length - stream.Position > byteLimit)
            {
                throw new InvalidDataException($"The stream exceeds {byteLimit} bytes.");
            }
            _ = this.CopyFrom(stream, count: (int)(stream.Length - stream.Position));
        }

        Position = 0;
    }

    // Engine.pas:1752
    public int SaveToStream(Stream stream, Level level)
    {
        Position = 0;
        int startSize = (int)stream.Length;
        stream.Write(CompressMagic);
        stream.Write(Bytes.Of(ref level));
        if (level != Level.None)
        {
            ZLibStream c = new(stream, compressionLevel: ZLibLevels.ForByte((byte)level), leaveOpen: true);
            try
            {
                _ = c.CopyFrom(this, count: 0);
                return Round((double)(1 - ((double)(stream.Length - startSize) / Length)) * 100);
            }
            finally
            {
                c.Dispose();
            }
        }
        else
        {
            _ = stream.CopyFrom(this, count: 0);
        }

        return 100;
    }

    // Engine.pas:1776
    public void SaveToStream(Stream stream) => SaveToStream(stream, level: Level.Default);

    // Engine.pas:1781
    public int SaveToFile(string fileName, Level level)
    {
        Stream f = OpenFile(fileName, mode: FileOpenMode.Create);
        try
        {
            return SaveToStream(f, level);
        }
        finally
        {
            f.Dispose();
        }
    }

    // Engine.pas:1793
    public void SaveToFile(string fileName)
    {
        Stream f = OpenFile(fileName, mode: FileOpenMode.Create);
        try
        {
            _ = SaveToStream(f, level: Level.Default);
        }
        finally
        {
            f.Dispose();
        }
    }

    // Engine.pas:1805
    public void LoadFromFile(string fileName)
    {
        Stream f = OpenFile(fileName, mode: FileOpenMode.Read | FileOpenMode.ShareDenyWrite);
        try
        {
            LoadFromStream(f);
        }
        finally
        {
            f.Dispose();
        }
    }

    private static ReadOnlySpan<byte> CompressMagic => "CFS\0"u8;

    public enum Level : byte
    {
        None = 0, Fastest = 1, Default = 2, Max = 3
    }
}
