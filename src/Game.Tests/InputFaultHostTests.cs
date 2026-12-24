using System.Diagnostics;
using Aow.Game.Host;
using Aow.Game.World.Map;
using Aow.Platform;
using Xunit.Abstractions;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 528. A refused command line name is a missing file. A frame exception marks the fault
/// without a second message. A mouse release that throws still clears the selection rectangle.
/// Each case runs in its own process so the form's engine stays off the shared fixture.
/// </summary>
public sealed class InputFaultHostTests(ITestOutputHelper output)
{
    [InstalledCreateFact]
    public Task ARefusedCommandLineNameIsAMissingFile() => Isolated(nameof(ARefusedCommandLineNameIsAMissingFile), body: CommandLine);

    [InstalledCreateFact]
    public Task ANewFrameExceptionMarksTheFaultWithoutAPostmortem() => Isolated(nameof(ANewFrameExceptionMarksTheFaultWithoutAPostmortem), body: NewFrame);

    [InstalledCreateFact]
    public Task ANewFrameMessageThatThrowsStillMarksTheFault() => Isolated(nameof(ANewFrameMessageThatThrowsStillMarksTheFault), body: NewFrameMessage);

    [InstalledCreateFact]
    public Task AThrowingMouseUpClearsTheSelectionRectangle() => Isolated(nameof(AThrowingMouseUpClearsTheSelectionRectangle), body: MouseUp);

