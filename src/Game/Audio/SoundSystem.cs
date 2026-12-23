// Translated from Sound.pas.
using Aow.Rtl;

namespace Aow.Game.Audio;

// FRefCount, FStatus. The abstract sound system. GetName is a class function
// (RegisterSoundSystem calls it on the class)
public class SoundSystem : IDisposable
{
    // Sound.pas:115
    protected internal virtual SampleClass SampleClass() => throw AbstractErrorException.Create("Abstract Error");

    // Sound.pas:116
    protected internal virtual SampleDataClass SampleDataClass() => throw AbstractErrorException.Create("Abstract Error");

    // Sound.pas:117
    protected internal virtual bool Activate(in SoundSettings settings) => throw AbstractErrorException.Create("Abstract Error");

    // Sound.pas:118
    protected internal virtual bool Deactivate() => throw AbstractErrorException.Create("Abstract Error");

    // Sound.pas:119
    protected internal virtual void Process() => throw AbstractErrorException.Create("Abstract Error");

    // Sound.pas:120
    public virtual int MusicVolume => throw AbstractErrorException.Create("Abstract Error");

    // Sound.pas:121
    protected internal virtual int GetSfxVolume() => throw AbstractErrorException.Create("Abstract Error");

    // Sound.pas:122
    protected internal virtual bool GetPlayingSong() => throw AbstractErrorException.Create("Abstract Error");

    // Sound.pas:123
    protected internal virtual string GetPlayingSongFileName() => throw AbstractErrorException.Create("Abstract Error");

    // Sound.pas:124
    public virtual bool SfxEnabled => throw AbstractErrorException.Create("Abstract Error");

    // Sound.pas:125
    public virtual bool MusicEnabled => throw AbstractErrorException.Create("Abstract Error");

    // Sound.pas:130
    public virtual bool SetSfxEnabled(bool enabled) => throw AbstractErrorException.Create("Abstract Error");

    // Sound.pas:131
    public virtual bool SetMusicEnabled(bool enabled) => throw AbstractErrorException.Create("Abstract Error");

    // Sound.pas:132
    public virtual bool SetSoundSettings(in SoundSettings settings) => throw AbstractErrorException.Create("Abstract Error");

    // Sound.pas:133
    public virtual SoundSettings SoundSettings => throw AbstractErrorException.Create("Abstract Error");

    // Sound.pas:134
    public virtual bool FadeMusicVolume(int volume, int speed) => throw AbstractErrorException.Create("Abstract Error");

    // Sound.pas:135
    public virtual bool SetMusicVolume(int volume) => throw AbstractErrorException.Create("Abstract Error");

    // Sound.pas:136
    public virtual bool FadeSfxVolume(int volume, int speed) => throw AbstractErrorException.Create("Abstract Error");

    // Sound.pas:137
    public virtual bool SetSfxVolume(int volume) => throw AbstractErrorException.Create("Abstract Error");

    // Sound.pas:138
    public virtual bool PlaySong(string fileName) => throw AbstractErrorException.Create("Abstract Error");

    // Sound.pas:139
    public virtual bool PlaySong(string fileName, int fadeOut, int fadeIn, bool loop) => throw AbstractErrorException.Create("Abstract Error");

    // Sound.pas:141
    public virtual bool StopSong() => throw AbstractErrorException.Create("Abstract Error");

    // Sound.pas:142
    public virtual SongStatus BackupSongStatus() => throw AbstractErrorException.Create("Abstract Error");

    // Sound.pas:143
    public virtual bool RestoreSongStatus(SongStatus status) => throw AbstractErrorException.Create("Abstract Error");

    /// <summary>Opens a sound that the caller writes while it plays, with room for a length of sound. The
    /// result is null when the system has no output or does not play the format. It plays at the
    /// volume of the music, now and after a change, and is silent while the music is off (deviations.md
    /// section 118).</summary>
    public virtual ISoundStream? OpenStream(in WaveFormat format, int milliseconds) => null;

    // Set by Dispose. The audio device is released once.
    public bool IsDisposed { get; private set; }

    // Sound.pas:1158
    public virtual void Dispose()
    {
        if (IsDisposed)
        {
            return;
        }

        IsDisposed = true;
        if (Status.Contains(SoundSystemStatuses.Activated))
        {
            _ = Deactivate();
        }
    }

    public SoundSystemStatuses Status { get; protected set; }
    public int SfxVolume => GetSfxVolume();
    public bool PlayingSong => GetPlayingSong();
    public string PlayingSongFileName => GetPlayingSongFileName();

}
