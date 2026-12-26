using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Aow.Game.Draw;
using Aow.Game.Host;
using Aow.Game.UI.Dialogs;
using Aow.Platform;
using SDL;
using Xunit.Abstractions;
using static SDL.SDL3;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 454. In the desktop window the game's resolution is the window's pixel size divided by
/// the scale, as the original's windowed display followed its form's client area. A resize never
/// changes the scale or snaps the window, the window keeps a minimum of 640 by 480 game pixels, and
/// full screen keeps the resolution the game chose. The cases drive the real SDL host with a hidden
/// window, one window at a time, and log the window's pixel density. Limit: SDL reports full screen
/// for a hidden window on Windows without showing it, so the full screen cases prove the flag, the
/// sizes and the window size coming back, not a real switch of the display. A machine with pixel
/// density 1 does not exercise the points to pixels conversion. A case that asks for a scale above 1
/// runs at the largest scale the host fits to the desktop, and its output names that scale.
/// </summary>
[Collection("SDL window")]
public sealed class DesktopWindowTests(ITestOutputHelper output)
{
    private readonly ITestOutputHelper _output = output;

    private unsafe void LogDensity(string label)
        => _output.WriteLine($"{label}: pixel density {SDL_GetWindowPixelDensity(SdlWindow())}, display scale {SDL_GetWindowDisplayScale(SdlWindow())}");

    // The host applies its fit rule at start. The case reads the scale the host took.
    private void LogScale(string label, int requested, int scale)
    {
        _output.WriteLine($"{label}: requested scale {requested}, ran at scale {scale}");
        LogDensity(label);
    }

    private sealed class Sink : IDisplayEvents
    {
        public Display? Display { get; set; }
        public List<(int Width, int Height)> Resizes { get; } = [];

        // MainForm.Resize: the display resizes its back surfaces to the screen surface.
        public void Resize(int width, int height)
        {
            Resizes.Add((width, height));
            Display?.Resize();
        }

        public List<(int X, int Y)> Moves { get; } = [];
        public List<(int X, int Y)> Presses { get; } = [];
        public int CloseRequests { get; private set; }

        public bool CloseRequested()
        {
            CloseRequests++;
            return false;
        }

        public void MouseMove(ShiftStates shift, int x, int y) => Moves.Add((x, y));
        public void MouseDown(MouseButton button, ShiftStates shift, int x, int y) => Presses.Add((x, y));
    }

    private sealed class Window : IDisposable
    {
        public SdlDisplayHost Host { get; }
        public Display Display { get; }
        public SdlDisplayController Controller { get; }
        public Sink Sink { get; } = new();

        public Window(int scale, int width = 640, int height = 480)
        {
            Host = new SdlDisplayHost("OpenAoW test", width: width, height: height, scale: scale, hidden: true);
            Display = new Display(null) { Host = Host, EventSink = Sink };
            Controller = new SdlDisplayController(Host);
            Sink.Display = Display;
            Assert.Equal(DisplayControllerError.Ok, Display.ActivateDisplayController(Controller));
            Pump();
        }

        public void Pump() => Host.PumpEvents(Sink);

        public (int Width, int Height) BackSurface
        {
            get
            {
                Surface back = Controller.GetSurface(1)!;
                return (back.Width, back.Height);
            }
        }

        public void Dispose()
        {
            Display.Dispose();
            Controller.Dispose();
            Host.Dispose();
        }
    }

    private static unsafe SDL_Window* SdlWindow()
    {
        int count;
        SDL_Window** windows = SDL_GetWindows(&count);
        try
        {
            Assert.Equal(1, count);
            return windows[0];
        }
        finally
        {
            SDL_free(windows);
        }
    }

    private static unsafe int ToPoints(int pixels) => (int)Math.Ceiling(pixels / SDL_GetWindowPixelDensity(SdlWindow()));

