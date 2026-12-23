using System.Buffers.Binary;
using Aow.Game.Audio;

namespace Aow.Game.Video;

/// <summary>Reads the pictures and the sound of an AVI film from a stream. Only the positions of the
/// parts stay in memory. A part is read when the film needs it. A file that is not such a film throws
/// <see cref="InvalidDataException"/>.</summary>
internal sealed class AviFile : IDisposable
{
    private const int ChunkHeaderLength = 8;
    private const int IndexEntryLength = 16;

    // No frame of a film in these formats comes near this length. A larger one is a damaged length.
    private const int MaximumFrameLength = 4 * 1_024 * 1_024;
    private const int MaximumHeaderLength = 1_024 * 1_024;
    private const int MaximumChunkCount = 1_000_000;

    private readonly Stream _stream;
    private readonly List<Frame> _frames = [];
    private readonly List<SoundPart> _soundParts = [];
    private byte[] _frame = [];

    // The part that holds the last sound position that was read.
    private int _soundPart;

    /// <summary>Reads the headers and the index. The file owns the stream from here on, and a failure
    /// leaves it to the caller.</summary>
    public AviFile(Stream stream)
    {
        _stream = stream;
        Span<byte> header = stackalloc byte[12];
        stream.Position = 0;
        if (stream.ReadAtLeast(header, minimumBytes: header.Length, throwOnEndOfStream: false) < header.Length
            || !header[..4].SequenceEqual("RIFF"u8) || !header[8..].SequenceEqual("AVI "u8))
        {
            throw new InvalidDataException("The file is not an AVI file.");
        }

        (long Start, long End)? pictures = null;
        (long Start, int Length)? index = null;
        StreamHeaders? streams = null;
        foreach ((uint id, long start, int length) in Chunks(header.Length, end: stream.Length))
        {
            if (id == Id("LIST"u8) && length >= 4)
            {
                uint list = ReadId(start);
                if (list == Id("hdrl"u8))
                {
                    streams = ReadStreamHeaders(start + 4, length: length - 4);
                }
                else if (list == Id("movi"u8))
                {
                    pictures ??= (start, start + length);
                }
            }
            else if (id == Id("idx1"u8))
            {
                index ??= (start, length);
            }
        }

        if (streams is not { Video: { } video } || pictures is not { } found)
        {
            throw new InvalidDataException("The AVI file has no film.");
        }

        Video = video;
        Sound = streams.Sound;
        if (index is not { } entries || !ReadIndex(found.Start, entries.Start, entries.Length, streams))
        {
            Scan(found.Start + 4, found.End, streams);
        }
    }

    public VideoFormat Video { get; }

    /// <summary>The format of the sound, or null for a film without sound.</summary>
    public WaveFormat? Sound { get; }

    public int FrameCount => _frames.Count;

    /// <summary>The length of the sound in bytes.</summary>
    public long SoundLength => _soundParts.Count == 0 ? 0 : _soundParts[^1].End;

    /// <summary>The last frame up to <paramref name="frame"/> that decodes without the frame before it.</summary>
    public int KeyFrameBefore(int frame)
    {
        while (frame > 0 && !_frames[frame].IsKey)
        {
            frame--;
        }

        return frame;
    }

    /// <summary>Reads the data of one frame. It stays valid until the next call. An empty frame repeats
    /// the picture before it.</summary>
    public ReadOnlySpan<byte> ReadFrame(int frame)
    {
        (long start, int length, _) = _frames[frame];
        if (_frame.Length < length)
        {
            _frame = new byte[Math.Max(length, 64 * 1_024)];
        }

        Span<byte> data = _frame.AsSpan(0, length);
        _stream.Position = start;
        _stream.ReadExactly(data);
        return data;
    }

