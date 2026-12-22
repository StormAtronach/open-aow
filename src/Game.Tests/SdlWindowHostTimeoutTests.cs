using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace Aow.Game.Tests;

/// <summary>
/// The timeout stop in the SDL window-test host. A child that exits on its own keeps its own
/// exit code and its own failure text. A child that is still running when the wait ends is
/// stopped by this host. The wait is a parameter, so these facts use a short bound.
/// </summary>
public sealed class SdlWindowHostTimeoutTests
{
    [Fact]
    public void AChildThatExitsBeforeTheTimeoutStopKeepsItsOwnExitCode()
    {
        const int exitCode = 17;
        using Process process = StartChild(exitCode);
        Assert.True(process.WaitForExit(10_000));
        StopResult stopped = SdlWindowTestHost.StopAfterTimedWait(process, reportedStillRunning: static child => true);
        Assert.False(stopped.StoppedByUs);
        Assert.Equal(exitCode, process.ExitCode);
        string message = SdlWindowTestHost.HostFailureMessage(stoppedByUs: stopped.StoppedByUs, exitCode: process.ExitCode, captured: "");
        Assert.Equal($"The SDL window test host exited with code {exitCode}.", message);
    }

    [Fact]
    public void AHangingChildIsStoppedByThisCall()
    {
        using Process process = StartHangingChild();
        try
        {
            // The host default is 300 seconds. This fact passes a short bound.
            StopResult stopped = SdlWindowTestHost.WaitThenStop(process, timeoutMilliseconds: 1_000);
            Assert.True(stopped.StoppedByUs);
            string message = SdlWindowTestHost.HostFailureMessage(
                stoppedByUs: stopped.StoppedByUs,
                exitCode: process.HasExited ? process.ExitCode : null,
                captured: "");
            Assert.StartsWith("SDL window test host timed out.", actualString: message);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                _ = process.WaitForExit(SdlWindowTestHost.StopSettleMilliseconds);
            }
        }
    }

    [Fact]
    public void AnAggregateExceptionFromATreeKillIsOurStopEvenWhenTheChildHasExited()
    {
        AggregateException exception = new(new Win32Exception(5, message: "Access is denied."));
        KillStopReading reading = SdlWindowTestHost.ReadKillException(exception, processHasExited: true);
        Assert.Equal(KillStopDecision.IncompleteStop, reading.Decision);
        Assert.Contains("Access is denied.", actualString: reading.Detail, comparisonType: StringComparison.Ordinal);
        string message = SdlWindowTestHost.HostFailureMessage(
            stoppedByUs: true,
            exitCode: -1,
            captured: "partial-output",
            incompleteDetail: reading.Detail);
        Assert.Contains("The stop was incomplete.", actualString: message, comparisonType: StringComparison.Ordinal);
        Assert.Contains("Access is denied.", actualString: message, comparisonType: StringComparison.Ordinal);
        Assert.Contains("partial-output", actualString: message, comparisonType: StringComparison.Ordinal);
        Assert.DoesNotContain("exited with code", actualString: message, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void AnIncompleteTreeStopIsOurs()
    {
        using Process process = StartHangingChild();
        try
        {
            // The kill step is injected. A grandchild that refuses termination is not created here.
            StopResult stopped = SdlWindowTestHost.StopAfterTimedWait(
                process,
                reportedStillRunning: static child => true,
                kill: static child =>
                {
                    child.Kill(entireProcessTree: true);
                    throw new AggregateException(new Win32Exception(5, message: "Access is denied."));
                });
            Assert.True(stopped.StoppedByUs);
            Assert.NotNull(stopped.IncompleteDetail);
            string message = SdlWindowTestHost.HostFailureMessage(
                stoppedByUs: stopped.StoppedByUs,
                exitCode: process.HasExited ? process.ExitCode : null,
                captured: "",
                incompleteDetail: stopped.IncompleteDetail);
            Assert.Contains("The stop was incomplete.", actualString: message, comparisonType: StringComparison.Ordinal);
            Assert.Contains("Access is denied.", actualString: message, comparisonType: StringComparison.Ordinal);
            Assert.DoesNotContain("exited with code", actualString: message, comparisonType: StringComparison.Ordinal);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                _ = process.WaitForExit(SdlWindowTestHost.StopSettleMilliseconds);
            }
        }
    }

    [Fact]
    public void AKillExceptionAfterTheProcessEndedIsTheChildsOwnExit()
    {
        KillStopReading reading = SdlWindowTestHost.ReadKillException(
            new InvalidOperationException("The process has exited."),
            processHasExited: true);
        Assert.Equal(KillStopDecision.AlreadyExited, reading.Decision);
    }

    [Fact]
    public void AKillExceptionWhileTheProcessRunsPropagates()
    {
        KillStopReading reading = SdlWindowTestHost.ReadKillException(
            new Win32Exception(5, message: "Access is denied."),
            processHasExited: false);
        Assert.Equal(KillStopDecision.Propagate, reading.Decision);
    }

    [Fact]
    public void ASettleOrCaptureLimitIsNamedAndKeepsTheCapturedText()
    {
        string message = SdlWindowTestHost.HostFailureMessage(
            stoppedByUs: true,
            exitCode: null,
            captured: "partial-output",
            settleTimedOut: true,
            captureTimedOut: true);
        Assert.Contains("SDL window test host timed out.", actualString: message, comparisonType: StringComparison.Ordinal);
        Assert.Contains("The wait after the stop ran out.", actualString: message, comparisonType: StringComparison.Ordinal);
        Assert.Contains("Reading the child's output ran out.", actualString: message, comparisonType: StringComparison.Ordinal);
        Assert.Contains("partial-output", actualString: message, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void ACaptureLimitKeepsTextThatAlreadyArrived()
    {
        TaskCompletionSource<string> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        CapturedText captured = SdlWindowTestHost.ReadCaptured(
            Task.FromResult("partial-output"),
            error: pending.Task,
            timeoutMilliseconds: 50);
        Assert.True(captured.TimedOut);
        Assert.Contains("partial-output", actualString: captured.Text, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void AChildThatExitsWith137KeepsItsOwnExit()
        => AssertOwnExit(exitCode: 137, failureText: "child-left-137", expectedExitCode: 137);

    [Fact]
    public void AChildThatExitsWithNegativeOneKeepsItsOwnExit()
    {
        // Windows reports the code this fact asks for. A POSIX wait keeps eight bits, so -1 is status 255.
        // The Unix child asks the shell for that eight-bit status. dash rejects a negative exit argument.
        int expectedExitCode = OperatingSystem.IsWindows() ? -1 : 255;
        AssertOwnExit(exitCode: -1, failureText: "child-left-negative-one", expectedExitCode: expectedExitCode);
    }

    private static void AssertOwnExit(int exitCode, string failureText, int expectedExitCode)
    {
        using Process process = StartChild(exitCode, failureText: failureText);
        Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
        Assert.True(process.WaitForExit(10_000));
        string captured = outputTask.GetAwaiter().GetResult();
        // The timed wait reported the child as still running. The child had already exited.
        StopResult stopped = SdlWindowTestHost.StopAfterTimedWait(process, reportedStillRunning: static child => true);
        Assert.False(stopped.StoppedByUs);
        Assert.Equal(expectedExitCode, process.ExitCode);
        Assert.Contains(failureText, actualString: captured, comparisonType: StringComparison.Ordinal);
        string message = SdlWindowTestHost.HostFailureMessage(stoppedByUs: stopped.StoppedByUs, exitCode: process.ExitCode, captured: captured);
        Assert.Equal(captured, message);
        Assert.DoesNotContain("timed out", actualString: message, comparisonType: StringComparison.Ordinal);
    }

    private static Process StartChild(int exitCode, string? failureText = null)
    {
        string exitCodeText = exitCode.ToString(CultureInfo.InvariantCulture);
        ProcessStartInfo start = OperatingSystem.IsWindows()
            ? WindowsChild(exitCodeText, failureText: failureText)
            : UnixChild(exitCodeText, failureText: failureText);
        return Process.Start(start) ?? throw new InvalidOperationException("The timeout-stop child did not start.");
    }

    private static Process StartHangingChild()
    {
        ProcessStartInfo start = OperatingSystem.IsWindows() ? WindowsHang() : UnixHang();
        return Process.Start(start) ?? throw new InvalidOperationException("The hanging child did not start.");
    }

    private static ProcessStartInfo WindowsChild(string exitCodeText, string? failureText)
    {
        ProcessStartInfo start = new("cmd.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = failureText is not null,
        };
        start.ArgumentList.Add("/c");
        start.ArgumentList.Add(failureText is null
            ? $"exit {exitCodeText}"
            : $"echo {failureText}& exit {exitCodeText}");
        return start;
    }

    private static ProcessStartInfo UnixChild(string exitCodeText, string? failureText)
    {
        ProcessStartInfo start = new("sh")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = failureText is not null,
        };
        // dash rejects exit -1 and returns 2. The arithmetic keeps the low eight bits, which is
        // the status a POSIX wait reports for that code. A non-negative code is passed through.
        string status = exitCodeText.StartsWith('-')
            ? $"$(({exitCodeText} & 255))"
            : exitCodeText;
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add(failureText is null
            ? $"exit {status}"
            : $"printf '%s\\n' '{failureText}'; exit {status}");
        return start;
    }

    private static ProcessStartInfo WindowsHang()
    {
        ProcessStartInfo start = new("cmd.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        start.ArgumentList.Add("/c");
        start.ArgumentList.Add("ping -n 30 127.0.0.1 >nul");
        return start;
    }

    private static ProcessStartInfo UnixHang()
    {
        ProcessStartInfo start = new("sh")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("sleep 30");
        return start;
    }
}
