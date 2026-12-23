using System.Buffers.Binary;
using Aow.Game.Audio;

namespace Aow.Platform;

/// <summary>Sound the mixer plays while the game writes it. It plays at the volume of the music
/// (deviations.md section 118). Every member takes the lock of the mixer.</summary>
public sealed class SoundStream : ISoundStream
{
    private readonly AudioMixer _mixer;
    private readonly WaveFormat _format;

    // A ring of sample frames. The two counts only grow, and the ring index is the rest of a division.
    private readonly float[] _samples;
    private readonly int _capacity;
    private long _writtenFrames;
    private double _position;
    private bool _isComplete;

    /// <summary>Opens the stream on the mixer with room for <paramref name="milliseconds"/> of sound.</summary>
    public SoundStream(AudioMixer mixer, in WaveFormat format, int milliseconds)
    {
        if (!CanPlay(format))
        {
            throw new InvalidDataException("Unsupported or invalid WAVE format.");
        }

        _mixer = mixer;
        _format = format;
        _capacity = checked((int)((long)format.SamplesPerSecond * milliseconds / 1_000));
        _samples = new float[checked(_capacity * format.Channels)];
        lock (mixer.Sync)
        {
            mixer.AddStream(this);
        }
    }

    /// <summary>The formats a stream takes: PCM in one or two channels of 8 or 16 bits.</summary>
    public static bool CanPlay(in WaveFormat format)
        => format is { FormatTag: 1, Channels: 1 or 2, BitsPerSample: 8 or 16, SamplesPerSecond: >= 1_000 and <= 192_000 }
            && format.BlockAlign == format.Channels * format.BitsPerSample / 8;

    public int FreeLength
    {
        get
        {
            lock (_mixer.Sync)
            {
                return FreeFrames * _format.BlockAlign;
            }
        }
    }

    // The bounds assume an output that takes one mixer block of 50 ms at a time and holds two of them: the one
    // that plays and the one that waits behind it. SdlAudioOutput asks the device for that size. A device that
    // takes smaller parts, as WASAPI can, plays sooner, and then the position lies up to 80 ms behind the sound.
    public (double Earliest, double Latest) HeardPosition
    {
        get
        {
            lock (_mixer.Sync)
            {
                double taken = _position * 1_000 / _format.SamplesPerSecond;
                return (taken - (2 * AudioMixer.BlockMilliseconds), taken - AudioMixer.BlockMilliseconds);
            }
        }
    }

    public bool IsFinished
    {
        get
        {
            lock (_mixer.Sync)
            {
                return _isComplete && _position >= _writtenFrames;
            }
        }
    }

    // The frame under the position stays in the ring, since the next sample starts from it.
    private int FreeFrames => _capacity - (int)(_writtenFrames - Math.Min((long)_position, _writtenFrames));

    public void Write(ReadOnlySpan<byte> data)
    {
        lock (_mixer.Sync)
        {
            int frames = data.Length / _format.BlockAlign;
            if (data.Length % _format.BlockAlign != 0 || frames > FreeFrames)
            {
                throw new ArgumentException("The sound does not fit the stream.", paramName: nameof(data));
            }

            int channels = _format.Channels;
            int sampleLength = _format.BitsPerSample / 8;
            for (int frame = 0; frame < frames; frame++)
            {
                int target = (int)(_writtenFrames % _capacity) * channels;
                for (int channel = 0; channel < channels; channel++)
                {
                    _samples[target + channel] = sampleLength == 1
                        ? (data[0] - 128) / 128f
                        : BinaryPrimitives.ReadInt16LittleEndian(data) / 32_768f;
                    data = data[sampleLength..];
                }

                _writtenFrames++;
            }
        }
    }

    public void Complete()
    {
        lock (_mixer.Sync)
        {
            _isComplete = true;
        }
    }

    public void Dispose()
    {
        lock (_mixer.Sync)
        {
            _mixer.RemoveStream(this);
        }
    }

    // Adds the next sound to a stereo block. The mixer calls it with its lock held. When the game is late
    // the position waits, so the sound goes on where it stopped. A silent stream moves on as well, since the
    // film follows its position.
    internal void Mix(Span<float> block, int rate, float volume)
    {
        double step = (double)_format.SamplesPerSecond / rate;
        int channels = _format.Channels;
        for (int i = 0; i < block.Length; i += 2)
        {
            long current = (long)_position;
            long next = current + 1;
            if (next >= _writtenFrames)
            {
                if (!_isComplete || current >= _writtenFrames)
                {
                    return;
                }

                next = current;
            }

            float fraction = (float)(_position - current);
            int from = (int)(current % _capacity) * channels;
            int to = (int)(next % _capacity) * channels;
            block[i] += volume * float.Lerp(_samples[from], _samples[to], amount: fraction);
            block[i + 1] += volume * float.Lerp(_samples[from + channels - 1], _samples[to + channels - 1], amount: fraction);
            _position += step;
        }
    }
}