    // The user drags the window to a size in pixels.
    private static unsafe void ResizeWindow(int pixelWidth, int pixelHeight)
    {
        Assert.True(SDL_SetWindowSize(SdlWindow(), w: ToPoints(pixelWidth), h: ToPoints(pixelHeight)), userMessage: SDL_GetError());
        _ = SDL_SyncWindow(SdlWindow());
    }

    private static unsafe (int Width, int Height) WindowPixels()
    {
        int width, height;
        Assert.True(SDL_GetWindowSizeInPixels(SdlWindow(), w: &width, h: &height));
        return (width, height);
    }

    [SdlWindowFact]
    public void AWindowResizeSetsTheBackSurfacesToTheWindowPixelsOverTheScale()
    {
        if (SdlWindowTestHost.Dispatch(typeof(DesktopWindowTests), methodName: nameof(AWindowResizeSetsTheBackSurfacesToTheWindowPixelsOverTheScale), output: _output))
        {
            return;
        }

        const int requested = 2;
        using Window window = new(scale: requested);
        int scale = window.Host.Scale;
        LogScale("resize", requested: requested, scale: scale);
        Assert.InRange(scale, low: 1, high: requested);
        _output.WriteLine($"window {640 * scale} by {480 * scale} pixels, image 640 by 480");
        Assert.Equal((640 * scale, 480 * scale), WindowPixels());
        Assert.Equal((640, 480), window.BackSurface);

        // 750 by 550 game pixels. At scale 2 the window is 1500 by 1100.
        int grownWidth = 750 * scale;
        int grownHeight = 550 * scale;
        ResizeWindow(grownWidth, grownHeight);
        window.Pump();
        Assert.Equal((grownWidth, grownHeight), WindowPixels());
        Assert.Equal((750, 550), window.Host.ClientSize);
        Assert.Equal((750, 550), window.BackSurface);
        Assert.Equal((750, 550), window.Sink.Resizes[^1]);
        Assert.Equal(scale, window.Host.Scale);

        // One pixel past 800 by 601 game pixels. The window keeps that size, and the image is
        // that size divided by the scale. At scale 1 the image is 801 by 602. At scale 2 the
        // window is 1601 by 1203 and the image is 800 by 601.
        int pixelWidth = (800 * scale) + 1;
        int pixelHeight = (601 * scale) + 1;
        ResizeWindow(pixelWidth, pixelHeight);
        window.Pump();
        _output.WriteLine($"window {pixelWidth} by {pixelHeight} pixels, image {pixelWidth / scale} by {pixelHeight / scale}");
        Assert.Equal((pixelWidth, pixelHeight), WindowPixels());
        Assert.Equal((pixelWidth / scale, pixelHeight / scale), window.BackSurface);
        Assert.Equal(DisplayControllerError.Ok, window.Controller.BlitSurface(1));
        Assert.Equal(scale, window.Host.Scale);
        if (scale == 1)
        {
            _output.WriteLine("scale 1 divides every window pixel, so this size leaves no remainder");
        }
        else
        {
            Assert.True(window.BackSurface.Width * scale < pixelWidth);
            Assert.True(window.BackSurface.Height * scale < pixelHeight);
        }
    }

