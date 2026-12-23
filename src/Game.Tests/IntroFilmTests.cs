using System.Diagnostics;
using System.Security.Cryptography;
using Aow.Game.Draw;
using Aow.Game.UI.Dialogs;
using Aow.Game.Video;
using Aow.Platform;
using Xunit.Abstractions;

namespace Aow.Game.Tests;

/// <summary>The intro film of the installed game (issue 49). The scene test runs in its own process, so
/// the engine of its form stays off the shared fixture.</summary>
public sealed class IntroFilmTests(ITestOutputHelper output)
{
    private const string Film = "Images/Scenes/Intro.avi";

    [InstalledFact(Film)]
    public void TheFilmDecodesAsFFmpegDoes()
    {
        using AviFile file = new(File.OpenRead(Path.Combine(InstalledGamePaths.Root, "Images", "Scenes", "Intro.avi")));
        Assert.Equal(new AviFile.VideoFormat(Width: 640, Height: 480, Codec: AviFile.Id("IV32"u8), FramesPerSecond: 15), file.Video);
        Assert.Equal(2_033, file.FrameCount);
        Assert.Equal(new Audio.WaveFormat(FormatTag: 1, Channels: 2, SamplesPerSecond: 22_050, BlockAlign: 4, BitsPerSample: 16), file.Sound);

        Indeo3Decoder decoder = new(file.Video.Width, file.Video.Height);
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        // The planes of FFmpeg's decoder have the same values, doubled. The sums are of its planes.
        foreach ((int frame, string sum) in new[] { (0, "4f43c19ac6de720c9404de923b2bd4df"), (640, "4c04994ba3abe4784de3f7c3416f6653"), (1_440, "e791efe1e1194b27951182af75b04972") })
        {
            Assert.True(decoder.Decode(file.ReadFrame(frame)));
            AddRows(decoder.LumaRow, count: 480);
            AddRows(decoder.BlueRow, count: 120);
            AddRows(decoder.RedRow, count: 120);
            Assert.Equal(sum, Convert.ToHexStringLower(hash.GetHashAndReset()));
        }

        void AddRows(Func<int, ReadOnlySpan<byte>> row, int count)
        {
            for (int y = 0; y < count; y++)
            {
                byte[] doubled = row(y).ToArray();
                foreach (ref byte value in doubled.AsSpan())
                {
                    value <<= 1;
                }

                hash.AppendData(doubled);
            }
        }
    }

    [InstalledCreateFact]
    public Task TheIntroPlaysAndEachSkipLeadsToTheTitle() => Isolated(nameof(TheIntroPlaysAndEachSkipLeadsToTheTitle), body: PlayIntro);

    private static void PlayIntro()
    {
        DirectoryInfo user = Directory.CreateTempSubdirectory("openaow-i49-");
        WarningLogger log = new();
        using IDisposable logging = log.Isolate();
        try
        {
            FilmHost host = new(InstalledSave.Root, files: new HidingFiles(new LayeredFileSystem(InstalledSave.Root, userDirectory: user.FullName)));
            RtlHost.InstallHost(host);
            HeadlessDisplayHost display = new(user.FullName, width: 800, height: 600) { CaptureWhen = static () => false };
            using MainForm form = MainForm.Create(display, mute: true, audioOutput: false, playIntro: true);
            IntroScene intro = form.UI.IntroScene;
            TitleScene title = form.UI.TitleScene;
            Assert.True(intro.Window.Visible);
            Assert.False(title.Window.Visible);

            // The picture is black in the lead time. After it the film lies in the middle of the larger surface.
            RunFrame(form);
            Assert.Equal(0, LitPixels(form, area: new Rect(80, 60, 720, 540)));
            host.Milliseconds += 10_500;
            RunFrame(form);
            Assert.InRange(LitPixels(form, area: new Rect(80, 60, 720, 540)), low: 10_000, high: 640 * 480);
            Assert.Equal(0, LitPixels(form, area: new Rect(0, 0, 800, 60)));
            Assert.Equal(0, LitPixels(form, area: new Rect(0, 60, 80, 540)));

            // Only Escape, the space bar and the mouse skip the film.
            form.KeyDown('A', shift: default);
            form.KeyDown(13, shift: default);
            RunFrame(form);
            Assert.True(intro.Window.Visible);
            Action[] skips =
            [
                () => form.KeyDown(27, shift: default),
                () => form.KeyDown(32, shift: default),
                () => form.MouseDown(MouseButton.Left, shift: default, x: 10, y: 10),
                () => form.MouseDown(MouseButton.Right, shift: default, x: 10, y: 10),
                () =>
                {
                    // The frame that draws past the end stops the film, and the next one leaves the scene.
                    host.Milliseconds += 200_000;
                    RunFrame(form);
                }
            ];
            foreach (Action skip in skips)
            {
                skip();
                RunFrame(form);
                Assert.False(intro.Window.Visible);
                Assert.True(title.Window.Visible);
                title.Window.Visible = false;
                intro.Execute();
                Assert.True(intro.Window.Visible);
            }

            form.KeyDown(27, shift: default);
            title.Window.Visible = false;

            // In full screen with resolution switches the film has the whole surface, and the title takes its
            // own size again.
            host.Settings.Write(@"\Software\Triumph Studios\Age of Wonders\Video\Allow Resolution Switches", value: true);
            display.DesktopSize = (2_560, 1_440);
            display.Fullscreen = true;
            intro.Execute();
            Assert.Equal((640, 480), (form.Display.BackSurfaceWidth, form.Display.BackSurfaceHeight));
            form.KeyDown(27, shift: default);
            Assert.Equal((853, 480), (form.Display.BackSurfaceWidth, form.Display.BackSurfaceHeight));
            title.Window.Visible = false;
            Assert.DoesNotContain(log.Texts, static text => text.Contains("film", comparisonType: StringComparison.Ordinal));

            // A game without the file goes on to the title and says so once.
            HidingFiles.IsFilmHidden = true;
            intro.Execute();
            Assert.False(intro.Window.Visible);
            Assert.True(title.Window.Visible);
            _ = Assert.Single(log.Texts, static text => text.Contains("The intro film is skipped", comparisonType: StringComparison.Ordinal));
        }
        finally
        {
            user.Delete(recursive: true);
        }
    }

