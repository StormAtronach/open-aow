using Aow.Game.Audio;

namespace Aow.Game.Tests;

/// <summary>deviations.md section 114. Failures skip within one round, and a full failed round stops.</summary>
[Collection("Engine")]
[EngineState]
public sealed class SongRetryTests
{
    [Fact]
    public void AFailedSongSkipsToTheNextSong()
    {
        using SongState state = new();
        SelectiveSongs songs = new(failures: ["bad.mod"]);
        state.Install(songs);
        SongPlayer player = new();
        _ = player.Songs.Add("bad.mod");
        _ = player.Songs.Add("good.mod");

        Assert.True(player.Play(0));
        Assert.Equal(["bad.mod", "good.mod"], songs.Opened);
        Assert.Equal("good.mod", player.CurrentSong);
        Assert.Equal(1, player.CurrentIndex);
        Assert.True(player.Status.Contains(SongPlayer.Statuses.Playing));
    }

    [Fact]
    public void OneFullFailedRoundStopsWithoutRetryingOnUpdate()
    {
        using SongState state = new();
        SelectiveSongs songs = new(failures: ["first.mod", "second.mod"]);
        state.Install(songs);
        SongPlayer player = new();
        _ = player.Songs.Add("first.mod");
        _ = player.Songs.Add("second.mod");

        Assert.False(player.Play(0));
        Assert.Equal(["first.mod", "second.mod"], songs.Opened);
        Assert.False(player.Status.Contains(SongPlayer.Statuses.Playing));
        player.Update();
        player.Update();
        Assert.Equal(2, songs.Opened.Count);
    }

    [Fact]
    public void AListChangeAfterStopDoesNotRestartAStoredFailure()
    {
        using SongState state = new();
        SelectiveSongs songs = new(failures: ["bad.mod"]);
        state.Install(songs);
        SongPlayer player = new();
        _ = player.Songs.Add("bad.mod");
        Assert.False(player.Play(0));
        _ = Assert.Single(songs.Opened);
        Assert.False(player.Stop(stopMusic: false));

        _ = player.Songs.Add("good.mod");

        _ = Assert.Single(songs.Opened);
        Assert.False(player.Status.Contains(SongPlayer.Statuses.Playing));
    }

    private sealed class SongState : IDisposable
    {
        private readonly SoundSystem? _system = AudioHost.SoundSystem;
        private readonly string _basePath = AudioHost.BaseSoundEnginePath;
        private readonly IFileSystem _files = RtlHost.Files;
        private readonly string _directory = Directory.CreateTempSubdirectory("openaow-songs-").FullName;

        internal SongState()
        {
            AudioHost.BaseSoundEnginePath = _directory + Path.DirectorySeparatorChar;
            RtlHost.Files = new PhysicalFileSystem();
            foreach (string name in new[] { "bad.mod", "good.mod", "first.mod", "second.mod" })
            {
                File.WriteAllBytes(Path.Combine(_directory, name), bytes: []);
            }
        }

        internal void Install(SelectiveSongs songs) => AudioHost.SoundSystem = songs;

        public void Dispose()
        {
            AudioHost.SoundSystem = _system;
            AudioHost.BaseSoundEnginePath = _basePath;
            RtlHost.Files = _files;
            Directory.Delete(_directory, recursive: true);
        }
    }

    private sealed class SelectiveSongs : SoundSystem
    {
        private readonly HashSet<string> _failures;

        internal SelectiveSongs(string[] failures) => _failures = [with(failures, StringComparer.Ordinal)];

        internal List<string> Opened { get; } = [];
        public override bool MusicEnabled => true;

        protected internal override bool GetPlayingSong() => false;

        public override bool PlaySong(string fileName, int fadeOut, int fadeIn, bool loop)
        {
            Opened.Add(fileName);
            return !_failures.Contains(fileName);
        }
    }
}
