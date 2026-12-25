namespace Aow.Platform;

// The audio thread owns PCM positions and ramps. Game objects stay on the main thread.
public sealed class AudioMixer : IDisposable
{
    /// <summary>The length of the blocks the mixer renders and the device takes.</summary>
    public const int BlockMilliseconds = 50;

    public object Sync { get; } = new();

    public sealed class Voice(WaveData wave)
    {
        public WaveData Wave { get; } = wave;

        public double Position { get; set; }
        public float Volume { get; set; } = 1;
        public float Pan { get; set; }
        public bool Loop { get; set; }
        public bool Playing { get; set; } = true;
    }

    public sealed class Ramp
    {
        public float Value { get; private set; } = 127;

        private float _target, _step;
        private int _remaining;

        public void Set(float target, int speed)
        {
            _target = target;
            _remaining = Math.Clamp(speed, 0, 100);
            if (_remaining == 0)
            {
                Value = target;
            }
            else
            {
                _step = (_target - Value) / _remaining;
            }
        }

        public void Tick()
        {
            if (_remaining > 0)
            {
                Value += _step;
                if (--_remaining == 0)
                {
                    Value = _target;
                }
            }
        }
    }

    private readonly List<Voice> _voices = [];
    private readonly List<SoundStream> _streams = [];

    public Ramp MusicGain { get; } = new();
    public Ramp SfxGain { get; } = new();
    public int Rate { get; set; } = 44100;
    public int VoiceLimit { get; set; } = 16;
    public long RenderedFrames { get; private set; }
    public bool MusicEnabled { get; set; } = true;
    public bool SfxEnabled { get; set; } = true;
    public TrackerSong? Song { get; private set; }
    public bool SongEnded { get; private set; }

    public void ReplaceSong(TrackerSong? song)
    {
        TrackerSong? previous = Song;
        Song = song;
        SongEnded = false;
        previous?.Dispose();
    }

    public Voice? Play(WaveData data)
    {
        _ = _voices.RemoveAll(existing => !existing.Playing);
        if (_voices.Count >= VoiceLimit || data.Frames == 0)
        {
            return null;
        }

        Voice voice = new(data);
        _voices.Add(voice);
        return voice;
    }

    public void StopVoices()
    {
        foreach (Voice voice in _voices)
        {
            voice.Playing = false;
        }

        _voices.Clear();
    }

    internal void AddStream(SoundStream stream) => _streams.Add(stream);

    internal void RemoveStream(SoundStream stream) => _streams.Remove(stream);

    // One ramp _step per 50 ms mixer block, independent of SDL callback size.
    private int _blockRemaining;

    public void Render(Span<float> output)
    {
        if (output.Length % 2 != 0)
        {
            throw new ArgumentException("Expected stereo output.");
        }

        lock (Sync)
        {
            RenderedFrames += output.Length / 2;
            output.Clear();
            while (!output.IsEmpty)
            {
                if (_blockRemaining == 0)
                {
                    MusicGain.Tick();
                    SfxGain.Tick();
                    _blockRemaining = Math.Max(1, Rate / 20);
                }
                int frames = Math.Min(_blockRemaining, output.Length / 2);
                Span<float> block = output[..(frames * 2)];
                if (Song is not null && !SongEnded)
                {
                    int read = Song.Render(Rate, stereo: block);
                    if (read < frames)
                    {
                        block[(read * 2)..].Clear();
                        SongEnded = true;
                    }
                }
                float music = MusicEnabled ? MusicGain.Value / 127 : 0;
                for (int i = 0; i < block.Length; i++)
                {
                    block[i] *= music;
                }

                foreach (Voice voice in _voices)
                {
                    if (!voice.Playing)
                    {
                        continue;
                    }

                    WaveData wave = voice.Wave;
                    double step = (double)wave.SampleRate / Rate;
                    float gain = SfxEnabled ? voice.Volume * SfxGain.Value / 127 : 0;
                    float left = gain * (voice.Pan > 0 ? 1 - voice.Pan : 1);
                    float right = gain * (voice.Pan < 0 ? 1 + voice.Pan : 1);
                    for (int frame = 0; frame < frames; frame++)
                    {
                        if (voice.Position >= wave.Frames)
                        {
                            if (voice.Loop)
                            {
                                voice.Position %= wave.Frames;
                            }
                            else
                            {
                                voice.Playing = false;
                                break;
                            }
                        }
                        int sourceFrame = (int)voice.Position;
                        int nextSourceFrame = sourceFrame + 1 < wave.Frames ? sourceFrame + 1 : voice.Loop ? 0 : sourceFrame;
                        float fraction = (float)(voice.Position - sourceFrame);
                        float At(int channel) => (wave.Samples[(sourceFrame * wave.Channels) + channel] * (1 - fraction)) + (wave.Samples[(nextSourceFrame * wave.Channels) + channel] * fraction);
                        block[frame * 2] += At(0) * left;
                        block[(frame * 2) + 1] += At(wave.Channels - 1) * right;
                        voice.Position += step;
                    }
                    if (!voice.Loop && voice.Position >= wave.Frames)
                    {
                        voice.Playing = false;
                    }
                }
                foreach (SoundStream stream in _streams)
                {
                    stream.Mix(block, Rate, volume: music);
                }

                for (int i = 0; i < block.Length; i++)
                {
                    block[i] = Math.Clamp(block[i], -1, 1);
                }

                _blockRemaining -= frames;
                output = output[(frames * 2)..];
            }
        }
    }

    public void Dispose()
    {
        lock (Sync)
        {
            ReplaceSong(null);
            StopVoices();
            _streams.Clear();
        }
    }
}