    /// <summary>Reads sound from a byte position and returns how many bytes there were.</summary>
    public int ReadSound(long position, Span<byte> data)
    {
        if (_soundPart >= _soundParts.Count || _soundParts[_soundPart].Position > position)
        {
            _soundPart = 0;
        }

        int count = 0;
        for (; _soundPart < _soundParts.Count; _soundPart++)
        {
            SoundPart part = _soundParts[_soundPart];
            if (position + count >= part.End)
            {
                continue;
            }

            long offset = position + count - part.Position;
            int length = (int)Math.Min(part.Length - offset, data.Length - count);
            _stream.Position = part.Start + offset;
            _stream.ReadExactly(data.Slice(count, length));
            count += length;
            if (count == data.Length)
            {
                break;
            }
        }

        return count;
    }

    public void Dispose() => _stream.Dispose();

    /// <summary>The number that stands for a name of four letters in the file.</summary>
    public static uint Id(ReadOnlySpan<byte> name) => BinaryPrimitives.ReadUInt32LittleEndian(name);

    private uint ReadId(long position)
    {
        Span<byte> id = stackalloc byte[4];
        _stream.Position = position;
        _stream.ReadExactly(id);
        return BinaryPrimitives.ReadUInt32LittleEndian(id);
    }

    // The chunks between two positions of the file. The last one of a file that ends early is cut at the
    // end. Every step moves forward by a chunk header at least.
    private IEnumerable<(uint Id, long Start, int Length)> Chunks(long position, long end)
    {
        byte[] header = new byte[ChunkHeaderLength];
        while (position + ChunkHeaderLength <= end)
        {
            _stream.Position = position;
            _stream.ReadExactly(header);
            long start = position + ChunkHeaderLength;
            long length = Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4)), end - start);
            yield return (BinaryPrimitives.ReadUInt32LittleEndian(header), start, (int)Math.Min(length, int.MaxValue));
            position = start + length + (length & 1);
        }
    }

    private StreamHeaders ReadStreamHeaders(long start, int length)
    {
        VideoFormat? video = null;
        WaveFormat? sound = null;
        int videoStream = -1;
        int soundStream = -1;
        int stream = -1;
        foreach ((uint id, long listStart, int listLength) in Chunks(start, end: start + length))
        {
            if (id != Id("LIST"u8) || listLength < 4 || ReadId(listStart) != Id("strl"u8))
            {
                continue;
            }

            stream++;
            byte[] header = [];
            byte[] format = [];
            foreach ((uint partId, long partStart, int partLength) in Chunks(listStart + 4, end: listStart + listLength))
            {
                if (partId == Id("strh"u8))
                {
                    header = ReadHeader(partStart, length: partLength);
                }
                else if (partId == Id("strf"u8))
                {
                    format = ReadHeader(partStart, length: partLength);
                }
            }

            if (header.Length < 48)
            {
                continue;
            }

            uint kind = Id(header.AsSpan(0, length: 4));
            if (kind == Id("vids"u8) && video is null && format.Length >= 40)
            {
                uint scale = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(20));
                uint rate = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(24));
                video = new(
                    Width: BinaryPrimitives.ReadInt32LittleEndian(format.AsSpan(4)),
                    Height: BinaryPrimitives.ReadInt32LittleEndian(format.AsSpan(8)),
                    Codec: Id(format.AsSpan(16)),
                    FramesPerSecond: (double)rate / scale);
                videoStream = stream;
            }
            else if (kind == Id("auds"u8) && sound is null && format.Length >= 16)
            {
                sound = WaveFormat.Read(format);
                soundStream = stream;
            }
        }

        return new(video, videoStream, sound, soundStream);
    }

    private byte[] ReadHeader(long start, int length)
    {
        if (length > MaximumHeaderLength)
        {
            throw new InvalidDataException("The AVI file has a header that is too long.");
        }

        byte[] header = new byte[length];
        _stream.Position = start;
        _stream.ReadExactly(header);
        return header;
    }

    // The positions of the index count from the name of the picture list, and in some files from the start
    // of the file. The first entry tells which.
    private bool ReadIndex(long pictures, long start, int length, StreamHeaders streams)
    {
        byte[] entries = new byte[IndexEntryLength * 1_024];
        long? origin = null;
        for (int read = 0; length - read >= IndexEntryLength;)
        {
            int count = Math.Min(entries.Length, (length - read) / IndexEntryLength * IndexEntryLength);
            _stream.Position = start + read;
            _stream.ReadExactly(entries, offset: 0, count);
            read += count;
            for (int i = 0; i < count; i += IndexEntryLength)
            {
                ReadOnlySpan<byte> entry = entries.AsSpan(i, length: IndexEntryLength);
                uint id = BinaryPrimitives.ReadUInt32LittleEndian(entry);
                uint flags = BinaryPrimitives.ReadUInt32LittleEndian(entry[4..]);
                long position = BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]);
                long partLength = BinaryPrimitives.ReadUInt32LittleEndian(entry[12..]);
                origin ??= IsChunk(pictures + position, id) ? pictures : IsChunk(position, id) ? 0 : null;
                if (origin is not { } first)
                {
                    return false;
                }

                const uint keyFrame = 0x10;
                position += first + ChunkHeaderLength;
                if (position + partLength > _stream.Length || !AddPart(id, start: position, length: partLength, isKey: (flags & keyFrame) != 0, streams))
                {
                    // The film ends where the file does.
                    return _frames.Count != 0;
                }
            }
        }

        return _frames.Count != 0;
    }

    private bool IsChunk(long position, uint id) => position + ChunkHeaderLength <= _stream.Length && ReadId(position) == id;

    // Without an index the parts are found one after the other. Only the first frame is known as a key frame.
    private void Scan(long start, long end, StreamHeaders streams)
    {
        _frames.Clear();
        _soundParts.Clear();
        foreach ((uint id, long partStart, int length) in Chunks(start, end))
        {
            if (id == Id("LIST"u8) && length >= 4)
            {
                foreach ((uint innerId, long innerStart, int innerLength) in Chunks(partStart + 4, end: partStart + length))
                {
                    if (!AddPart(innerId, start: innerStart, length: innerLength, isKey: _frames.Count == 0, streams))
                    {
                        return;
                    }
                }
            }
            else if (!AddPart(id, start: partStart, length, isKey: _frames.Count == 0, streams))
            {
                return;
            }
        }
    }

    // A part belongs to a stream by its name: two digits and the letters of the kind.
    private bool AddPart(uint id, long start, long length, bool isKey, StreamHeaders streams)
    {
        int stream = (((int)(id & 0xFF) - '0') * 10) + (((int)(id >> 8) & 0xFF) - '0');
        uint kind = id >> 16;
        if (stream == streams.VideoStream && (kind == Kind("db"u8) || kind == Kind("dc"u8)))
        {
            if (length > MaximumFrameLength || _frames.Count == MaximumChunkCount)
            {
                return false;
            }

            _frames.Add(new(start, Length: (int)length, isKey));
        }
        else if (stream == streams.SoundStream && kind == Kind("wb"u8) && length != 0)
        {
            if (length > int.MaxValue || _soundParts.Count == MaximumChunkCount)
            {
                return false;
            }

            _soundParts.Add(new(start, Length: (int)length, Position: SoundLength));
        }

        return true;
    }

    private static uint Kind(ReadOnlySpan<byte> letters) => BinaryPrimitives.ReadUInt16LittleEndian(letters);

    internal readonly record struct VideoFormat(int Width, int Height, uint Codec, double FramesPerSecond);

    private readonly record struct Frame(long Start, int Length, bool IsKey);

    private readonly record struct SoundPart(long Start, int Length, long Position)
    {
        public long End => Position + Length;
    }

    private sealed class StreamHeaders(VideoFormat? video, int videoStream, WaveFormat? sound, int soundStream)
    {
        public VideoFormat? Video { get; } = video;

        public int VideoStream { get; } = videoStream;

        public WaveFormat? Sound { get; } = sound;

        public int SoundStream { get; } = soundStream;
    }
}
