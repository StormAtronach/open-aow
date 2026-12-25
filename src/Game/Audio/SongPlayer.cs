// Translated from Sound.pas.
using Aow.Rtl;

namespace Aow.Game.Audio;

// _currentSong, _status, _songs, _songNames, _currentIndex, OnSongChange, _backup (Pause),
// FPauseCount. Plays the songs in turn (Update starts the next one)
public sealed class SongPlayer
{
    private NotifyEvent<SongPlayer>? _songChange;
    private HashSet<string>? _droppedSongs;
    private bool _readingSongs;
    private bool _noMusic;

    internal void SetSongChangeHandler(NotifyEvent<SongPlayer> handler) => _songChange = handler;

    private SongStatus? _backup;
    private int _pauseCount;

    // Sound.pas:870
    internal void SetSongs(DelphiStringList value) => Songs.Assign(value);

    // Sound.pas:875
    internal void SongsChanged(object sender)
    {
        // A nested call returns. The tail runs once, after the sweep.
        if (_readingSongs)
        {
            return;
        }

        SongList.ReadSongs(Songs, names: SongNames, reported: ref _droppedSongs, reading: ref _readingSongs);

        if (Status.Contains(Statuses.Playing))
        {
            if (Songs.Count != 0)
            {
                if (CurrentIndex != -1)
                {
                    int count = Songs.Count;
                    if (CurrentIndex >= count || Songs[CurrentIndex] != CurrentSong)
                    {
                        CurrentIndex = Songs.IndexOf(CurrentSong);
                        if (CurrentIndex == -1)
                        {
                            CurrentSong = "";
                        }
                    }
                }

                if (CurrentIndex == -1 && !Status.Contains(Statuses.Paused))
                {
                    _ = Play(0);
                }
            }
            else
            {
                _ = (AudioHost.SoundSystem?.StopSong());

                CurrentIndex = -1;
                CurrentSong = "";
            }
        }
    }

    // Sound.pas:854
    public SongPlayer()
    {
        Songs = new DelphiStringList
        {
            OnChange = SongsChanged
        };
        SongNames = [];
        CurrentIndex = -1;
    }

    // Sound.pas:909
    // { Called every tick (ProcessSound): starts the next song when the last one has ended. }
    public void Update()
    {
        if (AudioHost.SoundSystem is not null && Status.Contains(Statuses.Playing) && !Status.Contains(Statuses.Paused) && !AudioHost.SoundSystem.PlayingSong && AudioHost.SoundSystem.MusicEnabled)
        {
            int next = CurrentIndex + 1;
            _ = Play(next < Songs.Count ? next : 0);
        }
    }

    // Sound.pas:924
    public bool Play(int index, int fadeOut, int fadeIn) => PlayRound(index, fadeOut: fadeOut, fadeIn: fadeIn);

    // Sound.pas:947
    public bool Play(int index) => PlayRound(index, fadeOut: 2, fadeIn: 0);

    // deviations.md section 114. Each list entry gets one attempt before a failed round stops.
    private bool PlayRound(int index, int fadeOut, int fadeIn)
    {
        SoundSystem? sound = AudioHost.SoundSystem;
        if (sound is null || index < 0 || index >= Songs.Count)
        {
            // An empty list has nothing to play. The line is remembered on this player.
            if (sound is not null && Songs.Count == 0 && !_noMusic)
            {
                _noMusic = true;
                HostLog.Warning(RtlHost.Logger, text: "The song list has no music.");
            }

            return false;
        }

        Status |= Statuses.Playing;
        int count = Songs.Count;
        for (int attempt = 0; attempt < count; attempt++)
        {
            int candidate = (index + attempt) % count;
            if (!sound.PlaySong(Songs[candidate], fadeOut: fadeOut, fadeIn: fadeIn, loop: false))
            {
                continue;
            }

            CurrentIndex = candidate;
            CurrentSong = Songs[candidate];
            _songChange?.Invoke(this);
            return true;
        }

        CurrentSong = "";
        CurrentIndex = -1;
        Status &= ~Statuses.Playing;
        return false;
    }

    // Sound.pas:970
    public bool Stop(bool stopMusic)
    {
        bool result;
        if (AudioHost.SoundSystem is not null)
        {
            result = stopMusic && AudioHost.SoundSystem.StopSong();

            Status &= ~Statuses.Playing;
        }
        else
        {
            return false;
        }

        return result;
    }

    // Sound.pas:985
    // { Pauses count; the first one saves the song position. }
    public bool Pause(bool stopMusic)
    {
        if (_pauseCount == 0)
        {
            if (_backup is not null)
            {
            }

            _backup = AudioPlayback.BackupSongStatus();
            Status |= Statuses.Paused;
            if (stopMusic)
            {
                // The original reads the sound system without a test. The only caller passes false.
                _ = AudioHost.SoundSystem!.StopSong();
            }
        }

        _pauseCount += 1;
        return true;
    }

    // Sound.pas:1000
    public bool Resume()
    {
        _pauseCount -= 1;
        if (_pauseCount == 0)
        {
            if (_backup is not null)
            {
                CurrentIndex = Songs.IndexOf(_backup.FileName);
                _ = CurrentIndex == -1 ? Play(0) : SongStatus.RestoreSongStatus(_backup);
                _backup = null;
            }

            Status &= ~Statuses.Paused;
        }

        return true;
    }

    public string CurrentSong { get; private set; } = "";
    public Statuses Status { get; private set; }
    public DelphiStringList Songs { get; }
    public DelphiStringList SongNames { get; }
    public int CurrentIndex { get; private set; }

    [Flags]
    public enum Statuses : byte
    {
        None = 0,
        Playing = 1 << 0,
        Paused = 1 << 1,
    }
}
