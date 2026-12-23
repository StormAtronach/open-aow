using System.Buffers.Binary;
using Aow.Game.Audio;
using Aow.Game.Video;

namespace Aow.Game.Tests;

/// <summary>The AVI reader over a film made in memory (issue 49).</summary>
public sealed class AviFileTests
{
    private static readonly byte[] s_sound = [.. Enumerable.Range(0, count: 48).Select(static value => (byte)value)];

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void TheFramesAndTheSoundAreFound(bool hasIndex, bool countsFromFile)
    {
        using AviFile file = Open(FilmData.Avi([FilmData.KeyFrame, FilmData.MotionFrame, []], s_sound, hasIndex, countsFromFile));
        Assert.Equal(new AviFile.VideoFormat(Width: 16, Height: 16, Codec: AviFile.Id("IV32"u8), FramesPerSecond: 10), file.Video);
        Assert.Equal(new WaveFormat(FormatTag: 1, Channels: 1, SamplesPerSecond: 8_000, BlockAlign: 2, BitsPerSample: 16), file.Sound);
        Assert.Equal(3, file.FrameCount);
        Assert.Equal(FilmData.MotionFrame, file.ReadFrame(1).ToArray());
        Assert.Equal(FilmData.KeyFrame, file.ReadFrame(0).ToArray());
        Assert.Empty(file.ReadFrame(2).ToArray());
        Assert.Equal(0, file.KeyFrameBefore(2));
        Assert.Equal(s_sound.Length, file.SoundLength);
    }

    [Fact]
    public void SoundIsReadAcrossItsParts()
    {
        using AviFile file = Open(FilmData.Avi([FilmData.KeyFrame, FilmData.MotionFrame, FilmData.MotionFrame], s_sound));
        byte[] data = new byte[20];
        Assert.Equal(20, file.ReadSound(10, data));
        Assert.Equal(s_sound[10..30], data);
        Assert.Equal(18, file.ReadSound(30, data));
        Assert.Equal(s_sound[30..], data[..18]);
        Assert.Equal(0, file.ReadSound(48, data));
        Assert.Equal(20, file.ReadSound(0, data));
        Assert.Equal(s_sound[..20], data);
    }

    [Fact]
    public void ACutFileKeepsItsWholeFrames()
    {
        byte[] film = FilmData.Avi([FilmData.KeyFrame, FilmData.MotionFrame, FilmData.MotionFrame], s_sound, hasIndex: false);
        // The end of the last frame and all of its sound are gone.
        using AviFile file = Open(film[..^30]);
        Assert.Equal(3, file.FrameCount);
        Assert.Equal(FilmData.MotionFrame, file.ReadFrame(1).ToArray());
        Assert.True(file.ReadFrame(2).Length < FilmData.MotionFrame.Length);
    }

    // Every cut and every changed length either gives a film whose parts are inside the file, or an error the player handles.
    [Fact]
    public void DamagedFilesEndWithAKnownError()
    {
        byte[] film = FilmData.Avi([FilmData.KeyFrame, FilmData.MotionFrame], s_sound);
        for (int length = 0; length < film.Length; length++)
        {
            ReadAll(film[..length]);
        }

        for (int offset = 0; offset + 4 <= film.Length; offset += 2)
        {
            foreach (uint value in new[] { 0u, 1u, 0x7FFF_FFFFu, 0x8000_0000u, 0xFFFF_FFFFu })
            {
                byte[] damaged = [.. film];
                BinaryPrimitives.WriteUInt32LittleEndian(damaged.AsSpan(offset), value);
                ReadAll(damaged);
            }
        }
    }

    [Fact]
    public void AFileOfAnotherKindIsRefused()
        => Assert.Throws<InvalidDataException>(() => Open([.. "RIFF"u8, 4, 0, 0, 0, .. "WAVE"u8]));

    private static AviFile Open(byte[] film) => new(new MemoryStream(film));

    private static void ReadAll(byte[] film)
    {
        try
        {
            using AviFile file = Open(film);
            for (int frame = 0; frame < file.FrameCount; frame++)
            {
                _ = file.ReadFrame(frame);
            }

            _ = file.ReadSound(0, data: new byte[256]);
        }
        catch (Exception error) when (error is InvalidDataException or IOException)
        {
        }
    }
}
