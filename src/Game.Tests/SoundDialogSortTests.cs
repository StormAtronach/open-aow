using System.Reflection;
using System.Text;
using Aow.Game.Audio;
using Aow.Game.UI.Dialogs;
using Aow.Platform;

namespace Aow.Game.Tests;

/// <summary>Song rows sort by title and keep file-name order when titles are equal.</summary>
[Collection("Engine")]
[EngineState]
public sealed class SoundDialogSortTests
{
    [Fact]
    public void EqualTitlesKeepFileNameOrder()
    {
        (string[] titles, string[] files) = FindSongs(("a.it", "Same song"), ("b.it", "Same song"));

        Assert.Equal(["Same song", "Same song"], titles);
        Assert.Equal([@"Songs\a.it", @"Songs\b.it"], files);
    }

    [Fact]
    public void UnequalTitlesSortByTitleBeforeFileName()
    {
        (string[] titles, string[] files) = FindSongs(("a.it", "Zebra"), ("b.it", "Alpha"));

        Assert.Equal(["Alpha", "Zebra"], titles);
        Assert.Equal([@"Songs\b.it", @"Songs\a.it"], files);
    }

    private static (string[] Titles, string[] Files) FindSongs(params (string Name, string Title)[] songs)
    {
        string directory = Path.Combine(Path.GetTempPath(), $"open-aow-songs-{Guid.NewGuid():N}");
        string root = Path.Combine(directory, "root");
        string user = Path.Combine(directory, "user");
        string songDirectory = Path.Combine(user, "Songs");
        IFileSystem previousFiles = RtlHost.Files;
        string previousStartup = EngineFixture.Engine.StartupDirectory;
        string previousSoundPath = AudioHost.BaseSoundEnginePath;
        SoundDialog? dialog = null;
        try
        {
            _ = Directory.CreateDirectory(root);
            _ = Directory.CreateDirectory(songDirectory);
            foreach ((string name, string title) in songs)
            {
                WriteSong(Path.Combine(songDirectory, name), title);
            }

            RtlHost.Files = new LayeredFileSystem(root, userDirectory: user);
            EngineFixture.Engine.StartupDirectory = root + Path.DirectorySeparatorChar;
            AudioHost.BaseSoundEnginePath = EngineFixture.Engine.StartupDirectory;
            using UIContext ui = new(EngineFixture.Engine);
            using Component owner = new();
            dialog = ui.Add(new SoundDialog(ui));
            DialogControls.Fill(dialog, owner);
            dialog.SoundDialogCreate();

            dialog.FindFiles();

            string[] titles = new string[dialog.SongList.Items.Count];
            for (int i = 0; i < titles.Length; i++)
            {
                titles[i] = dialog.SongList.Items[i];
            }

            FieldInfo field = typeof(SoundDialog).GetField("_songFiles", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("The song file list is missing.");
            DelphiStringList songFiles = (DelphiStringList)field.GetValue(dialog)!;
            string[] files = new string[songFiles.Count];
            for (int i = 0; i < files.Length; i++)
            {
                files[i] = songFiles[i];
            }

            return (titles, files);
        }
        finally
        {
            dialog?.SoundDialogDestroy();
            dialog?.Dispose();
            RtlHost.Files = previousFiles;
            EngineFixture.Engine.StartupDirectory = previousStartup;
            AudioHost.BaseSoundEnginePath = previousSoundPath;
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    private static void WriteSong(string path, string title)
    {
        byte[] image = new byte[32];
        Encoding.ASCII.GetBytes("IMPM").CopyTo(image, index: 0);
        Encoding.ASCII.GetBytes(title).CopyTo(image, index: 4);
        File.WriteAllBytes(path, bytes: image);
    }
}
