using System.Runtime.InteropServices;

namespace Aow.Game.Tests;

/// <summary>
/// Whether this machine has a display. The probe does not call SDL. A missing display skips a
/// window test. A display that fails video init is a failure, reported by the window-test host.
/// On macOS a failed <c>CGGetOnlineDisplayList</c> call means the process has no WindowServer
/// connection, so it has no display it can use. The tests skip, and the skip reason names the
/// query and its CGError value. A successful query with a count of zero skips because CoreGraphics
/// reports no online display. A present display that then fails SDL video init is a failure.
/// On Linux a set <c>DISPLAY</c> or <c>WAYLAND_DISPLAY</c> counts as a configured display, and a
/// configured display that fails is a failure the run shows.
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
            int cgError = OnlineDisplayCount(maxDisplays: 0, onlineDisplays: 0, displayCount: out uint displayCount);
            if (cgError != 0)
            {
                return $"no display: CGGetOnlineDisplayList failed with CGError {cgError}";
            }

            if (displayCount == 0)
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
