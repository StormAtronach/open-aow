using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Platform;

namespace Aow.Game.Tests;

/// <summary>
/// The open and save dialogs remember the last sort button. Name order is the default, directories
/// stay first in both orders, and the choice survives a new settings store over the same file.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class FileDialogSortTests
{
    [Fact]
    public void SortOrderSurvivesReopenDirectoryChangeAndANewSettingsStore()
    {
        WithDialog((dialog, settingsDirectory) =>
        {
            Assert.False(EngineFixture.Engine.Registry.GetFileDialogSortByDate());
            Assert.True(RtlHost.Files.SetCurrentDirectory("one"));
            dialog.FindFiles();
            Assert.Equal(["alpha", "beta", "aaa.asg", "zzz.asg"], Names(dialog.FileList));
            Assert.Equal(Names(dialog.FileList), Names(dialog.SaveList));
            Assert.DoesNotContain("note.txt", collection: Names(dialog.FileList));
            Assert.Equal(-1, dialog.FileList.Selected);

            EngineFixture.Engine.Registry.SetFileDialogSortByDate(true);
            dialog.FileList.Selected = 0;
            dialog.FindFiles();
            Assert.Equal(["alpha", "beta", "zzz.asg", "aaa.asg"], Names(dialog.FileList));
            Assert.Equal("", dialog.DateList.Items[0]);
            Assert.Equal("", dialog.DateList.Items[1]);
            Assert.NotEqual("", dialog.DateList.Items[2]);
            Assert.Equal(-1, dialog.FileList.Selected);

            Assert.True(RtlHost.Files.SetCurrentDirectory("..\\two"));
            dialog.FindFiles();
            Assert.Equal(["gamma", "yyy.asg", "bbb.asg"], Names(dialog.FileList));

            RtlHost.Settings = new JsonSettingsStore(settingsDirectory);
            EngineFixture.Engine.Registry = new GameSettings();
            Assert.True(EngineFixture.Engine.Registry.GetFileDialogSortByDate());
            Assert.True(RtlHost.Files.SetCurrentDirectory("..\\one"));
            dialog.FindFiles();
            Assert.Equal(["alpha", "beta", "zzz.asg", "aaa.asg"], Names(dialog.FileList));
        });
    }

    [Fact]
    public void SortKeepsTheSelectedNameAndNullDatesStayFirst()
    {
        FileTime older = new() { Time = 1 };
        FileTime newer = new() { Time = 2 };
        Assert.Equal(-1, FileDialogWindow.CompareFileDates("beta", "aaa.asg", null, older));
        Assert.Equal(1, FileDialogWindow.CompareFileDates("aaa.asg", "beta", older, null));
        Assert.True(FileDialogWindow.CompareFileDates("beta", "alpha", null, null) > 0);
        Assert.Equal(1, FileDialogWindow.CompareFileDates("aaa.asg", "zzz.asg", older, newer));

        WithDialog((dialog, _) =>
        {
            Assert.True(RtlHost.Files.SetCurrentDirectory("one"));
            dialog.FindFiles();
            dialog.FileList.Selected = dialog.FileList.Items.IndexOf("aaa.asg");
            dialog.SortByDate();
            Assert.Equal("aaa.asg", dialog.FileList.Items[dialog.FileList.Selected]);
            Assert.Equal(3, dialog.FileList.Selected);
            Assert.Equal(dialog.FileList.Selected, dialog.SaveList.Selected);
            Assert.Equal(dialog.FileList.Selected, dialog.DateList.Selected);
            Assert.Equal(["alpha", "beta", "zzz.asg", "aaa.asg"], Names(dialog.FileList));

            dialog.SortByName();
            Assert.Equal("aaa.asg", dialog.FileList.Items[dialog.FileList.Selected]);
            Assert.Equal("aaa.asg", dialog.SaveFileNameEdit.Text);
            Assert.Equal(2, dialog.FileList.Selected);
            Assert.Equal(["alpha", "beta", "aaa.asg", "zzz.asg"], Names(dialog.FileList));
            Assert.Equal(Names(dialog.FileList), Names(dialog.SaveList));
            Assert.Equal(dialog.FileList.Items.Count, dialog.DateList.Items.Count);
            Assert.Equal("", dialog.DateList.Items[0]);
            Assert.Equal("", dialog.DateList.Items[1]);
            Assert.Equal(dialog.FileList.Selected, dialog.SaveList.Selected);
            Assert.Equal(dialog.FileList.Selected, dialog.DateList.Selected);
        });
    }

    [Fact]
    public void AClickAfterANameSortUsesTheClickedFile()
    {
        WithDialog((dialog, _) =>
        {
            Assert.True(RtlHost.Files.SetCurrentDirectory("one"));
            dialog.FindFiles();
            dialog.SortByName();
            dialog.SaveList.Selected = 2;
            dialog.FileLBChange(dialog.SaveList);

            Assert.Equal("aaa.asg", dialog.SaveFileNameEdit.Text);
            Assert.Equal(4, dialog.FileList.Items.Count);
            Assert.Equal(dialog.SaveList.Items.Count, dialog.FileList.Items.Count);
            Assert.Equal(dialog.FileList.Items.Count, dialog.DateList.Items.Count);

            dialog.SortByDate();
            Assert.Equal(dialog.FileList.Items.Count, dialog.SaveList.Items.Count);
            Assert.Equal(dialog.FileList.Items.Count, dialog.DateList.Items.Count);
            Assert.Equal(["alpha", "beta", "zzz.asg", "aaa.asg"], Names(dialog.SaveList));
        });
    }

    [Fact]
    public void MapPickerKeepsNameOrderAndTheFilledMapNameWhenDateIsRemembered()
    {
        WithDialog((dialog, _) =>
        {
            EngineFixture.Engine.Registry.SetFileDialogSortByDate(true);
            dialog.Mode = 2;
            dialog.FileNameEdit.Text = "valley.map";
            dialog.SaveFileNameEdit.Text = "stale.asg";
            Assert.True(RtlHost.Files.SetCurrentDirectory("one"));
            dialog.FindFiles();
            Assert.Equal(["alpha", "beta", "aaa.asg", "zzz.asg"], Names(dialog.FileList));
            Assert.Equal("valley.map", dialog.FileNameEdit.Text);
        });
    }

    private static string[] Names(ListBox list)
    {
        string[] names = new string[list.Items.Count];
        for (int i = 0; i < names.Length; i++)
        {
            names[i] = list.Items[i];
        }

        return names;
    }

    private static void WithDialog(Action<FileDialogWindow, string> body)
    {
        string directory = Path.Combine(Path.GetTempPath(), $"open-aow-sort-{Guid.NewGuid():N}");
        string root = Path.Combine(directory, "root");
        string user = Path.Combine(directory, "user");
        string settingsDirectory = Path.Combine(directory, "settings");
        FileDialogWindow? dialog = null;
        try
        {
            _ = Directory.CreateDirectory(root);
            _ = Directory.CreateDirectory(settingsDirectory);
            WriteTree(user);
            RtlHost.Files = new LayeredFileSystem(root, userDirectory: user);
            RtlHost.Settings = new JsonSettingsStore(settingsDirectory);
            EngineFixture.Engine.Registry = new GameSettings();
            dialog = Dialog();
            dialog.FileDialogWindowCreate();
            body(dialog, settingsDirectory);
        }
        finally
        {
            if (dialog is not null)
            {
                dialog.FileDialogWindowDestroy();
                dialog.FileList.Dispose();
                dialog.SaveList.Dispose();
                dialog.DateList.Dispose();
                dialog.PathEdit.Dispose();
                dialog.SaveFileNameEdit.Dispose();
                dialog.FileNameEdit.Dispose();
                dialog.ScenarioPlayersLabel.Dispose();
                dialog.ScenarioSizeLabel.Dispose();
                dialog.ScenarioTownsLabel.Dispose();
                dialog.SavedPlayersLabel.Dispose();
                dialog.SavedSizeLabel.Dispose();
                dialog.SavedTownsLabel.Dispose();
                dialog.SavedTurnsLabel.Dispose();
                dialog.Dispose();
            }

            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    private static void WriteTree(string user)
    {
        _ = Directory.CreateDirectory(Path.Combine(user, "one", "alpha"));
        _ = Directory.CreateDirectory(Path.Combine(user, "one", "beta"));
        _ = Directory.CreateDirectory(Path.Combine(user, "two", "gamma"));
        Write("one", name: "aaa.asg", stamp: new DateTime(1999, 1, 1, 0, 0, 0, kind: DateTimeKind.Utc));
        Write("one", name: "zzz.asg", stamp: new DateTime(2001, 6, 1, 0, 0, 0, kind: DateTimeKind.Utc));
        Write("one", name: "note.txt", stamp: new DateTime(2002, 1, 1, 0, 0, 0, kind: DateTimeKind.Utc));
        Write("two", name: "bbb.asg", stamp: new DateTime(1999, 1, 1, 0, 0, 0, kind: DateTimeKind.Utc));
        Write("two", name: "yyy.asg", stamp: new DateTime(2001, 6, 1, 0, 0, 0, kind: DateTimeKind.Utc));
        return;

        void Write(string folder, string name, DateTime stamp)
        {
            string path = Path.Combine(user, folder, name);
            File.WriteAllBytes(path, bytes: [1]);
            File.SetLastWriteTimeUtc(path, lastWriteTimeUtc: stamp);
        }
    }

    private static FileDialogWindow Dialog()
    {
        UIContext ui = new(EngineFixture.Engine);
        FileDialogWindow dialog = ui.Add(new FileDialogWindow(ui));
        dialog.Mode = 0;
        // The controls stand alone, without an owner.
        dialog.FileList = new ListBox<FileTime>(null!);
        dialog.SaveList = new ListBox<FileTime>(null!);
        dialog.DateList = new ListBox<FileTime>(null!);
        dialog.PathEdit = new Edit(null);
        dialog.SaveFileNameEdit = new Edit(null);
        dialog.FileNameEdit = new Edit(null);
        dialog.ScenarioPlayersLabel = new Label(null!);
        dialog.ScenarioSizeLabel = new Label(null!);
        dialog.ScenarioTownsLabel = new Label(null!);
        dialog.SavedPlayersLabel = new Label(null!);
        dialog.SavedSizeLabel = new Label(null!);
        dialog.SavedTownsLabel = new Label(null!);
        dialog.SavedTurnsLabel = new Label(null!);
        return dialog;
    }
}
