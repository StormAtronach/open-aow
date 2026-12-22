using System.Runtime.InteropServices;

namespace Aow.Game.Tests;

/// <summary>
/// What the macOS display probe does with one CGError from <c>CGGetOnlineDisplayList</c>.
/// <see cref="Skip"/> is a missing window-server connection or no available display.
/// <see cref="Run"/> starts the window test, and any other error reaches the SDL video init failure.
/// </summary>
internal enum CoreGraphicsDisplayDecision
{
    Skip,
    Run,
}

/// <summary>
/// Whether this machine has a display. The probe does not call SDL. A missing display skips a
/// window test. A display that fails video init is a failure, reported by the window-test host.
/// On macOS <c>CGGetOnlineDisplayList</c> returns a CGError. The skip is
/// <c>kCGErrorInvalidConnection</c> (1002) or <c>kCGErrorNoneAvailable</c> (1011). Apple's Core
/// Graphics Constants Reference, declared in CGError.h, defines 1002 as "The parameter
/// representing a connection to the window server is invalid." <c>CGError.invalidConnection</c>
/// uses the same sentence.
/// https://developer.apple.com/documentation/coregraphics/cgerror/invalidconnection
/// <c>CGError.noneAvailable</c> says "The requested operation could not be completed as the
/// indicated resources were not found."
/// https://developer.apple.com/documentation/coregraphics/cgerror/noneavailable
/// CGError.h declares <c>kCGErrorNoneAvailable</c> as 1011. A GUI-less SSH session has not been
/// measured. 1011 is in the skip because a Chromium note reports that code when no GUI session
/// is up. <c>CGGetOnlineDisplayList</c> is documented to return CGError.
/// https://developer.apple.com/documentation/coregraphics/cggetonlinedisplaylist(_:_:)
/// Every other CGError runs the window test. The SDL video init failure names that code. The
/// skip text keeps the code, so a run shows which of the two a Mac gives.
/// A successful query with a count of zero skips because CoreGraphics reports no online display.
/// A present display that then fails SDL video init is a failure.
/// On Linux a set <c>DISPLAY</c> or <c>WAYLAND_DISPLAY</c> counts as a configured display, and a
/// configured display that fails is a failure the run shows.
/// </summary>
internal static class DisplayProbe
{
    // SM_CMONITORS. Zero monitors means the session has no display.
    private const int MonitorCountMetric = 80;

    // kCGErrorInvalidConnection is 1002 in CGError.h. Apple's Core Graphics Constants Reference
    // says "The parameter representing a connection to the window server is invalid."
    // https://developer.apple.com/documentation/coregraphics/cgerror/invalidconnection
    internal const int WindowServerConnectionError = 1_002;

    // kCGErrorNoneAvailable is 1011 in CGError.h. Apple's page for CGError.noneAvailable says
    // "The requested operation could not be completed as the indicated resources were not found."
    // https://developer.apple.com/documentation/coregraphics/cgerror/noneavailable
    // A GUI-less SSH session has not been measured. The skip includes 1011 because a Chromium
    // note reports that CGGetOnlineDisplayList returns this code when no GUI session is up.
    internal const int NoDisplayAvailableError = 1_011;

    /// <summary>
    /// A CGError from <c>CGGetOnlineDisplayList</c> other than the two skip codes. Null when the
    /// probe did not run, succeeded, or skipped. The SDL video init failure names this code.
    /// </summary>
    internal static int? CoreGraphicsError { get; private set; }

    public static string? MissingDisplayReason { get; } = Probe();

    /// <summary>
    /// Skip or run for one CGError. <see cref="WindowServerConnectionError"/> and
    /// <see cref="NoDisplayAvailableError"/> skip. Success and every other code run.
    /// </summary>
    internal static CoreGraphicsDisplayDecision DecisionFor(int cgError)
        => cgError is WindowServerConnectionError or NoDisplayAvailableError
            ? CoreGraphicsDisplayDecision.Skip
            : CoreGraphicsDisplayDecision.Run;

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
                if (DecisionFor(cgError) == CoreGraphicsDisplayDecision.Skip)
                {
                    return $"no display: CGGetOnlineDisplayList failed with CGError {cgError}";
                }

                // Not one of the two skip codes. The window test runs, and SDL init names this code.
                CoreGraphicsError = cgError;
                return null;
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
