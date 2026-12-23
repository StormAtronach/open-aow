using System.Runtime.InteropServices;
using Aow.Game.Audio;
using Aow.Platform;

namespace Aow.Game.Tests;

/// <summary>The sound of a film in the mixer, without an output device (issue 49).</summary>
public sealed class SoundStreamTests
{
    private static readonly WaveFormat s_stereo = new(FormatTag: 1, Channels: 2, SamplesPerSecond: 1_000, BlockAlign: 4, BitsPerSample: 16);

    [Fact]
    public void TheStreamPlaysAtTheRateOfTheMixer()
    {
        using AudioMixer mixer = new() { Rate = 2_000 };
        using SoundStream stream = new(mixer, format: s_stereo, milliseconds: 1_000);
        stream.Write(Samples((8_192, -8_192), (16_384, -16_384), (0, 0)));
        float[] output = new float[12];
        mixer.Render(output);
        // Two output samples for one of the film, and the second one lies between its neighbors. The last
        // sample waits for the one behind it.
        Assert.Equal([0.25f, -0.25f, 0.375f, -0.375f, 0.5f, -0.5f, 0.25f, -0.25f, 0, 0, 0, 0], output);
    }

    // deviations.md section 118. The effects volume has no part in it.
    [Fact]
    public void TheStreamFollowsTheMusicVolumeWhileItPlays()
    {
        SdlSoundSystem system = new();
        using AudioMixer mixer = system.Mixer;
        // One render is one block, and a volume takes effect with the next block.
        mixer.Rate = 1_000;
        using SoundStream stream = new(mixer, format: s_stereo, milliseconds: 1_000);
        stream.Write(Samples([.. Enumerable.Repeat<(short, short)>((16_384, -8_192), count: 1_000)]));
        Assert.True(system.SetSfxVolume(0));

        Assert.True(system.SetMusicVolume(100));
        AssertBlock(0.5f);
        Assert.True(system.SetMusicVolume(50));
        AssertBlock(0.5f * 64 / 127);
        Assert.True(system.SetMusicVolume(0));
        AssertBlock(0);
        Assert.True(system.SetMusicVolume(100));
        Assert.True(system.SetMusicEnabled(false));
        AssertBlock(0);
        // The silent blocks took their sound too, so the film kept its time.
        Assert.Equal((100, 150), stream.HeardPosition);
        Assert.True(system.SetMusicEnabled(true));
        AssertBlock(0.5f);

        void AssertBlock(float left)
        {
            float[] output = new float[2 * AudioMixer.BlockMilliseconds];
            mixer.Render(output);
            for (int i = 0; i < output.Length; i += 2)
            {
                Assert.Equal(left, output[i], tolerance: 1e-6f);
                Assert.Equal(-left / 2, output[i + 1], tolerance: 1e-6f);
            }
        }
    }

    [Fact]
    public void ALateWriterFindsTheSoundWhereItStopped()
    {
        using AudioMixer mixer = new() { Rate = 1_000 };
        using SoundStream stream = new(mixer, format: s_stereo, milliseconds: 4);
        float[] output = new float[8];
        // More sound than the ring holds goes through it in parts.
        for (int i = 0; i < 10; i++)
        {
            stream.Write(Samples((8_192, 0), (16_384, 0)));
            mixer.Render(output);
            Assert.Equal(i == 0 ? [0.25f, 0, 0, 0] : [0.5f, 0, 0.25f, 0], output[..4]);
            Assert.Equal([0, 0, 0, 0], output[4..]);
        }

        Assert.False(stream.IsFinished);
        stream.Complete();
        mixer.Render(output);
        Assert.Equal([0.5f, 0, 0, 0], output[..4]);
        Assert.True(stream.IsFinished);
    }

    [Fact]
    public void TheHeardPositionLiesTwoBlocksBehindTheMixer()
    {
        using AudioMixer mixer = new() { Rate = 1_000 };
        using SoundStream stream = new(mixer, format: s_stereo, milliseconds: 1_000);
        Assert.Equal((-100, -50), stream.HeardPosition);
        Assert.Equal(4_000, stream.FreeLength);
        stream.Write(new byte[2_000]);
        Assert.Equal(2_000, stream.FreeLength);
        mixer.Render(new float[2 * 150]);
        Assert.Equal((50, 100), stream.HeardPosition);
        Assert.Equal(2_600, stream.FreeLength);
        _ = Assert.Throws<ArgumentException>(() => stream.Write(new byte[2_604]));
    }

    [Fact]
    public void ADisposedStreamIsSilent()
    {
        using AudioMixer mixer = new() { Rate = 1_000 };
        SoundStream stream = new(mixer, format: s_stereo, milliseconds: 1_000);
        stream.Write(Samples((16_384, 16_384), (16_384, 16_384)));
        stream.Dispose();
        float[] output = new float[2];
        mixer.Render(output);
        Assert.Equal([0, 0], output);
    }

    [Theory]
    [InlineData(2, 2, 4, 16)]
    [InlineData(1, 3, 6, 16)]
    [InlineData(1, 2, 2, 16)]
    [InlineData(1, 1, 3, 24)]
    public void OtherFormatsAreRefused(ushort formatTag, ushort channels, ushort blockAlign, ushort bitsPerSample)
    {
        using AudioMixer mixer = new();
        WaveFormat format = new(formatTag, channels, SamplesPerSecond: 22_050, blockAlign, bitsPerSample);
        Assert.False(SoundStream.CanPlay(format));
        _ = Assert.Throws<InvalidDataException>(() => new SoundStream(mixer, format, milliseconds: 100));
    }

    private static byte[] Samples(params (short Left, short Right)[] frames)
        => MemoryMarshal.AsBytes(frames.SelectMany(static frame => new[] { frame.Left, frame.Right }).ToArray()).ToArray();
}
