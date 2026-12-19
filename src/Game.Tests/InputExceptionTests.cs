using System.Reflection;
using Aow.Game.Draw;
using Aow.Game.Host;
using Aow.Platform;
using Microsoft.Extensions.Logging;
using SDL;
using static SDL.SDL3;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 528. The playable SDL host catches an exception that leaves a pumped handler, writes a
/// postmortem file, shows a message, and runs the next frame. A host that leaves the flag false
/// stays fail-fast. The window is hidden and no sound is opened. The window work runs in the
/// window-test process, on that process's main thread.
/// </summary>
[Collection("SDL window")]
public sealed class InputExceptionTests
{
    [SdlWindowFact]
    public void AClickThatThrowsIsLoggedAndTheFrameLoopContinues()
    {
        if (SdlWindowTestHost.Dispatch(typeof(InputExceptionTests), methodName: nameof(AClickThatThrowsIsLoggedAndTheFrameLoopContinues), output: null))
        {
            return;
        }

        using IDisposable isolation = InputFault.IsolateForTests();
        RememberingLogger logger = new();
        using IDisposable logs = RtlHost.IsolateLoggerFactory(new RememberingFactory(logger));
        string probe = Probe();
        string folder = Path.Combine(probe, "Postmortem");
        _ = Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "Postmortem-test.oasg");
        List<string> shown = [];
        InputFault.WritePostmortem = () =>
        {
            File.WriteAllText(file, contents: "postmortem");
            return file;
        };
        InputFault.ShowMessage = shown.Add;
        using Session session = new(report: true);
        session.PushClick();
        Exception? escaped = Record.Exception(session.Display.StartUpdateFrameLoop);
        Assert.Null(escaped);
        Assert.True(session.Display.PresentedFrames >= 2);
        Assert.True(InputFault.StateUnknown);
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Error && entry.Error is InvalidOperationException { Message: "click" });
        string message = Assert.Single(shown);
        Assert.Contains(file, message, comparisonType: StringComparison.Ordinal);
        Assert.Contains("postmortem save was written", message, comparisonType: StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(file));
        Assert.Contains($"{Path.DirectorySeparatorChar}Postmortem{Path.DirectorySeparatorChar}", file, comparisonType: StringComparison.Ordinal);
        Assert.DoesNotContain($"{Path.DirectorySeparatorChar}Save{Path.DirectorySeparatorChar}", file, comparisonType: StringComparison.Ordinal);
        Assert.False(Path.GetFileName(file).Contains("autosave", comparisonType: StringComparison.OrdinalIgnoreCase));
    }

    [SdlWindowFact]
    public void AClickWhosePostmortemSaveThrowsKeepsTheFrameLoop()
    {
        if (SdlWindowTestHost.Dispatch(typeof(InputExceptionTests), methodName: nameof(AClickWhosePostmortemSaveThrowsKeepsTheFrameLoop), output: null))
        {
            return;
        }

        using IDisposable isolation = InputFault.IsolateForTests();
        RememberingLogger logger = new();
        using IDisposable logs = RtlHost.IsolateLoggerFactory(new RememberingFactory(logger));
        string probe = Probe();
        List<string> shown = [];
        InputFault.WritePostmortem = () => throw new IOException("disk full");
        InputFault.ShowMessage = shown.Add;
        using Session session = new(report: true);
        session.PushClick();
        Exception? escaped = Record.Exception(session.Display.StartUpdateFrameLoop);
        Assert.Null(escaped);
        Assert.True(session.Display.PresentedFrames >= 2);
        Assert.True(InputFault.StateUnknown);
        string message = Assert.Single(shown);
        Assert.Contains("postmortem save failed", message, comparisonType: StringComparison.OrdinalIgnoreCase);
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Error && entry.Error is IOException { Message: "disk full" });
        Assert.DoesNotContain(Directory.EnumerateFiles(probe, searchPattern: "*", searchOption: SearchOption.AllDirectories), path => Path.GetFileName(path).Contains("autosave", comparisonType: StringComparison.OrdinalIgnoreCase));
    }

    [SdlWindowFact]
    public void ATestHostLeavesAThrowingClickUncaught()
    {
        if (SdlWindowTestHost.Dispatch(typeof(InputExceptionTests), methodName: nameof(ATestHostLeavesAThrowingClickUncaught), output: null))
        {
            return;
        }

        using IDisposable isolation = InputFault.IsolateForTests();
        using Session session = new(report: false);
        session.PushClick();
        Exception? escaped = Record.Exception(session.Display.StartUpdateFrameLoop);
        InvalidOperationException error = Assert.IsType<InvalidOperationException>(escaped);
        Assert.Equal("click", error.Message);
        Assert.False(InputFault.StateUnknown);
    }

    [SdlWindowFact]
    public void AMessageThatReentersDoesNotWriteASecondPostmortem()
    {
        if (SdlWindowTestHost.Dispatch(typeof(InputExceptionTests), methodName: nameof(AMessageThatReentersDoesNotWriteASecondPostmortem), output: null))
        {
            return;
        }

        using IDisposable isolation = InputFault.IsolateForTests();
        RememberingLogger logger = new();
        using IDisposable logs = RtlHost.IsolateLoggerFactory(new RememberingFactory(logger));
        int writes = 0;
        InputFault.WritePostmortem = () =>
        {
            writes++;
            return "Postmortem-once.oasg";
        };
        InputFault.ShowMessage = _ =>
        {
            InputFault.NoteIgnored(new InvalidOperationException("reentry"));
            throw new InvalidOperationException("box");
        };
        using Session session = new(report: true);
        session.PushClick();
        Exception? escaped = Record.Exception(session.Display.StartUpdateFrameLoop);
        Assert.Null(escaped);
        Assert.Equal(1, writes);
        Assert.True(session.Display.PresentedFrames >= 2);
        Assert.Contains(logger.Entries, entry => entry.Error is InvalidOperationException { Message: "click" });
        Assert.Contains(logger.Entries, entry => entry.Error is InvalidOperationException { Message: "reentry" });
        Assert.Contains(logger.Entries, entry => entry.Error is InvalidOperationException { Message: "box" });
    }

    [SdlWindowFact]
    public void AFaultFlagStaysSetAndTheCapturedFrameHasNoBorder()
    {
        if (SdlWindowTestHost.Dispatch(typeof(InputExceptionTests), methodName: nameof(AFaultFlagStaysSetAndTheCapturedFrameHasNoBorder), output: null))
        {
            return;
        }

        using IDisposable isolation = InputFault.IsolateForTests();
        InputFault.WritePostmortem = () => "Postmortem-border.oasg";
        InputFault.ShowMessage = static _ => { };
        using Session session = new(report: true);
        session.PushClick();
        Exception? escaped = Record.Exception(session.Display.StartUpdateFrameLoop);
        Assert.Null(escaped);
        Assert.True(InputFault.StateUnknown);
        byte[] frame = GreenFrame();
        byte[] copy = [.. frame];
        LockedSurface surface = new()
        {
            Width = 8,
            Height = 8,
            BitCount = 16,
            Pitch = 16,
            Data = frame,
            DataIndex = 0,
            PixelFormatId = PixelFormat.Rgb555,
        };
        session.Host.Present(surface);
        Assert.Equal(copy, frame);
        string probe = Probe();
        HeadlessDisplayHost headless = new(probe);
        headless.Present(surface);
        byte[] captured = File.ReadAllBytes(Path.Combine(probe, "frame-1.raw"));
        Assert.Equal(copy, captured);
        Assert.False(HasRedEdge(captured));
        Assert.True(InputFault.StateUnknown);
    }

    // The presenter reads the output back. The edge is not red before a fault, and it is red after one.
    [SdlWindowFact]
    public void AReadBackShowsNoFaultBorderBeforeTheFaultAndARedEdgeAfterIt()
    {
        if (SdlWindowTestHost.Dispatch(typeof(InputExceptionTests), methodName: nameof(AReadBackShowsNoFaultBorderBeforeTheFaultAndARedEdgeAfterIt), output: null))
        {
            return;
        }

        using IDisposable isolation = InputFault.IsolateForTests();
        InputFault.WritePostmortem = () => "Postmortem-pixels.oasg";
        InputFault.ShowMessage = static _ => { };
        using Session session = new(report: true);
        (byte Red, byte Green, byte Blue)? pixel = null;
        session.Host.BeforePresentForTests = () => pixel = session.Host.ReadRenderPixel(0, 0);
        PresentGreen(session);
        Assert.True(pixel.HasValue);
        (byte red, byte green, byte blue) = pixel.GetValueOrDefault();
        Assert.NotEqual(expected: ((byte)255, (byte)0, (byte)0), actual: (red, green, blue));

        InputFault.MarkStateUnknown();
        bool sawRed = false;
        long started = Environment.TickCount64;
        while (Environment.TickCount64 - started < 1_500)
        {
            PresentGreen(session);
            if (pixel is (255, 0, 0))
            {
                sawRed = true;
                break;
            }

            Thread.Sleep(50);
        }

        Assert.True(sawRed);
    }

    // One pump drain writes one postmortem and shows one message. A second throwing event in
    // that drain keeps the mark and logs the error.
    [SdlWindowFact]
    public void TwoQueuedThrowsWriteOnePostmortem()
    {
        if (SdlWindowTestHost.Dispatch(typeof(InputExceptionTests), methodName: nameof(TwoQueuedThrowsWriteOnePostmortem), output: null))
        {
            return;
        }

        using IDisposable isolation = InputFault.IsolateForTests();
        RememberingLogger logger = new();
        using IDisposable logs = RtlHost.IsolateLoggerFactory(new RememberingFactory(logger));
        int writes = 0;
        List<string> shown = [];
        InputFault.WritePostmortem = () =>
        {
            writes++;
            return "Postmortem-once.oasg";
        };
        InputFault.ShowMessage = shown.Add;
        using Session session = new(report: true, sink: new AlwaysThrowingSink());
        session.PushClick();
        session.PushClick();
        Exception? escaped = Record.Exception(session.Display.StartUpdateFrameLoop);
        Assert.Null(escaped);
        Assert.Equal(1, writes);
        _ = Assert.Single(shown);
        Assert.True(InputFault.StateUnknown);
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Error && entry.Error is InvalidOperationException { Message: "again" });
    }

    // The move the display sends when the pointer leaves the surface is a handler call.
    [SdlWindowFact]
    public void ASyntheticLeaveGoesThroughTheHandlerCall()
    {
        if (SdlWindowTestHost.Dispatch(typeof(InputExceptionTests), methodName: nameof(ASyntheticLeaveGoesThroughTheHandlerCall), output: null))
        {
            return;
        }

        using IDisposable isolation = InputFault.IsolateForTests();
        InputFault.WritePostmortem = () => "Postmortem-leave.oasg";
        InputFault.ShowMessage = static _ => { };
        LeaveSink sink = new();
        using Session session = new(report: true, sink: sink);
        FieldInfo field = typeof(CustomDisplay).GetField("_mouseAboveSurface", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The pointer flag is missing.");
        field.SetValue(session.Display, value: true);
        Exception? escaped = Record.Exception(session.Display.UpdateFrame);
        Assert.True(sink.SawLeave);
        Assert.Null(escaped);
        Assert.True(InputFault.StateUnknown);
    }

    private static void PresentGreen(Session session)
    {
        byte[] frame = GreenFrame();
        LockedSurface surface = new()
        {
            Width = 8,
            Height = 8,
            BitCount = 16,
            Pitch = 16,
            Data = frame,
            DataIndex = 0,
            PixelFormatId = PixelFormat.Rgb555,
        };
        session.Host.Present(surface);
    }

    private static byte[] GreenFrame()
    {
        byte[] frame = new byte[8 * 16];
        for (int index = 0; index < frame.Length; index += 2)
        {
            frame[index] = 0xE0;
            frame[index + 1] = 0x03;
        }

        return frame;
    }

    private static bool HasRedEdge(byte[] frame)
    {
        const int width = 8;
        const int height = 8;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                bool edge = x < 2 || y < 2 || x >= width - 2 || y >= height - 2;
                if (!edge)
                {
                    continue;
                }

                int offset = ((y * width) + x) * 2;
                int pixel = frame[offset] | (frame[offset + 1] << 8);
                if (pixel == 0x7C00)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static string Probe()
    {
        string probe = Path.Combine(AppContext.BaseDirectory, "probe-temp", Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(probe);
        return probe;
    }

    private sealed class Quiet : IDisplayEvents
    {
    }

    private sealed class ThrowingSink : IDisplayEvents
    {
        private bool _thrown;

        public void MouseUp(MouseButton button, ShiftStates shift, int x, int y)
        {
            if (_thrown)
            {
                return;
            }

            _thrown = true;
            throw new InvalidOperationException("click");
        }
    }

    private sealed class AlwaysThrowingSink : IDisplayEvents
    {
        public void MouseUp(MouseButton button, ShiftStates shift, int x, int y) => throw new InvalidOperationException("again");
    }

    private sealed class LeaveSink : IDisplayEvents
    {
        public bool SawLeave { get; private set; }

        public void MouseMove(ShiftStates shift, int x, int y)
        {
            if (x != -1)
            {
                return;
            }

            SawLeave = true;
            throw new InvalidOperationException("leave");
        }
    }

    private sealed unsafe class Session : IDisposable
    {
        public SdlDisplayHost Host { get; }
        public Display Display { get; }
        public SdlDisplayController Controller { get; }

        public Session(bool report, IDisplayEvents? sink = null)
        {
            Host = new SdlDisplayHost("OpenAoW test", hidden: true) { ReportInputExceptions = report, VSync = false };
            Display = new Display(null!) { Host = Host, EventSink = sink ?? new ThrowingSink() };
            Controller = new SdlDisplayController(Host);
            Assert.Equal(DisplayControllerError.Ok, Display.ActivateDisplayController(Controller));
            Host.PumpEvents(new Quiet());
            Display.FramePresented = frame =>
            {
                if (frame >= 3)
                {
                    Display.StopUpdateFrameLoop();
                }
            };
        }

        public void PushClick()
        {
            int count;
            SDL_Window** windows = SDL_GetWindows(&count);
            try
            {
                Assert.Equal(1, count);
                SDL_WindowID id = SDL_GetWindowID(windows[0]);
                SDL_Event click = new()
                {
                    button = new SDL_MouseButtonEvent
                    {
                        type = SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP,
                        windowID = id,
                        button = 1,
                        down = false,
                        x = 8,
                        y = 8,
                    },
                };
                Assert.True(SDL_PushEvent(&click), userMessage: SDL_GetError());
            }
            finally
            {
                SDL_free(windows);
            }
        }

        public void Dispose()
        {
            Display.Dispose();
            Controller.Dispose();
            Host.Dispose();
        }
    }

    private sealed class RememberingLogger : ILogger
    {
        public List<(LogLevel Level, string Text, Exception? Error)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception), exception));
    }

    private sealed class RememberingFactory(RememberingLogger logger) : ILoggerFactory
    {
        public ILogger CreateLogger(string categoryName) => logger;

        public void AddProvider(ILoggerProvider provider) { }

        public void Dispose() { }
    }
}
