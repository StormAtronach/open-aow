using Aow.Game.Audio;

namespace Aow.Game.Tests;

/// <summary>
/// A song that fails to open is not tried again on the next frame. The next try waits for the
/// song list to change, and that try is one open.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class SongRetryTests
{
    [Fact]
    public void AMissingSongIsNotOpenedOnEveryFrame()
    {
        SilentSongs songs = new();
        SoundSystem? previousSoundSystem = AudioHost.SoundSystem;
        string previousBase = AudioHost.BaseSoundEnginePath;
        string missingSongPath = Path.Combine(EngineFixture.Root, "missing.mod");
        string otherSongPath = Path.Combine(EngineFixture.Root, "other.mod");
        File.WriteAllBytes(missingSongPath, bytes: []);
        File.WriteAllBytes(otherSongPath, bytes: []);
        try
        {
            AudioHost.SoundSystem = songs;
            AudioHost.BaseSoundEnginePath = EngineFixture.Root + Path.DirectorySeparatorChar;
            SongPlayer player = new();
            _ = player.Songs.Add("missing.mod");
            Assert.Equal(0, songs.Opens);
            Assert.False(player.Play(0));
            Assert.Equal(1, songs.Opens);
            Assert.False(player.Status.Contains(SongPlayer.Statuses.Playing));
            player.Update();
            player.Update();
            Assert.Equal(1, songs.Opens);
            _ = player.Songs.Add("other.mod");
            Assert.Equal(2, songs.Opens);
            player.Update();
            Assert.Equal(2, songs.Opens);
        }
        finally
        {
            AudioHost.SoundSystem = previousSoundSystem;
            AudioHost.BaseSoundEnginePath = previousBase;
            if (File.Exists(missingSongPath))
            {
                File.Delete(missingSongPath);
            }

            if (File.Exists(otherSongPath))
            {
                File.Delete(otherSongPath);
            }
        }
    }

    private sealed class SilentSongs : SoundSystem
    {
        public int Opens { get; private set; }

        public override bool MusicEnabled => true;

        protected internal override bool GetPlayingSong() => false;

        public override bool PlaySong(string fileName, int fadeOut, int fadeIn, bool loop)
        {
            _ = fileName;
            _ = fadeOut;
            _ = fadeIn;
            _ = loop;
            Opens++;
            return false;
        }
    }
}
