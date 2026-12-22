#nullable disable warnings

using System.Collections.Immutable;
using Aow.Game.Draw.Images;
using Aow.Game.Layout;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.UI.Windows;
using Aow.Platform;

namespace Aow.Game.Tests;

/// <summary>
/// These cases load the dialogs through the layout session the game uses and drive the wheel on
/// the loaded windows. Image libraries have no files in the test host, so a missing library shows
/// no message and leaves the control without pictures.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class WheelLayoutTests(WheelLayoutTests.Host host) : IClassFixture<WheelLayoutTests.Host>
{
    private readonly Host _host = host;

    public sealed class Host : IDisposable
    {
        private readonly Action<string> _previousMessage = LegacyApplication.MessageHandler;
        private readonly Saved _saved = Saved.Capture();

        internal UIContext UI { get; } = new(EngineFixture.Engine);
        internal SpellBook? Spell { get; } = null;
        internal WorldMap? World { get; } = null;
        internal FileDialogWindow? Files { get; } = null;
        internal RealmWindow? Realm { get; } = null;

        public Host()
        {
            try
            {
                LegacyApplication.MessageHandler = _ => { };
                LayoutSession session = new();
                _ = UI.Load(session, module: new UIGraphics());
                _ = UI.Load(session, module: new UIFonts());
                _ = UI.Load(session, module: new General(UI));
                _ = UI.Load(session, module: new TitleWindow(UI));
                _ = UI.Load(session, module: new UnitBanner(UI));
                Spell = UI.Load(session, module: new SpellBook(UI));
                World = UI.Load(session, module: new WorldMap(UI));
                Files = UI.Load(session, module: new FileDialogWindow(UI));
                Realm = UI.Load(session, module: new RealmWindow(UI));
            }
            catch
            {
                ConstructionUndo.Call(Dispose);
                throw;
            }
            finally
            {
                LegacyApplication.MessageHandler = _previousMessage;
            }
        }

        // The process values the host replaces while it loads the dialogs.
        internal sealed record Saved(
            Action<string> Message,
            string ImagePath,
            List<LibraryImageClass> ImageClasses,
            DelphiStringList? Directories,
            DelphiStringList<FileTime>? FileList,
            DelphiStringList? Drives)
        {
            internal static Saved Capture() => new(
                LegacyApplication.MessageHandler,
                ImagePath: ImageLibraries.BaseImageLibraryPath,
                ImageClasses: ImageLibraries.LibraryImageClasses,
                Directories: FileDialogWindow.Directories,
                FileList: FileDialogWindow.Files,
                Drives: FileDialogWindow.Drives);
        }

        // The windows the host loads, disposed in this order ahead of the statics.
        internal static ImmutableArray<(string Name, Func<UIContext, IDisposable?> Window)> Windows { get; } =
        [
            ("spell book", static ui => ui.SpellBook),
            ("world map", static ui => ui.WorldMap),
            ("file dialog", static ui => ui.FileDialogWindow),
            ("realm", static ui => ui.RealmWindow),
            ("title", static ui => ui.TitleWindow),
            ("unit banner", static ui => ui.UnitBanner),
            ("general", static ui => ui.General),
            ("context", static ui => ui),
        ];

        public void Dispose() => Release(
            [.. Windows.Select(window => (window.Name, (Action)(() => window.Window(UI)?.Dispose())))],
            saved: _saved,
            hook: static _ => { },
            clearImageMark: ClearImageMark);

        // ImageLibraries.Finalize clears the live class list in place. The engine fixture later
        // writes the ImageLib mark back onto the object it snapshotted. Copying the live list
        // first leaves that snapshot populated, and Finalize clears only the copy.
        internal static void ClearImageMark()
        {
            if (ImageLibraries.LibraryImageClasses is { } live)
            {
                ImageLibraries.LibraryImageClasses = [.. live];
            }

            Startup.FinalizeSelected(["ImageLib"]);
        }

        // Each window disposes in its own step, then each static restores in its own step, so a
        // window that throws leaves the other windows and every static to run.
        internal static void Release((string Name, Action Restore)[] windows, Saved saved, Action<string> hook, Action clearImageMark)
            => RestoreSteps.Run(hook, steps: [.. windows, .. StaticSteps(saved, clearImageMark: clearImageMark)]);

        internal static void Restore(Saved saved, Action<string> hook, Action clearImageMark)
            => RestoreSteps.Run(hook, steps: StaticSteps(saved, clearImageMark: clearImageMark));

        // LayoutSession marks ImageLib initialized and replaces the class list. Restoring the
        // previous list while that mark stays set leaves the next startup with the old list and
        // no second initialize. The mark clears first, then the previous list goes back.
        private static (string Name, Action Restore)[] StaticSteps(Saved saved, Action clearImageMark)
        {
            return
            [
                ("image mark", clearImageMark),
                ("image path", () => ImageLibraries.BaseImageLibraryPath = saved.ImagePath),
                ("image classes", () => ImageLibraries.LibraryImageClasses = saved.ImageClasses),
                ("directories", () => FileDialogWindow.Directories = saved.Directories),
                ("files", () => FileDialogWindow.Files = saved.FileList),
                ("drives", () => FileDialogWindow.Drives = saved.Drives),
                ("message", () => LegacyApplication.MessageHandler = saved.Message),
            ];
        }
    }

    // A restore step that throws leaves every later step to run.
    [Theory]
    [InlineData("image mark")]
    [InlineData("image path")]
    [InlineData("image classes")]
    [InlineData("directories")]
    [InlineData("files")]
    [InlineData("drives")]
    [InlineData("message")]
    public void AFailedRestoreStepStillRunsTheOtherSteps(string failingStep)
    {
        Host.Saved saved = Host.Saved.Capture();
        bool markCleared = false;
        try
        {
            LegacyApplication.MessageHandler = _ => { };
            ImageLibraries.BaseImageLibraryPath = "changed";
            ImageLibraries.LibraryImageClasses = [];
            FileDialogWindow.Directories = [];
            FileDialogWindow.Files = [];
            FileDialogWindow.Drives = [];
            _ = Assert.Throws<InvalidOperationException>(() => Host.Restore(
                saved,
                hook: step =>
                {
                    if (step == failingStep)
                    {
                        throw new InvalidOperationException("Restore fails at " + step + ".");
                    }
                },
                clearImageMark: () => markCleared = true));
            Assert.Equal(failingStep != "image mark", actual: markCleared);
            Assert.Equal(failingStep != "image path", actual: saved.ImagePath == ImageLibraries.BaseImageLibraryPath);
            Assert.Equal(failingStep != "image classes", actual: ReferenceEquals(saved.ImageClasses, ImageLibraries.LibraryImageClasses));
            Assert.Equal(failingStep != "directories", actual: ReferenceEquals(saved.Directories, FileDialogWindow.Directories));
            Assert.Equal(failingStep != "files", actual: ReferenceEquals(saved.FileList, FileDialogWindow.Files));
            Assert.Equal(failingStep != "drives", actual: ReferenceEquals(saved.Drives, FileDialogWindow.Drives));
            Assert.Equal(failingStep != "message", actual: ReferenceEquals(saved.Message, LegacyApplication.MessageHandler));
        }
        finally
        {
            Host.Restore(saved, hook: static _ => { }, clearImageMark: static () => { });
        }
    }

    // A window dispose that throws leaves the other windows and every static restore to run.
    [Theory]
    [InlineData("spell book")]
    [InlineData("world map")]
    [InlineData("file dialog")]
    [InlineData("realm")]
    [InlineData("title")]
    [InlineData("unit banner")]
    [InlineData("general")]
    [InlineData("context")]
    public void AFailedWindowDisposeStillRunsTheOtherSteps(string failingWindow)
    {
        Host.Saved saved = Host.Saved.Capture();
        List<string> disposed = [];
        bool markCleared = false;
        try
        {
            ImageLibraries.BaseImageLibraryPath = "changed";
            FileDialogWindow.Drives = [];
            (string Name, Action Restore)[] windows =
            [
                .. Host.Windows.Select(window => (window.Name, (Action)(() =>
                {
                    if (window.Name == failingWindow)
                    {
                        throw new InvalidOperationException("Dispose fails at " + window.Name + ".");
                    }

                    disposed.Add(window.Name);
                }))),
            ];
            _ = Assert.Throws<InvalidOperationException>(() => Host.Release(windows, saved: saved, hook: static _ => { }, clearImageMark: () => markCleared = true));
            Assert.Equal([.. Host.Windows.Select(window => window.Name).Where(name => name != failingWindow)], actual: disposed);
            Assert.True(markCleared);
            Assert.Equal(saved.ImagePath, actual: ImageLibraries.BaseImageLibraryPath);
            Assert.Same(saved.Drives, actual: FileDialogWindow.Drives);
            Assert.Same(saved.Message, actual: LegacyApplication.MessageHandler);
        }
        finally
        {
            Host.Restore(saved, hook: static _ => { }, clearImageMark: static () => { });
        }
    }

    // The engine fixture keeps the class list by reference and writes the ImageLib mark back
    // after this class. Clearing the shared list leaves the next boot with an empty list and
    // the mark set, so FLAGS.ILB fails to load (issue 604).
    [Fact]
    public void ImageMarkClearLeavesASharedClassListPopulated()
    {
        bool mark = Startup.IsUnitInitialized(1);
        List<LibraryImageClass> previous = ImageLibraries.LibraryImageClasses;
        try
        {
            Startup.SetUnitInitialized(1, value: false);
            Startup.InitializeSelected(["ImageLib"]);
            List<LibraryImageClass> shared = ImageLibraries.LibraryImageClasses;
            Assert.NotNull(shared);
            int count = shared.Count;
            Assert.NotEqual(0, count);
            Host.ClearImageMark();
            Assert.Equal(count, shared.Count);
            Assert.False(Startup.IsUnitInitialized(1));
            Assert.NotSame(shared, ImageLibraries.LibraryImageClasses);
            Assert.Empty(ImageLibraries.LibraryImageClasses);
        }
        finally
        {
            ImageLibraries.LibraryImageClasses = previous;
            Startup.SetUnitInitialized(1, value: mark);
        }
    }

    private void Show(Window window)
    {
        _host.Spell.Book.SetVisibleWithoutUpdate(false);
        _host.World.Book.SetVisibleWithoutUpdate(false);
        _host.Files.Window.SetVisibleWithoutUpdate(false);
        _host.Realm.Window.SetVisibleWithoutUpdate(false);
        _host.UI.TitleWindow.MainWindow.SetVisibleWithoutUpdate(false);
        window.SetVisibleWithoutUpdate(true);
    }

    [Fact]
    public void SpellBookTurnsOnePagePerEventAndStopsAtTheEnds()
    {
        Show(_host.Spell.Book);
        SpellBook book = _host.Spell;
        book.Mode = 4;
        book.Page = 0;
        book.PageKind = 0;
        book.PreviousButton.SetVisibleWithoutUpdate(true);
        book.NextButton.SetVisibleWithoutUpdate(true);
        book.PreviousButton.CaptureInput = true;
        book.NextButton.CaptureInput = true;
        book.Book.Animating = false;
        Assert.Same(book.PreviousButton, book.Book.PageBack);
        Assert.Same(book.NextButton, book.Book.PageForward);
        int x = book.Book.WinLeft + 8;
        int y = book.Book.WinTop + 200;
        ShiftStates shift = default;

        Assert.True(_host.UI.General.Manager.CheckMouseWheel(-5, shift, x, y));
        Assert.Equal(1, book.Page);
        Assert.True(_host.UI.General.Manager.CheckMouseWheel(-1, shift, x, y));
        Assert.Equal(2, book.Page);
        book.NextButton.SetVisibleWithoutUpdate(false);
        Assert.False(book.Book.CheckMouseWheel(-1, shift, x, y));
        Assert.Equal(2, book.Page);

        book.PreviousButton.SetVisibleWithoutUpdate(true);
        book.PreviousButton.CaptureInput = true;
        Assert.True(book.Book.CheckMouseWheel(5, shift, x, y));
        Assert.Equal(1, book.Page);
        book.PreviousButton.SetVisibleWithoutUpdate(false);
        Assert.False(book.Book.CheckMouseWheel(1, shift, x, y));
        Assert.Equal(1, book.Page);
    }

    [Fact]
    public void WorldMapBookScrollsALongIntroAndTurnsThePageOverEmptySpace()
    {
        Show(_host.World.Book);
        WorldMap map = _host.World;
        map.BookAction = 0;
        map.BackButton.CaptureInput = true;
        map.NextButton.CaptureInput = true;
        map.LeftPageMemo.Items.Text = $"{new string('a', count: 40)} {new string('b', count: 40)}";
        map.LeftPageScrollBar.SetMaxUnclamped(40);
        map.LeftPageScrollBar.SetNumberVisibleUnclamped(5);
        map.LeftPageScrollBar.SetPositionUnclamped(0);
        map.LeftPageScrollBar.SetVisibleWithoutUpdate(true);
        Assert.Same(map.BackButton, map.Book.PageBack);
        Assert.Same(map.NextButton, map.Book.PageForward);
        int x = map.Book.WinLeft + map.LeftPageMemo.WinLeft + 20;
        int y = map.Book.WinTop + map.LeftPageMemo.WinTop + 40;
        ShiftStates shift = default;

        Assert.True(map.Book.CheckMouseWheel(-3, shift, x, y));
        Assert.Equal(3, map.LeftPageScrollBar.Position);
        Assert.Equal(0, map.BookAction);

        map.LeftPageScrollBar.SetMaxUnclamped(0);
        map.LeftPageScrollBar.SetNumberVisibleUnclamped(1);
        map.LeftPageScrollBar.SetPositionUnclamped(0);
        map.LeftPageScrollBar.SetVisibleWithoutUpdate(false);
        Assert.True(map.Book.CheckMouseWheel(-5, shift, x, y));
        Assert.Equal(0, map.LeftPageScrollBar.Position);
        Assert.Equal(2, map.BookAction);

        map.BookAction = 0;
        map.NextButton.CaptureInput = true;
        int emptyX = map.Book.WinLeft + 300;
        int emptyY = map.Book.WinTop + 20;
        Assert.True(map.Book.CheckMouseWheel(-1, shift, emptyX, emptyY));
        Assert.Equal(2, map.BookAction);
    }

    [Fact]
    public void FileDialogSaveListAndDateListScrollTogether()
    {
        Show(_host.Files.Window);
        FileDialogWindow dialog = _host.Files;
        Assert.Same(dialog.SaveScrollBar, dialog.SaveList.WheelScrollBar);
        Assert.Same(dialog.SaveScrollBar, dialog.DateList.VerticalScrollBar);
        dialog.SaveList.Items.Clear();
        dialog.DateList.Items.Clear();
        for (int i = 0; i < 8; i++)
        {
            _ = dialog.SaveList.Items.Add($"save{i}");
            _ = dialog.DateList.Items.Add($"date{i}");
        }

        dialog.SaveScrollBar.SetPositionUnclamped(0);
        int x = dialog.Window.WinLeft + dialog.SavePanel.WinLeft + dialog.SaveListFrame.WinLeft + dialog.SaveList.WinLeft + 4;
        int y = dialog.Window.WinTop + dialog.SavePanel.WinTop + dialog.SaveListFrame.WinTop + dialog.SaveList.WinTop + 8;
        ShiftStates shift = default;
        Assert.True(dialog.Window.CheckMouseWheel(-1, shift, x, y));
        Assert.Equal(1, dialog.SaveScrollBar.Position);
        Assert.Equal(1, dialog.SaveList.ListOffset);
        dialog.DateList.Update();
        Assert.Equal(1, dialog.DateList.ListOffset);

        int dateX = dialog.Window.WinLeft + dialog.SavePanel.WinLeft + dialog.SaveListFrame.WinLeft + dialog.DateList.WinLeft + 4;
        Assert.True(dialog.Window.CheckMouseWheel(-1, shift, dateX, y));
        Assert.Equal(2, dialog.SaveScrollBar.Position);
        Assert.Equal(2, dialog.SaveList.ListOffset);
        dialog.DateList.Update();
        Assert.Equal(2, dialog.DateList.ListOffset);
    }

    [Fact]
    public void RealmColumnListScrollsTheSharedBar()
    {
        Show(_host.Realm.Window);
        RealmWindow realm = _host.Realm;
        realm.CityPanel.SetVisibleWithoutUpdate(true);
        Assert.Same(realm.CityScrollBar, realm.CityNameList.WheelScrollBar);
        realm.CityNameList.Items.Clear();
        for (int i = 0; i < 12; i++)
        {
            _ = realm.CityNameList.Items.Add($"city{i}");
        }

        realm.CityScrollBar.SetPositionUnclamped(0);
        int x = realm.Window.WinLeft + realm.CityPanel.WinLeft + realm.CityListPanel.WinLeft + realm.CityNameList.WinLeft + 4;
        int y = realm.Window.WinTop + realm.CityPanel.WinTop + realm.CityListPanel.WinTop + realm.CityNameList.WinTop + 8;
        Assert.True(realm.Window.CheckMouseWheel(-1, shift: default, x, y));
        Assert.Equal(1, realm.CityScrollBar.Position);
        Assert.Equal(1, realm.CityNameList.ListOffset);
    }

    [Fact]
    public void MapPickerKeepsNameOrderAndTheFilledMapName()
    {
        Show(_host.Files.Window);
        FileDialogWindow dialog = _host.Files;
        string directory = Path.Combine(Path.GetTempPath(), $"open-aow-map-{Guid.NewGuid():N}");
        string root = Path.Combine(directory, "root");
        string user = Path.Combine(directory, "user");
        string settingsDirectory = Path.Combine(directory, "settings");
        try
        {
            _ = Directory.CreateDirectory(root);
            _ = Directory.CreateDirectory(settingsDirectory);
            _ = Directory.CreateDirectory(Path.Combine(user, "one"));
            string older = Path.Combine(user, "one", "aaa.asg");
            string newer = Path.Combine(user, "one", "zzz.asg");
            File.WriteAllBytes(older, bytes: [1]);
            File.WriteAllBytes(newer, bytes: [1]);
            File.SetLastWriteTimeUtc(older, lastWriteTimeUtc: new DateTime(1999, 1, 1, 0, 0, 0, kind: DateTimeKind.Utc));
            File.SetLastWriteTimeUtc(newer, lastWriteTimeUtc: new DateTime(2001, 6, 1, 0, 0, 0, kind: DateTimeKind.Utc));
            _ = Directory.CreateDirectory(Path.Combine(user, "one", "alpha"));
            RtlHost.Files = new LayeredFileSystem(root, userDirectory: user);
            RtlHost.Settings = new JsonSettingsStore(settingsDirectory);
            EngineFixture.Engine.Registry = new GameSettings();
            EngineFixture.Engine.Registry.SetFileDialogSortByDate(true);
            dialog.Mode = 2;
            dialog.FileNameEdit.Text = "valley.map";
            dialog.SaveFileNameEdit.Text = "stale.asg";
            Assert.True(RtlHost.Files.SetCurrentDirectory("one"));
            dialog.FindFiles();
            Assert.Equal(["alpha", "aaa.asg", "zzz.asg"], Names(dialog.FileList));
            Assert.Equal("valley.map", dialog.FileNameEdit.Text);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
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
}