    [SdlWindowFact]
    public unsafe void TheWindowKeepsTheMinimumImageAtTheScale()
    {
        if (SdlWindowTestHost.Dispatch(typeof(DesktopWindowTests), methodName: nameof(TheWindowKeepsTheMinimumImageAtTheScale), output: _output))
        {
            return;
        }

        const int requested = 2;
        using Window window = new(scale: requested);
        int scale = window.Host.Scale;
        LogScale("minimum", requested: requested, scale: scale);
        Assert.InRange(scale, low: 1, high: requested);
        int minimumWidth, minimumHeight;
        Assert.True(SDL_GetWindowMinimumSize(SdlWindow(), w: &minimumWidth, h: &minimumHeight));
        Assert.Equal((ToPoints(640 * scale), ToPoints(480 * scale)), (minimumWidth, minimumHeight));

        ResizeWindow(750 * scale, 550 * scale);
        window.Pump();
        // 700 by 500 is under the scale 2 minimum and over the scale 1 minimum. A scale whose
        // minimum is not above 700 by 500 asks for one pixel under that minimum.
        int belowWidth = 640 * scale > 700 ? 700 : (640 * scale) - 1;
        int belowHeight = 480 * scale > 500 ? 500 : (480 * scale) - 1;
        _output.WriteLine($"shrink ask {belowWidth} by {belowHeight} pixels, minimum window {640 * scale} by {480 * scale}");
        ResizeWindow(belowWidth, belowHeight);
        window.Pump();
        Assert.Equal((640 * scale, 480 * scale), WindowPixels());
        Assert.Equal((640, 480), window.Host.ClientSize);
        Assert.Equal((640, 480), window.BackSurface);
    }

    // Issue 137, the owner's decision: a point in the margin around the image maps to the nearest
    // edge pixel and is inside. In the window the margin is the strip the division by the scale
    // leaves over, and a point there reaches the edge pixel, where MainForm.ScrollMap scrolls.
    // Scale 1 leaves no strip. That run checks the last pixel of the image and the name says so.
    [SdlWindowFact]
    public unsafe void APointInTheWindowedMarginMapsToTheEdgePixelAndScrollsAndHasNoMeaningAtScaleOne()
    {
        if (SdlWindowTestHost.Dispatch(typeof(DesktopWindowTests), methodName: nameof(APointInTheWindowedMarginMapsToTheEdgePixelAndScrollsAndHasNoMeaningAtScaleOne), output: _output))
        {
            return;
        }

        const int requested = 2;
        using Window window = new(scale: requested);
        int scale = window.Host.Scale;
        LogScale("margin", requested: requested, scale: scale);
        Assert.InRange(scale, low: 1, high: requested);
        // One pixel past 800 by 601 game pixels. At scale 2 the window is 1601 by 1203.
        int pixelWidth = (800 * scale) + 1;
        int pixelHeight = (601 * scale) + 1;
        ResizeWindow(pixelWidth, pixelHeight);
        window.Pump();
        int imageWidth = pixelWidth / scale;
        int imageHeight = pixelHeight / scale;
        Assert.Equal((imageWidth, imageHeight), window.BackSurface);
        float density = SDL_GetWindowPixelDensity(SdlWindow());
        float pixelX, pixelY;
        if (scale == 1)
        {
            _output.WriteLine("scale 1 has no windowed margin. The point is the last pixel of the image.");
            pixelX = pixelWidth - 0.5f;
            pixelY = pixelHeight - 0.5f;
        }
        else
        {
            // The image fills imageWidth * scale by imageHeight * scale pixels from the top left,
            // so the last column and row of the window are the margin.
            pixelX = (imageWidth * scale) + 0.5f;
            pixelY = (imageHeight * scale) + 0.5f;
        }

        _output.WriteLine($"point {pixelX} , {pixelY} pixels, image {imageWidth} by {imageHeight}, edge {imageWidth - 1} , {imageHeight - 1}");
        SDL_WindowID id = SDL_GetWindowID(SdlWindow());
        (float x, float y) = (pixelX / density, pixelY / density);
        SDL_Event motion = new() { motion = new SDL_MouseMotionEvent { type = SDL_EventType.SDL_EVENT_MOUSE_MOTION, windowID = id, x = x, y = y } };
        Assert.True(SDL_PushEvent(&motion), userMessage: SDL_GetError());
        SDL_Event press = new() { button = new SDL_MouseButtonEvent { type = SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN, windowID = id, button = 1, down = true, x = x, y = y } };
        Assert.True(SDL_PushEvent(&press), userMessage: SDL_GetError());
        window.Pump();
        Assert.Equal((imageWidth - 1, imageHeight - 1), window.Sink.Moves[^1]);
        Assert.Equal((imageWidth - 1, imageHeight - 1), window.Sink.Presses[^1]);
        // MainForm.ScrollMap scrolls right and down at the screen surface's last pixel.
        Surface screen = window.Controller.GetSurface(0)!;
        Assert.True(window.Sink.Moves[^1].X >= screen.Width - 1 && window.Sink.Moves[^1].Y >= screen.Height - 1);
    }