    private static void RunFrame(MainForm form) => form.Run((int)form.Display.PresentedFrames + 1);

    private static int LitPixels(MainForm form, Rect area)
    {
        LockedSurface surface = default;
        Surface back = Assert.IsAssignableFrom<Surface>(form.DisplayController.GetSurface(1));
        Assert.True(back.Lock(ref surface).IsSuccess());
        int count = 0;
        for (int y = area.Top; y < area.Bottom; y++)
        {
            for (int x = area.Left; x < area.Right; x++)
            {
                count += surface.View().UInt16((y * surface.Pitch) + (x * 2)) != 0 ? 1 : 0;
            }
        }

        _ = back.Unlock();
        return count;
    }

    private async Task Isolated(string name, Action body)
    {
        if (Environment.GetEnvironmentVariable("AOW_I49_CASE") == name)
        {
            body();
            return;
        }

        ProcessStartInfo start = new("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("vstest");
        start.ArgumentList.Add(typeof(IntroFilmTests).Assembly.Location);
        start.ArgumentList.Add($"/TestCaseFilter:FullyQualifiedName~{nameof(IntroFilmTests)}.{name}");
        start.ArgumentList.Add("/logger:console;verbosity=detailed");
        start.Environment["AOW_I49_CASE"] = name;
        using Process process = Process.Start(start)!;
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(240));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        string text = await stdout + await stderr;
        output.WriteLine(text);
        Assert.True(process.ExitCode == 0, userMessage: text);
    }

    private sealed class HidingFiles(IFileSystem inner) : DelegatingFileSystem(inner)
    {
        public static bool IsFilmHidden { get; set; }

        public override Stream Open(string path, FileOpenMode mode)
            => IsFilmHidden && path.EndsWith("INTRO.AVI", comparisonType: StringComparison.Ordinal) ? throw new FileNotFoundException(path) : base.Open(path, mode);
    }

    private sealed class FilmHost(string gameRoot, IFileSystem files) : IRtlHost, IDialogService, IClock
    {
        public double Milliseconds { get; set; }
        public IFileSystem Files => files;
        public IDialogService Dialogs => this;
        public IClock Clock => this;
        public ISettingsStore Settings { get; } = new MemorySettingsStore();
        public string ExecutableName { get; } = files.ExpandPath(Path.Combine(gameRoot, "AoW.exe"));
        public string GameRoot { get; } = gameRoot;
        public DateTime Now => new(year: 2020, month: 1, day: 2, hour: 3, minute: 4, second: 5, kind: DateTimeKind.Utc);
        public uint TickCount => 0;
        public double ElapsedMilliseconds => Milliseconds;

        public void WaitMilliseconds(int milliseconds) => ArgumentOutOfRangeException.ThrowIfNegative(milliseconds);
        public int Show(DialogRequest request) => request.DefaultResult;
    }
}
