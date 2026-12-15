using System.Diagnostics;
using System.Globalization;

namespace Aow.Game.Tests;

/// <summary>
/// The timeout stop in the SDL window-test host. A child that exits after the timed wait and
/// before the stop keeps its own exit code. The stop does not surface an exception from Kill.
/// </summary>
public sealed class SdlWindowHostTimeoutTests
{
    [Fact]
    public void AChildThatExitsBeforeTheTimeoutStopKeepsItsOwnExitCode()
    {
        const int exitCode = 17;
        using Process process = StartChild(exitCode);
        Assert.True(process.WaitForExit(30_000));
        bool stopped = SdlWindowTestHost.StopAfterTimedWait(process, reportedStillRunning: child => true);
        Assert.False(stopped);
        Assert.Equal(exitCode, process.ExitCode);
    }

    private static Process StartChild(int exitCode)
    {
        string code = exitCode.ToString(CultureInfo.InvariantCulture);
        ProcessStartInfo start = OperatingSystem.IsWindows()
            ? WindowsChild(code)
            : UnixChild(code);
        return Process.Start(start) ?? throw new InvalidOperationException("The timeout-stop child did not start.");
    }

    private static ProcessStartInfo WindowsChild(string code)
    {
        ProcessStartInfo start = new("cmd.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        start.ArgumentList.Add("/c");
        start.ArgumentList.Add("exit");
        start.ArgumentList.Add(code);
        return start;
    }

    private static ProcessStartInfo UnixChild(string code)
    {
        ProcessStartInfo start = new("sh")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add($"exit {code}");
        return start;
    }
}