    // A finger hides the game's cursor, and any use of the mouse shows it again, without a movement too.
    [SdlWindowFact]
    public unsafe void AClickOrATurnOfTheWheelAfterATouchShowsTheCursor()
    {
        if (SdlWindowTestHost.Dispatch(typeof(DesktopWindowTests), methodName: nameof(AClickOrATurnOfTheWheelAfterATouchShowsTheCursor), output: _output))
        {
            return;
        }

        using Window window = new(scale: 1);
        window.Pump();
        SDL_WindowID id = SDL_GetWindowID(SdlWindow());
        SDL_Event press = new() { button = new SDL_MouseButtonEvent { type = SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN, windowID = id, button = 1, down = true, x = 50, y = 50 } };
        SDL_Event release = new() { button = new SDL_MouseButtonEvent { type = SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP, windowID = id, button = 1, x = 50, y = 50 } };
        SDL_Event wheel = new() { wheel = new SDL_MouseWheelEvent { type = SDL_EventType.SDL_EVENT_MOUSE_WHEEL, windowID = id, y = 1, mouse_x = 50, mouse_y = 50 } };
        SDL_Event motion = new() { motion = new SDL_MouseMotionEvent { type = SDL_EventType.SDL_EVENT_MOUSE_MOTION, windowID = id, x = 50, y = 50 } };
        foreach (SDL_Event used in (SDL_Event[])[press, release, wheel, motion])
        {
            Push(new SDL_Event { tfinger = new SDL_TouchFingerEvent { type = SDL_EventType.SDL_EVENT_FINGER_DOWN, windowID = id, fingerID = (SDL_FingerID)7, x = 0.5f, y = 0.5f } });
            Push(new SDL_Event { tfinger = new SDL_TouchFingerEvent { type = SDL_EventType.SDL_EVENT_FINGER_UP, windowID = id, fingerID = (SDL_FingerID)7, x = 0.5f, y = 0.5f } });
            window.Pump();
            // The next pump ends the tap.
            window.Pump();
            Assert.False(window.Host.CursorShown);
            Push(used);
            window.Pump();
            Assert.True(window.Host.CursorShown, userMessage: used.Type.ToString());
        }

        static void Push(SDL_Event sdlEvent) => Assert.True(SDL_PushEvent(&sdlEvent), userMessage: SDL_GetError());
    }

