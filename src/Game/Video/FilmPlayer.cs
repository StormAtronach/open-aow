using Aow.Game.Audio;
using Aow.Game.Draw;
using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Game.Video;

/// <summary>Plays a film: the part of Video.pas (Delphi TVideoPlayer) that the intro uses. The game calls
/// <see cref="Update"/> and <see cref="Show"/> for every frame it draws. The film's position follows the
/// sound the player hears. Without sound it follows the game clock.</summary>
internal sealed class FilmPlayer : IDisposable
{
    // The film starts half a second after the scene opens (AoWIntroScene.pas:148).
    private const double LeadMilliseconds = 500;

    // How much sound waits in the mixer, five seconds as in the original (Video.pas SetupSound).
    private const int SoundAheadMilliseconds = 5_000;

    // The film waits this long for a sound output that takes nothing and then goes on without sound.
    private const double SilentOutputMilliseconds = 2_000;

    private readonly AviFile _file;
    private readonly IClock _clock;
    private readonly Indeo3Decoder _decoder;
    private readonly DataSurface _picture;
    private readonly byte[] _soundBlock = new byte[16 * 1_024];
    private ISoundStream? _sound;
    private long _soundWritten;
    private double _heardUpTo = double.NegativeInfinity;
    private double _soundWait;
    private double _lastUpdate;

    // The frame in the picture, or -1 while the picture is black.
    private int _shownFrame = -1;

    /// <summary>Opens a film and owns its stream. The stream closes when the film is not one this player
    /// decodes, which throws <see cref="InvalidDataException"/> or an <see cref="IOException"/>.</summary>
    public FilmPlayer(Stream stream, IClock clock)
    {
        _clock = clock;
        try
        {
            _file = new(stream);
            AviFile.VideoFormat video = _file.Video;
            if (video.Codec != AviFile.Id("IV32"u8) && video.Codec != AviFile.Id("IV31"u8))
            {
                throw new InvalidDataException("The film is not in Indeo Video 3.");
            }

            if (!(video.FramesPerSecond is >= 1 and <= 1_000) || _file.FrameCount == 0)
            {
                throw new InvalidDataException("The film has no pictures.");
            }

            _decoder = new(video.Width, video.Height);
        }
        catch
        {
            stream.Dispose();
            throw;
        }

        _picture = new(_decoder.Width, _decoder.Height, pixelFormatId: PixelFormat.Rgb555, palette: null);
        double length = _file.FrameCount / _file.Video.FramesPerSecond;
        if (_file.Sound is { SamplesPerSecond: > 0, BlockAlign: > 0 } sound)
        {
            length = Math.Max(length, (double)_file.SoundLength / sound.BlockAlign / sound.SamplesPerSecond);
        }

        // A film with a damaged length ends after an hour at the latest.
        EndPosition = Math.Min(length, 3_600) * 1_000;
    }

    public int Width => _decoder.Width;

    public int Height => _decoder.Height;

    public int FrameCount => _file.FrameCount;

    /// <summary>True from <see cref="Play"/> to the end of the film or the first damage.</summary>
    public bool IsPlaying { get; private set; }

    /// <summary>The position in milliseconds. It is negative before the film starts.</summary>
    public double Position { get; private set; } = -LeadMilliseconds;

    /// <summary>The length in milliseconds of the pictures or the sound, whichever is longer.</summary>
    public double EndPosition { get; }

    /// <summary>The frame that belongs to the position, or -1 when there is none.</summary>
    public int CurrentFrame { get; private set; } = -1;

    /// <summary>Starts the film from its lead time on.</summary>
    /// <param name="soundSystem">The system that plays the sound, or null for a silent film.</param>
    public void Play(SoundSystem? soundSystem)
    {
        _lastUpdate = _clock.ElapsedMilliseconds;
        if (_file.Sound is { } format && _file.SoundLength != 0)
        {
            _sound = soundSystem?.OpenStream(format, milliseconds: SoundAheadMilliseconds);
        }

        IsPlaying = true;
    }