    private async Task Isolated(string name, Action body)
    {
        if (Environment.GetEnvironmentVariable("AOW_FOLD528_CASE") != name)
        {
            ProcessStartInfo start = new("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add("vstest");
            start.ArgumentList.Add(typeof(InputFaultHostTests).Assembly.Location);
            start.ArgumentList.Add($"/TestCaseFilter:FullyQualifiedName~{nameof(InputFaultHostTests)}.{name}");
            start.ArgumentList.Add("/logger:console;verbosity=detailed");
            start.Environment["AOW_FOLD528_CASE"] = name;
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

            string log = await stdout + await stderr;
            output.WriteLine(log);
            Assert.True(process.ExitCode == 0, userMessage: log);
            return;
        }

        body();
    }

    private static void CommandLine()
    {
        Play(argument: "ab:c", body: static _ => Assert.NotEqual(2, GameHost.DeferredSetupAction));
        LayeredFileSystem files = (LayeredFileSystem)RtlHost.Files;
        char letter = files.VirtualDrive[0] == 'E' ? 'F' : 'E';
        Play(argument: $"{letter}:\\missing.asg", body: static _ => Assert.NotEqual(2, GameHost.DeferredSetupAction));
    }

    private static void NewFrame()
    {
        using IDisposable isolation = InputFault.IsolateForTests();
        int writes = 0;
        InputFault.WritePostmortem = () =>
        {
            writes++;
            return "Postmortem-frame.oasg";
        };
        List<string> shown = [];
        Play(argument: "", body: form =>
        {
            // InstallHost replaces the message handler, so the catch's text is recorded after that.
            LegacyApplication.MessageHandler = shown.Add;
            StrategicMap map = form.UI.Engine.CreateEngineObject<StrategicMap>(StrategicMap.ClassId, owner: form.UI.Engine);
            form.UI.Engine.StrategicMap = map;
            map.FrameStarted += (_, _) => throw new InvalidOperationException("frame");
            Exception? escaped = Record.Exception(() => form.DisplayUpdateFrame(form, displayController: form.WinDisplayController, surfaceType: 0));
            Assert.Contains(shown, text => text.Contains("Exception during AoWHSMap.NewFrame", comparisonType: StringComparison.Ordinal));
            Assert.Equal(0, writes);
            Assert.True(InputFault.StateUnknown);
            Assert.Null(escaped);
        });
    }

    private static void NewFrameMessage()
    {
        using IDisposable isolation = InputFault.IsolateForTests();
        Play(argument: "", body: form =>
        {
            LegacyApplication.MessageHandler = _ => throw new InvalidOperationException("message");
            StrategicMap map = form.UI.Engine.CreateEngineObject<StrategicMap>(StrategicMap.ClassId, owner: form.UI.Engine);
            form.UI.Engine.StrategicMap = map;
            map.FrameStarted += (_, _) => throw new InvalidOperationException("frame");
            Exception? escaped = Record.Exception(() => form.DisplayUpdateFrame(form, displayController: form.WinDisplayController, surfaceType: 0));
            Assert.True(InputFault.StateUnknown);
            Assert.NotNull(escaped);
        });
    }

    private static void MouseUp()
    {
        Play(argument: "", body: form =>
        {
            StrategicMap map = form.UI.Engine.CreateEngineObject<StrategicMap>(StrategicMap.ClassId, owner: form.UI.Engine);
            form.UI.Engine.HexSpriteMap = map;
            form.UI.Engine.StrategicMap = map;
            // Down sets the button, then the hex lookup needs a map container. The rectangle is armed after that.
            _ = Record.Exception(() => map.Mouse.Down(MouseButton.Left, shift: default, viewX: 10, viewY: 10));
            map.Mouse.StartRectangleSelection(pixelX: 10, pixelY: 10);
            map.Mouse.UpdateRectangleSelection(pixelX: 40, pixelY: 40);
            Assert.True(map.Mouse.SelectingRectangle);
            form.UI.General.Manager.MouseReleased += (_, _) => throw new InvalidOperationException("up");
            Exception? error = Record.Exception(() => form.MouseUp(MouseButton.Left, shift: default, x: 10, y: 10));
            Assert.NotNull(error);
            Assert.False(map.Mouse.SelectingRectangle);
        });
    }

    private static void Play(string argument, Action<MainForm> body)
    {
        DirectoryInfo user = Directory.CreateTempSubdirectory("openaow-g528-");
        InstalledGameGuard guard = new(InstalledSave.Root);
        try
        {
            LayeredFileSystem files = new(InstalledSave.Root, userDirectory: user.FullName);
            QuietHost host = new(InstalledSave.Root, files);
            RtlHost.InstallHost(host);
            HeadlessDisplayHost display = new(user.FullName, width: 640, height: 480) { CaptureWhen = static () => false };
            using MainForm form = MainForm.Create(display, argument: argument, mute: true, audioOutput: false);
            body(form);
            guard.Verify();
        }
        finally
        {
            user.Delete(recursive: true);
        }
    }

    private sealed class QuietHost(string gameRoot, LayeredFileSystem files) : IRtlHost, IDialogService, IClock
    {
        public IFileSystem Files => files;
        public IDialogService Dialogs => this;
        public IClock Clock => this;
        public ISettingsStore Settings { get; } = Quiet();
        public string ExecutableName { get; } = files.ExpandPath(Path.Combine(gameRoot, "AoW.exe"));
        public string GameRoot { get; } = gameRoot;
        public DateTime Now => new(year: 2020, month: 1, day: 2, hour: 3, minute: 4, second: 5, kind: DateTimeKind.Utc);
        public uint TickCount => 0;
        public double ElapsedMilliseconds => 0;

        public void WaitMilliseconds(int milliseconds) => ArgumentOutOfRangeException.ThrowIfNegative(milliseconds);
        public int Show(DialogRequest request) => request.DefaultResult;

        private static MemorySettingsStore Quiet()
        {
            MemorySettingsStore settings = new();
            settings.Write(@"\Software\Triumph Studios\Age of Wonders\General\Skip Intro", value: true);
            settings.Write(@"\Software\Triumph Studios\Age of Wonders\Sound\Music Enabled", value: false);
            settings.Write(@"\Software\Triumph Studios\Age of Wonders\Sound\Sound Effects Enabled", value: false);
            return settings;
        }
    }
}