    // The owner's decision on issue 454 (graphics.md 7.4): a start scale whose 640 by 480 minimum
    // does not fit the desktop's usable area takes the largest scale that fits, once at start.
    [SdlWindowFact]
    public unsafe void AScaleTooLargeForTheDesktopTakesTheLargestThatFitsOnceAtStart()
    {
        if (SdlWindowTestHost.Dispatch(typeof(DesktopWindowTests), methodName: nameof(AScaleTooLargeForTheDesktopTakesTheLargestThatFitsOnceAtStart), output: _output))
        {
            return;
        }

        // A scale no desktop holds, so the cap always acts.
        const int requested = 1_000;
        using Window window = new(scale: requested);
        LogDensity("scale 1000 requested");
        SDL_Rect usable;
        Assert.True(SDL_GetDisplayUsableBounds(SDL_GetDisplayForWindow(SdlWindow()), rect: &usable), userMessage: SDL_GetError());
        int scale = window.Host.Scale;
        int minimumWidth, minimumHeight;
        Assert.True(SDL_GetWindowMinimumSize(SdlWindow(), w: &minimumWidth, h: &minimumHeight));
        _output.WriteLine($"usable {usable.w} by {usable.h} points, scale {scale}, minimum window {minimumWidth} by {minimumHeight} points");
        // The expected scale from SDL's own answers: the usable area less the window frame (or the
        // host's allowance when SDL cannot measure the frame), in pixels, over the minimum image.
        int top, left, bottom, right;
        bool measured = SDL_GetWindowBordersSize(SdlWindow(), top: &top, left: &left, bottom: &bottom, right: &right);
        if (!measured)
        {
            (top, left, bottom, right) = (SdlDisplayHost.FrameAllowanceTop, SdlDisplayHost.FrameAllowanceEdge, SdlDisplayHost.FrameAllowanceEdge, SdlDisplayHost.FrameAllowanceEdge);
        }

        float density = SDL_GetWindowPixelDensity(SdlWindow());
        int expected = Math.Clamp(Math.Min((int)((usable.w - left - right) * density) / 640, (int)((usable.h - top - bottom) * density) / 480), 1, requested);
        _output.WriteLine($"frame measured {measured}: top {top} left {left} bottom {bottom} right {right}, expected scale {expected}");
        Assert.Equal(expected, scale);

        // The framed window lies inside the usable area: the start places it after sizing it.
        int windowX, windowY, windowWidth, windowHeight;
        Assert.True(SDL_GetWindowPosition(SdlWindow(), x: &windowX, y: &windowY));
        Assert.True(SDL_GetWindowSize(SdlWindow(), w: &windowWidth, h: &windowHeight));
        _output.WriteLine($"window at {windowX}, {windowY}, {windowWidth} by {windowHeight} points, usable from {usable.x}, {usable.y}");
        Assert.True(windowX - left >= usable.x && windowY - top >= usable.y
            && windowX + windowWidth + right <= usable.x + usable.w && windowY + windowHeight + bottom <= usable.y + usable.h,
            userMessage: $"framed window {windowX - left}, {windowY - top} to {windowX + windowWidth + right}, {windowY + windowHeight + bottom} past usable {usable.x}, {usable.y} to {usable.x + usable.w}, {usable.y + usable.h}");
        Assert.Equal((ToPoints(640 * scale), ToPoints(480 * scale)), (minimumWidth, minimumHeight));
        Assert.Equal((640 * scale, 480 * scale), WindowPixels());
        Assert.Equal((640, 480), window.Host.ClientSize);
        Assert.Equal((640, 480), window.BackSurface);

        // A resize keeps the scale the start took.
        ResizeWindow(700 * scale, 500 * scale);
        window.Pump();
        Assert.Equal(scale, window.Host.Scale);
        Assert.Equal((700, 500), window.BackSurface);
    }

    // Issue 663. The minimum image of a phone, smaller than the original's in height.
    [SdlWindowFact]
    public unsafe void ALowerMinimumImageIsTheStartAndTheMinimumOfTheWindow()
    {
        if (SdlWindowTestHost.Dispatch(typeof(DesktopWindowTests), methodName: nameof(ALowerMinimumImageIsTheStartAndTheMinimumOfTheWindow), output: _output))
        {
            return;
        }

        using Window window = new(scale: 1, width: 734, height: 372);
        Assert.Equal((734, 372), window.Host.MinimumImage);
        Assert.Equal((734, 372), window.Host.ClientSize);
        Assert.Equal((734, 372), window.BackSurface);
        int minimumWidth, minimumHeight;
        Assert.True(SDL_GetWindowMinimumSize(SdlWindow(), w: &minimumWidth, h: &minimumHeight));
        Assert.Equal((ToPoints(734), ToPoints(372)), (minimumWidth, minimumHeight));
    }

