using System.Security.Cryptography;
using System.Text.Json;
using Aow.Game.Draw;
using Aow.Game.Host;
using Aow.Rtl.Host;

namespace Aow.Platform;

/// <summary>Records the same completed surfaces as SDL without initializing video or audio.</summary>
public sealed class HeadlessDisplayHost(string directory, int width = 640, int height = 480, long captureFrame = 0) : IDisplayHost
{
    private (int Width, int Height)? _desktopSize;
    private readonly List<PresentedView> _presented = [];

    public (int Width, int Height) ClientSize { get; private set; } = (width, height);

    /// <summary>The desktop the full screen letterbox is fitted to. Unset, it follows the client, as the interface default does. A test sets it after construction when the desktop changes.</summary>
    public (int Width, int Height) DesktopSize
    {
        get => _desktopSize ?? ClientSize;
        set => _desktopSize = value;
    }

    /// <summary>Integer-scale sizes of a set desktop. Unset, the video dialog keeps its fixed list.</summary>
    public IReadOnlyList<(int Width, int Height)>? FullscreenSizes
        => _desktopSize is null ? null : PixelFormats.IntegerScaleSizes(_desktopSize.Value.Width, _desktopSize.Value.Height);

    /// <summary>Each present, in order, with the scale and letterbox of the SDL host.</summary>
    public IReadOnlyList<PresentedView> Presented => _presented;

    /// <summary>The smallest image the toolkit is laid out for in a window. A test sets another one.</summary>
    public (int Width, int Height) MinimumImage { get; init; } = (640, 480);

    public bool Fullscreen { get; set; }
    public bool HasFocus { get; } = true;
    public long Frame { get; private set; }
    public (int X, int Y) Mouse { get; set; } = (-1, -1);
    public bool CursorShown { get; set; } = true;

    private readonly InputMapper _input = new();

    public (int X, int Y, bool Inside) PointerPosition() => HasFocus && Mouse.X >= 0 && Mouse.Y >= 0 && Mouse.X < ClientSize.Width && Mouse.Y < ClientSize.Height ? (Mouse.X, Mouse.Y, true) : (-1, -1, false);

    public Func<bool>? CaptureWhen { get; set; }
    public Action? AfterPresent { get; set; }
    public int? FixtureFrame { get; set; }
    public string? CaptureName { get; set; }

    public void ShowSystemCursor(bool show) { }

    public void ResizeImage(int width, int height) => ClientSize = (width, height);

    public void PumpEvents(IDisplayEvents sink) { }

    // The same mapper entry the SDL host uses, over a 1:1 view of the client, so a test can roll the wheel.
    public void Wheel(float y, int direction, float x, float yPosition, IDisplayEvents sink)
    {
        (int clientWidth, int clientHeight) = ClientSize;
        DisplayViewport viewport = new(clientWidth, clientHeight, Scale: 1, 0, 0, clientWidth, clientHeight);
        _input.Wheel(y, direction, x, yPosition, viewport, sink);
    }

    public void Present(in LockedSurface surface)
    {
        if (surface.Width < 1 || surface.Height < 1 || surface.BitCount != 16 || surface.PixelFormatId != PixelFormat.Rgb555 || Math.Abs((long)surface.Pitch) < surface.Width * 2L)
        {
            throw new ArgumentException("The presenter requires 555 rows with a valid pitch.", paramName: nameof(surface));
        }

        // Read the output before the present stores the image size as the client. Full screen fits
        // the desktop. A window that holds the image uses scale 1, centered, the same rule as SDL.
        (int outputWidth, int outputHeight) = Fullscreen ? DesktopSize : ClientSize;
        bool isScaledToFit = Fullscreen || outputWidth < surface.Width || outputHeight < surface.Height;
        DisplayViewport viewport = isScaledToFit
            ? DisplayViewport.Fit(surface.Width, surface.Height, outputWidth, outputHeight)
            : new(surface.Width, surface.Height, Scale: 1, Left: (outputWidth - surface.Width) / 2, Top: (outputHeight - surface.Height) / 2, OutputWidth: outputWidth, OutputHeight: outputHeight);
        _presented.Add(new PresentedView(surface.Width, SourceHeight: surface.Height, Scale: viewport.Scale, Left: viewport.Left, Top: viewport.Top, OutputWidth: viewport.OutputWidth, OutputHeight: viewport.OutputHeight));

        ClientSize = (surface.Width, surface.Height);
        Frame++;
        if (CaptureWhen is not null ? !CaptureWhen() : captureFrame != 0 && Frame != captureFrame)
        {
            AfterPresent?.Invoke();
            return;
        }
        int pitch = checked(surface.Width * 2);
        byte[] bytes = new byte[checked(pitch * surface.Height)];
        for (int y = 0; y < surface.Height; y++)
        {
            surface.Data.AsSpan(checked(surface.DataIndex + (y * surface.Pitch)), length: pitch).CopyTo(bytes.AsSpan(y * pitch, length: pitch));
        }

        _ = Directory.CreateDirectory(directory);
        string name = Path.Combine(directory, CaptureName ?? $"frame-{FixtureFrame ?? Frame}");
        File.WriteAllBytes($"{name}.raw", bytes);
        File.WriteAllText($"{name}.json", contents: JsonSerializer.Serialize(new
        {
            width = surface.Width,
            height = surface.Height,
            frame = FixtureFrame ?? Frame,
            pitch,
            format = "RGB555LE",
            orientation = "top-down",
            sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes))
        }, options: new JsonSerializerOptions { WriteIndented = true }) + "\n");
        AfterPresent?.Invoke();
    }
}

/// <summary>One presented frame: the image size, the whole-number scale and the letterbox on the output.</summary>
public readonly record struct PresentedView(int SourceWidth, int SourceHeight, int Scale, int Left, int Top, int OutputWidth, int OutputHeight);

public sealed class FixtureClock(DateTime now) : IClock
{
    public DateTime Now => now;
    public double ElapsedMilliseconds { get; private set; }
    public uint TickCount => unchecked((uint)ElapsedMilliseconds);

    public void WaitMilliseconds(int milliseconds)
    {
        if (milliseconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(milliseconds));
        }

        ElapsedMilliseconds += milliseconds;
    }
}