    /// <summary>Moves the film to the present: its position, its sound and its picture.</summary>
    public void Update()
    {
        if (!IsPlaying)
        {
            return;
        }

        double now = _clock.ElapsedMilliseconds;
        double elapsed = Math.Max(0, now - _lastUpdate);
        _lastUpdate = now;
        try
        {
            MovePosition(elapsed);
            if (Position > EndPosition)
            {
                Stop();
                return;
            }

            // Video.pas Update: a frame shows from half a frame before its time.
            int frame = (int)Math.Round(Position * _file.Video.FramesPerSecond / 1_000);
            CurrentFrame = frame >= 0 && frame < _file.FrameCount ? frame : -1;
            DecodeCurrentFrame();
        }
        catch (Exception error) when (error is InvalidDataException or IOException)
        {
            HostLog.Warning(RtlHost.Logger, text: $"The film ends early at {Position / 1_000:F1} seconds. {error.Message}");
            Stop();
        }
        catch
        {
            // The film is over, so the scene goes on to the title after the one message of the draw.
            Stop();
            throw;
        }
    }

    /// <summary>Draws the picture at a place of the surface, at its own size. The parts outside the
    /// surface are left out.</summary>
    public void Show(int x, int y, in LockedSurface surface)
    {
        LockedSurface picture = default;
        _ = _picture.Lock(ref picture);
        _ = picture.PixelFormatId == surface.PixelFormatId
            ? LockedSurface.BlitSurfaceDescriptionRectangleClipped(picture, sourceRectangle: picture.ClipRectangle, destination: surface, x, y)
            : LockedSurface.RemapSurfacePart(picture, 0, 0, picture.Width, picture.Height, destination: surface, x, y);
        _ = _picture.Unlock();
    }

    public void Dispose()
    {
        Stop();
        _file.Dispose();
        _picture.Dispose();
    }

    private void Stop()
    {
        IsPlaying = false;
        _sound?.Dispose();
        _sound = null;
    }

    // The clock moves the position and the sound sets its bounds. The position never goes back, so a
    // picture that is early waits for the sound.
    private void MovePosition(double elapsed)
    {
        double next = Position + elapsed;
        if (_sound is null || next < 0)
        {
            Position = next;
            return;
        }

        WriteSound(_sound);
        (double earliest, double latest) = _sound.HeardPosition;
        if (_sound.IsFinished)
        {
            Position = Math.Max(next, earliest);
            return;
        }

        _soundWait = latest > _heardUpTo ? 0 : _soundWait + elapsed;
        _heardUpTo = Math.Max(latest, _heardUpTo);
        if (_soundWait > SilentOutputMilliseconds)
        {
            HostLog.Warning(RtlHost.Logger, text: "The film goes on without sound. The sound output takes no sound.");
            _sound.Dispose();
            _sound = null;
        }

        Position = Math.Max(Math.Clamp(next, earliest, latest), Math.Max(Position, 0));
    }

    private void WriteSound(ISoundStream sound)
    {
        if (_file.Sound is not { BlockAlign: > 0 } format)
        {
            return;
        }

        int block = _soundBlock.Length / format.BlockAlign * format.BlockAlign;
        long length = _file.SoundLength / format.BlockAlign * format.BlockAlign;
        while (_soundWritten < length && sound.FreeLength >= block)
        {
            Span<byte> data = _soundBlock.AsSpan(0, length: (int)Math.Min(block, length - _soundWritten));
            int count = _file.ReadSound(_soundWritten, data);
            sound.Write(data[..count]);
            _soundWritten += count;
            if (_soundWritten == length)
            {
                sound.Complete();
            }
        }
    }

    // Decodes up to the current frame: from the frame after the picture, or from a later key frame when the
    // game was too slow for the frames before it (Video.pas RenderVideoFrame).
    private void DecodeCurrentFrame()
    {
        if (CurrentFrame == -1 || CurrentFrame == _shownFrame)
        {
            return;
        }

        bool isChanged = false;
        for (int frame = Math.Max(_file.KeyFrameBefore(CurrentFrame), _shownFrame + 1); frame <= CurrentFrame; frame++)
        {
            ReadOnlySpan<byte> data = _file.ReadFrame(frame);
            isChanged |= data.Length != 0 && _decoder.Decode(data);
        }

        _shownFrame = CurrentFrame;
        if (isChanged)
        {
            CopyPicture();
        }
    }

    private void CopyPicture()
    {
        LockedSurface picture = default;
        _ = _picture.Lock(ref picture);
        for (int y = 0; y < _decoder.Height; y++)
        {
            Span<ushort> row = PixelFormats.Words(picture.View().Row(y, count: _decoder.Width * 2));
            FilmColors.ConvertRow(_decoder.LumaRow(y), blue: _decoder.BlueRow(y >> 2), red: _decoder.RedRow(y >> 2), pixels: row);
        }

        _ = _picture.Unlock();
    }
}
