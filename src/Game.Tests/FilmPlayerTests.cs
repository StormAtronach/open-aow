using System.Runtime.InteropServices;
using Aow.Game.Audio;
using Aow.Game.Draw;
using Aow.Game.Video;

namespace Aow.Game.Tests;

/// <summary>The film player over a film of ten frames a second and a clock the test moves (issue 49).</summary>
public sealed class FilmPlayerTests
{
    // One second of film and one second of sound.
    private static readonly byte[] s_film = FilmData.Avi(
        [FilmData.KeyFrame, .. Enumerable.Repeat(FilmData.MotionFrame, count: 9)], sound: new byte[16_000]);

    private readonly StepClock _clock = new();

    [Fact]
    public void ASilentFilmFollowsTheClock()
    {
        using FilmPlayer film = new(new MemoryStream(s_film), _clock);
        Assert.Equal(1_000, film.EndPosition);
        film.Play(soundSystem: null);
        film.Update();
        Assert.Equal((-500, -1), (film.Position, film.CurrentFrame));
        Advance(film, milliseconds: 520);
        Assert.Equal((20, 0), (film.Position, film.CurrentFrame));
        // A frame shows from half a frame before its time.
        Advance(film, milliseconds: 60);
        Assert.Equal((80, 1), (film.Position, film.CurrentFrame));
        Advance(film, milliseconds: 900);
        Assert.Equal((980, -1), (film.Position, film.CurrentFrame));
        Assert.True(film.IsPlaying);
        Advance(film, milliseconds: 21);
        Assert.False(film.IsPlaying);
    }

    [Fact]
    public void ThePictureLiesAtItsPlaceInItsOwnSize()
    {
        using FilmPlayer film = new(new MemoryStream(s_film), _clock);
        film.Play(soundSystem: null);
        using DataSurface surface = new(24, 20, pixelFormatId: PixelFormat.Rgb555, palette: null);
        MemoryMarshal.Cast<byte, ushort>(surface.Data).Fill(0b0111_1100_0000_0000);
        LockedSurface target = default;
        Assert.True(surface.Lock(ref target).IsSuccess());
        // The picture is black before the first frame.
        film.Update();
        film.Show(4, 2, surface: target);
        Assert.Equal((0b0111_1100_0000_0000, 0, 0, 0b0111_1100_0000_0000), (Pixel(3, 2), Pixel(4, 2), Pixel(19, 17), Pixel(20, 17)));
        Advance(film, milliseconds: 500);
        film.Show(4, 2, surface: target);
        // 1.164 * (2 * 66 - 16) is 135 and 1.164 * (2 * 64 - 16) is 130, and both are 16 in five bits.
        const int gray = (16 << 10) | (16 << 5) | 16;
        Assert.Equal((0b0111_1100_0000_0000, gray, gray, 0b0111_1100_0000_0000), (Pixel(3, 2), Pixel(4, 2), Pixel(19, 17), Pixel(20, 17)));
        // A place that is partly outside keeps to the surface.
        film.Show(-8, -8, surface: target);
        Assert.Equal(gray, Pixel(0, 0));

        int Pixel(int x, int y) => MemoryMarshal.Cast<byte, ushort>(surface.Data.AsSpan(y * surface.Pitch))[x];
    }