    // Issue 663. A minimum image no desktop holds: the scale is 1, and the image keeps its size
    // whatever window the desktop allows.
    [SdlWindowFact]
    public void AMinimumImageAboveTheDesktopKeepsItsSizeAtScaleOne()
    {
        if (SdlWindowTestHost.Dispatch(typeof(DesktopWindowTests), methodName: nameof(AMinimumImageAboveTheDesktopKeepsItsSizeAtScaleOne), output: _output))
        {
            return;
        }

        int desktopWidth, desktopHeight;
        using (Window probe = new(scale: 1))
        {
            (desktopWidth, desktopHeight) = probe.Host.DesktopSize;
        }

        using Window window = new(scale: 3, width: desktopWidth + 200, height: desktopHeight + 200);
        _output.WriteLine($"desktop {desktopWidth} by {desktopHeight}, window {WindowPixels()}");
        Assert.Equal(1, window.Host.Scale);
        Assert.Equal((desktopWidth + 200, desktopHeight + 200), window.Host.ClientSize);
        Assert.Equal((desktopWidth + 200, desktopHeight + 200), window.BackSurface);
    }

    // The start scale's arithmetic with hand-computed values: a measured frame, the allowance on each
    // side of a boundary, pixel density 2, and a desktop smaller than the minimum image.
    [Theory]
    [InlineData(8, 3_840, 2_064, 58, 13, 13, 13, 1f, 4)] // 3814 / 640 = 5, 1993 / 480 = 4
    [InlineData(3, 1_920, 1_040, SdlDisplayHost.FrameAllowanceTop, SdlDisplayHost.FrameAllowanceEdge, SdlDisplayHost.FrameAllowanceEdge, SdlDisplayHost.FrameAllowanceEdge, 1f, 2)] // 960 / 480 = 2
    [InlineData(3, 1_920, 1_039, SdlDisplayHost.FrameAllowanceTop, SdlDisplayHost.FrameAllowanceEdge, SdlDisplayHost.FrameAllowanceEdge, SdlDisplayHost.FrameAllowanceEdge, 1f, 1)] // 959 / 480 = 1
    [InlineData(8, 1_920, 1_080, 0, 0, 0, 0, 2f, 4)] // 3840 / 640 = 6, 2160 / 480 = 4
    [InlineData(3, 1_920, 1_080, 0, 0, 0, 0, 2f, 3)] // the request bounds it
    [InlineData(4, 600, 400, 0, 0, 0, 0, 1f, 1)] // at least 1
    public void TheStartScaleIsTheLargestWholeScaleThatFits(int requested, int usableWidth, int usableHeight, int top, int left, int bottom, int right, float density, int expected)
        => Assert.Equal(expected, SdlDisplayHost.FittingScale(requested, usableWidth, usableHeight, top, left, bottom, right, density, minimumWidth: 640, minimumHeight: 480));

    [SdlWindowFact]
    public void FullScreenKeepsItsResolutionAndTheWindowComesBackAtItsSize()
    {
        if (SdlWindowTestHost.Dispatch(typeof(DesktopWindowTests), methodName: nameof(FullScreenKeepsItsResolutionAndTheWindowComesBackAtItsSize), output: _output))
        {
            return;
        }

        using Window window = new(scale: 1);
        LogDensity("scale 1");
        ResizeWindow(1_000, 700);
        window.Pump();
        Assert.Equal((1_000, 700), window.BackSurface);

        // The swap to full screen through the display, with the handler giving the full screen its
        // size as MainForm does (AoWUnit.pas:448).
        window.Display.SetSwapDisplayControllerHandler(_ =>
        {
            if (window.Host.Fullscreen)
            {
                window.Display.ResizeBackSurfaces(800, 600);
            }
        });
        Assert.Equal(DisplayControllerError.Ok, window.Display.SwapDisplayController());
        Assert.True(window.Host.Fullscreen);
        window.Pump();
        Assert.Equal((800, 600), window.Host.ClientSize);
        Assert.Equal((800, 600), window.BackSurface);
        Assert.Equal(DisplayControllerError.Ok, window.Controller.BlitSurface(1));
        window.Pump();
        Assert.Equal((800, 600), window.BackSurface);

        // The swap back: the window returns at its size, and the back surfaces follow it.
        Assert.Equal(DisplayControllerError.Ok, window.Display.SwapDisplayController());
        window.Pump();
        Assert.False(window.Host.Fullscreen);
        Assert.Equal((1_000, 700), WindowPixels());
        Assert.Equal((1_000, 700), window.BackSurface);
        Assert.Equal(1, window.Host.Scale);
    }

