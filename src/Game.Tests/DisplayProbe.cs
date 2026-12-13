using System.Runtime.InteropServices;

namespace Aow.Game.Tests;

/// <summary>
/// Whether this machine has a display. The probe does not call SDL. A missing display skips a
/// window test. A display that fails video init is a failure, reported by the window-test host.
/// </summary>
internal static class DisplayProbe
{
    // SM_CMONITORS. Zero monitors means the session has no display.
    private const int MonitorCountMetric = 80;

    public static string? MissingDisplayReason { get; } = Probe();

    private static string? Probe()
    {
        if (OperatingSystem.IsWindows())
        {
            return GetSystemMetrics(MonitorCountMetric) <= 0
                ? "no display: the session reports no monitors"
                : null;
        }

        if (OperatingSystem.IsLinux())
        {
            string? display = Environment.GetEnvironmentVariable("DISPLAY");
            string? wayland = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY");
            return string.IsNullOrEmpty(display) && string.IsNullOrEmpty(wayland)
                ? "no display: DISPLAY and WAYLAND_DISPLAY are unset"
                : null;
        }

        if (OperatingSystem.IsMacOS())
        {
            // A failed query is not a skip. Video init then fails with the host's diagnostic.
            int status = OnlineDisplayCount(maxDisplays: 0, onlineDisplays: 0, displayCount: out uint count);
            if (status == 0 && count == 0)
            {
                return "no display: CoreGraphics reports no online display";
            }
        }

        return null;
    }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics", EntryPoint = "CGGetOnlineDisplayList")]
    private static extern int OnlineDisplayCount(uint maxDisplays, nint onlineDisplays, out uint displayCount);
}