    [Fact]
    public void TheSoundLeadsThePosition()
    {
        FilmSound sound = new();
        using FilmPlayer film = new(new MemoryStream(s_film), _clock);
        film.Play(sound);
        Advance(film, milliseconds: 499);
        Assert.Equal(0, sound.WrittenLength);
        // The sound starts with the film, and the film waits until the player hears it.
        Advance(film, milliseconds: 1);
        Assert.Equal(16_000, sound.WrittenLength);
        Assert.True(sound.IsComplete);
        Advance(film, milliseconds: 40);
        Assert.Equal(0, film.Position);
        sound.HeardPosition = (0, 50);
        Advance(film, milliseconds: 30);
        Assert.Equal(30, film.Position);
        // The clock is ahead of the sound.
        Advance(film, milliseconds: 40);
        Assert.Equal(50, film.Position);
        // The clock is behind the sound.
        sound.HeardPosition = (200, 250);
        Advance(film, milliseconds: 10);
        Assert.Equal((200, 2), (film.Position, film.CurrentFrame));
        // The position never goes back.
        sound.HeardPosition = (100, 150);
        Advance(film, milliseconds: 10);
        Assert.Equal(200, film.Position);
        sound.IsFinished = true;
        Advance(film, milliseconds: 700);
        Assert.Equal(900, film.Position);
        Assert.False(sound.IsDisposed);
        Advance(film, milliseconds: 101);
        Assert.False(film.IsPlaying);
        Assert.True(sound.IsDisposed);
    }

    [Fact]
    public void AnOutputThatTakesNoSoundDoesNotHoldTheFilm()
    {
        FilmSound sound = new();
        using FilmPlayer film = new(new MemoryStream(s_film), _clock);
        film.Play(sound);
        Advance(film, milliseconds: 500);
        for (int i = 0; i < 20; i++)
        {
            Advance(film, milliseconds: 100);
            Assert.Equal(0, film.Position);
        }

        Advance(film, milliseconds: 100);
        Assert.True(sound.IsDisposed);
        Advance(film, milliseconds: 100);
        Assert.Equal(100, film.Position);
    }

    [Fact]
    public void ADamagedFrameEndsTheFilm()
    {
        byte[] damaged = [.. FilmData.MotionFrame];
        damaged[8] ^= 1;
        using FilmPlayer film = new(new MemoryStream(FilmData.Avi([FilmData.KeyFrame, damaged, FilmData.MotionFrame], sound: [])), _clock);
        film.Play(soundSystem: null);
        Advance(film, milliseconds: 500);
        Assert.True(film.IsPlaying);
        Advance(film, milliseconds: 100);
        Assert.False(film.IsPlaying);
        Advance(film, milliseconds: 100);
        Assert.False(film.IsPlaying);
    }

    [Fact]
    public void AFilmOfAnotherKindIsRefusedAndItsStreamCloses()
    {
        MemoryStream stream = new([1, 2, 3]);
        _ = Assert.Throws<InvalidDataException>(() => new FilmPlayer(stream, _clock));
        Assert.False(stream.CanRead);
    }

    [Fact]
    public void AFrameMakesNoGarbage()
    {
        using FilmPlayer film = new(new MemoryStream(FilmData.Avi(
            [FilmData.KeyFrame, .. Enumerable.Repeat(FilmData.MotionFrame, count: 99)], sound: [])), _clock);
        film.Play(soundSystem: null);
        Advance(film, milliseconds: 700);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 90; i++)
        {
            Advance(film, milliseconds: 100);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(92, film.CurrentFrame);
    }

    private void Advance(FilmPlayer film, double milliseconds)
    {
        _clock.ElapsedMilliseconds += milliseconds;
        film.Update();
    }

    private sealed class StepClock : IClock
    {
        public DateTime Now => DateTime.UnixEpoch;
        public uint TickCount => 0;
        public double ElapsedMilliseconds { get; set; } = 5_000;

        public void WaitMilliseconds(int milliseconds) => throw new NotSupportedException();
    }

    // A sound system whose one stream reports the position the test sets.
    private sealed class FilmSound : SoundSystem, ISoundStream
    {
        public int WrittenLength { get; private set; }
        public bool IsComplete { get; private set; }
        public int FreeLength => 80_000 - WrittenLength;
        public (double Earliest, double Latest) HeardPosition { get; set; } = (-100, -50);
        public bool IsFinished { get; set; }

        public override ISoundStream? OpenStream(in WaveFormat format, int milliseconds) => this;

        public void Write(ReadOnlySpan<byte> data) => WrittenLength += data.Length;

        public void Complete() => IsComplete = true;
    }
}