    private sealed class Dialogs : IDialogService
    {
        public List<string> Texts { get; } = [];

        public int Show(DialogRequest request)
        {
            Texts.Add(request.Text);
            return request.DefaultResult;
        }
    }

    // Alt+Return as SDL delivers it, through the host's event pump and input mapper.
    private static unsafe void PushAltReturn()
    {
        SDL_WindowID id = SDL_GetWindowID(SdlWindow());
        foreach (SDL_EventType type in new[] { SDL_EventType.SDL_EVENT_KEY_DOWN, SDL_EventType.SDL_EVENT_KEY_UP })
        {
            SDL_Event ev = new() { key = new SDL_KeyboardEvent { type = type, windowID = id, key = (SDL_Keycode)13, scancode = (SDL_Scancode)40, mod = (SDL_Keymod)0x01_00 } };
            Assert.True(SDL_PushEvent(&ev), userMessage: SDL_GetError());
        }
    }

    [SdlWindowFact]
    public unsafe void WindowCloseAndQuitInOneDrainRequestCloseOnce()
    {
        if (SdlWindowTestHost.Dispatch(typeof(DesktopWindowTests), methodName: nameof(WindowCloseAndQuitInOneDrainRequestCloseOnce), output: _output))
        {
            return;
        }

        using Window window = new(scale: 1);
        SDL_Event close = new()
        {
            type = (uint)SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED,
        };
        close.window.windowID = SDL_GetWindowID(SdlWindow());
        SDL_Event quit = new() { type = (uint)SDL_EventType.SDL_EVENT_QUIT };
        Assert.True(SDL_PushEvent(&close), userMessage: SDL_GetError());
        Assert.True(SDL_PushEvent(&quit), userMessage: SDL_GetError());

        window.Pump();

        Assert.Equal(1, window.Sink.CloseRequests);
    }

