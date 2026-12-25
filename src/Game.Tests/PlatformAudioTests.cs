using System.Reflection;
using Aow.Game.Audio;
using Aow.Platform;

namespace Aow.Game.Tests;

[Collection("Engine")]
[EngineState]
public sealed class PlatformAudioTests
{
    // deviations.md section 115.
    [Fact]
    public void SfxVolumeRoundTripsThroughGalaxyMasterScale()
    {
        using AudioState state = new();
        SdlSoundSystem backend = Activate();
        foreach ((int setting, int expected) in new[] { (0, 0), (50, 50), (100, 100) })
        {
            Assert.True(backend.SetSfxVolume(setting));
            Assert.Equal(expected, backend.SfxVolume);
        }
    }

    [TrackerLibraryFact]
    [TrackerLibraryGuard]
    public void BackupKeepsModuleSpeedAndRestoreSeeksOrder()
    {
        using AudioState state = new(useInstall: true);
        SdlSoundSystem backend = Activate();
        Assert.True(backend.PlaySong("Songs\\TITLE.IT"));
        PropertyInfo speed = typeof(TrackerSong).GetProperty("Speed") ?? throw new InvalidOperationException("TrackerSong has no playback speed.");
        int currentSpeed = (int)(speed.GetValue(backend.Mixer.Song) ?? 0);
        backend.Mixer.Song!.Order = 1;
        SongStatus saved = backend.BackupSongStatus();
        Assert.Equal(currentSpeed, saved.GetType().GetProperty("Speed")?.GetValue(saved));
        _ = backend.StopSong();
        Assert.True(backend.RestoreSongStatus(saved));
        Assert.Equal(1, backend.Mixer.Song!.Order);
    }

    [TrackerLibraryFact]
    [TrackerLibraryGuard]
    public void ARejectedOrderDoesNotFailLaterInTheMixerCallback()
    {
        using TrackerSong song = TrackerSong.Load(File.ReadAllBytes(Path.Combine(InstalledSave.Root, "Songs", "TITLE.IT")))
            ?? throw new InvalidOperationException(TrackerSong.LastError);
        Exception? settingError = Record.Exception(() => song.Order = int.MaxValue);
        if (settingError is not null)
        {
            _ = Assert.IsType<InvalidDataException>(settingError);
            return;
        }

        Exception? callbackError = Record.Exception(() => _ = song.Render(44100, stereo: new float[256]));
        Assert.Null(callbackError);
    }

    [TrackerLibraryFact]
    [TrackerLibraryGuard]
    public void ARejectedRepeatCountDoesNotLeaveAStickyCallbackError()
    {
        using TrackerSong song = TrackerSong.Load(File.ReadAllBytes(Path.Combine(InstalledSave.Root, "Songs", "TITLE.IT")))
            ?? throw new InvalidOperationException(TrackerSong.LastError);
        FieldInfo moduleField = typeof(TrackerSong).GetField("_module", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The module handle is missing.");
        MethodInfo setRepeat = typeof(TrackerSong).GetMethod("SetRepeat", bindingAttr: BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The repeat-count binding is missing.");
        nint module = (nint)(moduleField.GetValue(song) ?? 0);
        int result = (int)(setRepeat.Invoke(null, parameters: [module, -2]) ?? 0);
        Exception? callbackError = Record.Exception(() => _ = song.Render(44100, stereo: new float[256]));
        Assert.True(result != 0 || callbackError is null, userMessage: $"A rejected repeat count left the callback error: {callbackError}");
    }

    [Theory]
    [InlineData("short.it", "Ti")]
    [InlineData("short.s3m", "Sc")]
    public void AShortModuleTitleUsesTheAvailableBytes(string name, string expected)
    {
        using ProbeRoot probe = new();
        string previousBase = AudioHost.BaseSoundEnginePath;
        IFileSystem previousFiles = RtlHost.Files;
        try
        {
            AudioHost.BaseSoundEnginePath = probe.Root + Path.DirectorySeparatorChar;
            RtlHost.Files = new PhysicalFileSystem();
            File.WriteAllBytes(Path.Combine(probe.Root, name), bytes: name.EndsWith(".it", comparisonType: StringComparison.OrdinalIgnoreCase)
                ? [.. "IMPM"u8, .. "Ti"u8]
                : [.. "Sc"u8]);
            Assert.Equal(expected, AudioPlayback.GetSongName(name));
        }
        finally
        {
            AudioHost.BaseSoundEnginePath = previousBase;
            RtlHost.Files = previousFiles;
        }
    }

    [Fact]
    public void AWaveWithSloppyOuterAndDataLengthsDecodesItsCompleteSamples()
    {
        using MemoryStream wave = new();
        using (BinaryWriter writer = new(wave, encoding: System.Text.Encoding.ASCII, leaveOpen: true))
        {
            writer.Write("RIFF"u8);
            writer.Write(uint.MaxValue);
            writer.Write("WAVE"u8);
            writer.Write("fmt "u8);
            writer.Write(16);
            writer.Write((ushort)1);
            writer.Write((ushort)1);
            writer.Write(16_000);
            writer.Write(16_000);
            writer.Write((ushort)1);
            writer.Write((ushort)8);
            writer.Write("data"u8);
            writer.Write(uint.MaxValue);
            writer.Write((byte)0);
            writer.Write((byte)128);
            writer.Write((byte)255);
        }

        wave.Position = 0;
        WaveData decoded = WaveData.Read(wave);
        Assert.Equal(16_000, decoded.SampleRate);
        Assert.Equal(3, decoded.Frames);
        Assert.Equal(-1f, decoded.Samples[0]);
        Assert.Equal(0f, decoded.Samples[1]);
        Assert.Equal(127 / 128f, decoded.Samples[2]);
    }

    private static SdlSoundSystem Activate()
    {
        Assert.True(AudioPlayback.InitializeSoundSystem("SDL", settings: new SoundSettings
        {
            SampleRate = 8_000,
            SampleVoices = 1,
            MusicEnabled = true,
            SfxEnabled = true,
        }));
        return Assert.IsType<SdlSoundSystem>(AudioHost.SoundSystem);
    }

    private sealed class AudioState : IDisposable
    {
        private readonly SoundSystem? _system = AudioHost.SoundSystem;
        private readonly SoundSystemList? _systems = AudioHost.SoundSystems;
        private readonly string _basePath = AudioHost.BaseSoundEnginePath;
        private readonly IFileSystem _files = RtlHost.Files;

        internal AudioState(bool useInstall = false)
        {
            AudioHost.SoundSystem = null;
            AudioHost.SoundSystems = [];
            AudioHost.BaseSoundEnginePath = useInstall ? InstalledSave.Root + Path.DirectorySeparatorChar : "";
            RtlHost.Files = new PhysicalFileSystem();
            SdlSoundSystem.Install(mute: true, audioOutput: false);
        }

        public void Dispose()
        {
            AudioPlayback.ReleaseSoundSystem();
            AudioHost.SoundSystem = _system;
            AudioHost.SoundSystems = _systems;
            AudioHost.BaseSoundEnginePath = _basePath;
            RtlHost.Files = _files;
        }
    }

    private sealed class ProbeRoot : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("openaow-audio-");

        internal string Root => _directory.FullName;

        public void Dispose() => _directory.Delete(recursive: true);
    }
}
