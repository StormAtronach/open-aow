using Aow.Game.Audio;

namespace Aow.Game.Tests;

// Issue 623 (docs/specs/deviations.md section 275). A sound system or a sample that fails to end does not stay,
// and the next sound plays.
[Collection("Engine")]
[EngineState]
public sealed class HeldAudio623Tests
{
    private const string Failure = "The sound failed.";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASoundSystemThatDoesNotStartIsNotKept(bool isThrowing)
    {
        using AudioState state = new();
        ProbeSystem system = state.Register(new ProbeSystem { IsStartRefused = !isThrowing, IsStartFailing = isThrowing });

        bool isStarted = true;
        Exception? error = Record.Exception(() => isStarted = AudioPlayback.InitializeSoundSystem("Probe", settings: default));

        Assert.Equal(isThrowing ? Failure : null, error?.Message);
        Assert.Equal(isThrowing, actual: isStarted);
        Assert.Null(AudioHost.SoundSystem);
        Assert.True(system.IsDisposed);
        AssertNextSoundPlays(state);
    }

    [Fact]
    public void ASoundSystemThatFailsToEndIsNotKept()
    {
        using AudioState state = new();
        ProbeSystem system = state.Register(new ProbeSystem { IsEndFailing = true });
        Assert.True(AudioPlayback.InitializeSoundSystem("Probe", settings: default));
        Assert.NotNull(AudioPlayback.PlaySample("first"));

        Assert.Equal(Failure, Assert.Throws<InvalidOperationException>(AudioPlayback.ReleaseSoundSystem).Message);

        Assert.Null(AudioHost.SoundSystem);
        Assert.True(system.IsDisposed);
        Assert.Equal(0, AudioPlayback.SamplesActive());
        Assert.Equal(0, AudioPlayback.SamplesLoaded());
        AssertNextSoundPlays(state);
    }

    [Fact]
    public void ASampleWhoseCallbackFailsLeavesTheList()
    {
        using AudioState state = new();
        _ = state.Register(new ProbeSystem());
        Assert.True(AudioPlayback.InitializeSoundSystem("Probe", settings: default));
        Sample sample = AudioPlayback.PlaySample("first")!;
        int callCount = 0;
        sample.SetCallbackHandler((_, _) =>
        {
            callCount += 1;
            throw new InvalidOperationException(Failure);
        });

        Assert.Equal(Failure, Assert.Throws<InvalidOperationException>(AudioPlayback.ProcessSound).Message);
        AudioPlayback.ProcessSound();

        Assert.Equal(1, callCount);
        Assert.Equal(0, AudioPlayback.SamplesActive());
        Assert.Equal(0, AudioPlayback.SamplesLoaded());
        AssertNextSoundPlays(state);
    }

    private static void AssertNextSoundPlays(AudioState state)
    {
        ProbeSystem next = state.Register(new ProbeSystem());
        Assert.True(AudioPlayback.InitializeSoundSystem("Probe", settings: default));
        Assert.Same(next, AudioHost.SoundSystem);
        Assert.NotNull(AudioPlayback.PlaySample("next"));
        Assert.Equal(1, AudioPlayback.SamplesActive());
        AudioPlayback.ProcessSound();
        Assert.Equal(0, AudioPlayback.SamplesActive());
        AudioPlayback.ReleaseSoundSystem();
    }

    // The audio host with lists of its own.
    private sealed class AudioState : IDisposable
    {
        private readonly SoundSystem? _system = AudioHost.SoundSystem;
        private readonly SoundSystemList? _systems = AudioHost.SoundSystems;
        private readonly SampleList? _samples = AudioHost.SampleList;
        private readonly SampleDataList? _sampleData = AudioHost.SampleDataList;
        private readonly SongPlayer? _songPlayer = AudioHost.SongPlayer;

        public AudioState()
        {
            AudioHost.SoundSystem = null;
            AudioHost.SoundSystems = [];
            AudioHost.SampleList = [];
            AudioHost.SampleDataList = [];
            AudioHost.SongPlayer = null;
        }

        // The next InitializeSoundSystem takes this system.
        public ProbeSystem Register(ProbeSystem system)
        {
            AudioHost.SoundSystems = [];
            NullSoundSystem.RegisterSoundSystem(new SoundSystemClass("Probe", create: () => system));
            return system;
        }

        public void Dispose()
        {
            AudioHost.SoundSystem = _system;
            AudioHost.SoundSystems = _systems;
            AudioHost.SampleList = _samples;
            AudioHost.SampleDataList = _sampleData;
            AudioHost.SongPlayer = _songPlayer;
        }
    }

    private sealed class ProbeSystem : SoundSystem
    {
        private static readonly SampleClass s_samples = new("ProbeSample", create: ProbeSample.CreateProbe);

        public bool IsStartRefused { get; init; }

        public bool IsStartFailing { get; init; }

        public bool IsEndFailing { get; init; }

        public override bool SfxEnabled => true;

        protected internal override SampleClass SampleClass() => s_samples;

        protected internal override SampleDataClass SampleDataClass() => SampleData.Descriptor;

        protected internal override bool Activate(in SoundSettings settings)
        {
            Status = SoundSystemStatuses.Activated;
            return IsStartFailing ? throw new InvalidOperationException(Failure) : !IsStartRefused;
        }

        protected internal override bool Deactivate()
        {
            Status = default;
            return IsEndFailing ? throw new InvalidOperationException(Failure) : true;
        }

        protected internal override void Process()
        {
        }
    }

    // A sample that ends at its first update.
    private sealed class ProbeSample : Sample
    {
        private ProbeSample(ConstructionContext context, SampleData sampleData) : base(context, sampleData)
        {
        }

        public override bool Looped { get => false; set => throw new NotSupportedException(); }

        public static Sample CreateProbe(SampleData data) => ConstructionContext.Create(data, static (context, sampleData) => new ProbeSample(context, sampleData: sampleData));
    }
}