    // The game's switches through the video dialog and Alt+Return, on the real host. The rows ask
    // for scales 1 and 2. The host fits a request the desktop cannot hold, and the case follows
    // the scale the host took. The game's startup changes process-wide state, so the cases run in
    // a fresh test process, which takes the requested scale from its environment and passes the
    // other row. That process starts the SDL window-test host, and the host's main thread does
    // the window work.
    [InstalledManifestWindowTheory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task TheVideoDialogSwitchesBetweenFullScreenAndTheWindowAndBack(int scale)
    {
        string? isolated = Environment.GetEnvironmentVariable("AOW_DESKTOP_WINDOW_ISOLATED");
        if (isolated is null)
        {
            ProcessStartInfo start = new("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add("vstest");
            start.ArgumentList.Add(typeof(DesktopWindowTests).Assembly.Location);
            start.ArgumentList.Add($"/TestCaseFilter:FullyQualifiedName~{nameof(DesktopWindowTests)}.{nameof(TheVideoDialogSwitchesBetweenFullScreenAndTheWindowAndBack)}");
            start.ArgumentList.Add("/logger:console;verbosity=detailed");
            start.Environment["AOW_DESKTOP_WINDOW_ISOLATED"] = scale.ToString(CultureInfo.InvariantCulture);
            using Process process = Process.Start(start)!;
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> errors = process.StandardError.ReadToEndAsync();
            // The isolated row starts the SDL window-test host, which allows 300 seconds.
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(360));
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                throw;
            }

            string log = await output + await errors;
            _output.WriteLine(log);
            Assert.True(process.ExitCode == 0 && Regex.IsMatch(log, pattern: @"Total tests: 2\s+Passed: 2\s"), userMessage: log);
            return;
        }

        if (isolated != scale.ToString(CultureInfo.InvariantCulture))
        {
            return;
        }

        if (SdlWindowTestHost.Dispatch(typeof(DesktopWindowTests), methodName: nameof(TheVideoDialogSwitchesBetweenFullScreenAndTheWindowAndBack), output: _output, arguments: [scale]))
        {
            return;
        }

        DirectoryInfo user = Directory.CreateTempSubdirectory("openaow-454-");
        InstalledGameGuard guard = new(InstalledSave.Root);
        Dialogs dialogs = new();
        try
        {
            using SdlHost host = new(InstalledSave.Root, userDirectory: user.FullName, scale, fullscreen: false, hidden: true, dialogs: dialogs, vsync: false);
            RtlHost.InstallHost(host);
            host.Settings.Write(@"\Software\Triumph Studios\Age of Wonders\General\Skip Intro", value: true);
            using MainForm form = MainForm.Create(host.Display);
            void Frames(int count) => form.Run((int)form.Display.PresentedFrames + count);
            (int Width, int Height) BackSurface() => (form.Display.BackSurfaceWidth, form.Display.BackSurfaceHeight);
            VideoDialog video = form.UI.VideoDialog;
            Frames(3);
            int ranScale = host.Display.Scale;
            LogDensity($"game requested scale {scale}, ran at scale {ranScale}");
            Assert.InRange(ranScale, low: 1, high: scale);
            _output.WriteLine($"resize {1_000 * ranScale} by {700 * ranScale} pixels, image 1000 by 700");
            Assert.False(host.Display.Fullscreen);
            Assert.Equal((640, 480), BackSurface());

            // The window follows the user's resize, and the layout follows the back surfaces.
            // At scale 2 the window is 2000 by 1400 and the image stays 1000 by 700.
            ResizeWindow(1_000 * ranScale, 700 * ranScale);
            Frames(2);
            Assert.Equal((1_000, 700), BackSurface());
            Assert.Equal((1_000, 700), (form.UI.General.Manager.WinWidth, form.UI.General.Manager.WinHeight));

            // A full screen entry of the video dialog switches to full screen at its size.
            video.ShowModes();
            Assert.True(video.DisplayModesList.Items.Count > 1);
            (int Width, int Height) mode = host.Display.FullscreenSizes[0];
            video.DisplayModesList.Selected = 1;
            video.ApplyBtnClick();
            Frames(2);
            Assert.True(host.Display.Fullscreen);
            Assert.Equal(mode, BackSurface());
            Assert.Equal(mode, (video.DisplayWidth, video.DisplayHeight));
            Assert.Equal(1, video.CurrentMode());

            // The desktop window entry switches back, and the window returns at its size.
            video.DisplayModesList.Selected = 0;
            video.ApplyBtnClick();
            Frames(2);
            Assert.False(host.Display.Fullscreen);
            Assert.Equal((1_000, 700), BackSurface());
            Assert.Equal(0, video.CurrentMode());

            // Alt+Return swaps to the chosen full screen size and back to the window.
            PushAltReturn();
            Frames(2);
            Assert.True(host.Display.Fullscreen);
            Assert.Equal(mode, BackSurface());
            PushAltReturn();
            Frames(2);
            Assert.False(host.Display.Fullscreen);
            Assert.Equal((1_000, 700), BackSurface());
            Assert.Equal(ranScale, host.Display.Scale);
            Assert.Empty(dialogs.Texts);
            guard.Verify();
        }
        finally
        {
            user.Delete(recursive: true);
        }
    }
}

[CollectionDefinition("SDL window", DisableParallelization = true)]
public sealed class SdlWindowCollection;
