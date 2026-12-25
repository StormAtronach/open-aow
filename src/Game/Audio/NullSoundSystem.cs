namespace Aow.Game.Audio;

public sealed class NullSoundSystem : SoundSystem
{
    private SoundSettings _settings;
    private int _musicVolume, _sfxVolume;
    private bool _musicEnabled, _sfxEnabled;
    private string _song = "";

    // A host that runs twice in one process finds the system registered by its first run.
    public static void Install()
    {
        if (AudioHost.SoundSystemsOrNull?.Find(Name) is null)
        {
            RegisterSoundSystem(Descriptor);
        }
        _ = AudioPlayback.InitializeSoundSystem("Galaxy", settings: default);
    }

    public static string Name => "Galaxy";
    public static SoundSystemClass Descriptor { get; } = new("Galaxy", static () => new NullSoundSystem());
    public static SampleClass Samples { get; } = new("NullSample", NullSample.Create);

    protected internal override SampleClass SampleClass() => Samples;
    protected internal override SampleDataClass SampleDataClass() => SampleData.Descriptor;

    protected internal override bool Activate(in SoundSettings settings)
    {
        _settings = settings;
        Status = SoundSystemStatuses.Activated;
        return true;
    }

    protected internal override bool Deactivate()
    {
        Status = default;
        return true;
    }

    protected internal override void Process()
    {
        for (int i = AudioHost.SampleList.Count - 1; i >= 0; i--)
        {
            // The list holds only live samples.
            AudioHost.SampleList[i]!.Update();
        }
    }

    public override int MusicVolume => _musicVolume;

    protected internal override int GetSfxVolume() => _sfxVolume;
    protected internal override bool GetPlayingSong() => _song.Length != 0;
    protected internal override string GetPlayingSongFileName() => _song;

    public override bool SfxEnabled => _sfxEnabled;
    public override bool MusicEnabled => _musicEnabled;

    public override bool SetSfxEnabled(bool enabled)
    {
        _sfxEnabled = enabled;
        return true;
    }

    public override bool SetMusicEnabled(bool enabled)
    {
        _musicEnabled = enabled;
        return true;
    }

    public override bool SetSoundSettings(in SoundSettings settings)
    {
        _settings = settings;
        return true;
    }

    public override SoundSettings SoundSettings => _settings;

    public override bool FadeMusicVolume(int volume, int speed) => SetMusicVolume(volume);

    public override bool SetMusicVolume(int volume)
    {
        _musicVolume = volume;
        return true;
    }

    public override bool FadeSfxVolume(int volume, int speed) => SetSfxVolume(volume);

    public override bool SetSfxVolume(int volume)
    {
        _sfxVolume = volume;
        return true;
    }

    public override bool PlaySong(string fileName)
    {
        _song = fileName;
        return true;
    }

    public override bool PlaySong(string fileName, int fadeOut, int fadeIn, bool loop) => PlaySong(fileName);

    public override bool StopSong()
    {
        _song = "";
        return true;
    }

    public override SongStatus BackupSongStatus() => new() { FileName = _song };

    public override bool RestoreSongStatus(SongStatus status)
    {
        _song = status.FileName;
        return true;
    }

    internal static void RegisterSoundSystem(SoundSystemClass soundSystemClass)
    {
        AudioHost.SoundSystems ??= [];
        string name = soundSystemClass.Name;
        if (AudioHost.SoundSystems.Find(name) is null)
        {
            _ = AudioHost.SoundSystems.Add(soundSystemClass);
            return;
        }
        throw new InvalidOperationException($"Sound System with name: {soundSystemClass.Name} already registered");
    }
}
