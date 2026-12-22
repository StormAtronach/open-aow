using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Aow.Platform;
using Aow.Testing;
using SDL;
using Xunit.Abstractions;
using static SDL.SDL3;

namespace Aow.Game.Tests;

/// <summary>
/// What an exception from <c>Kill</c> means. <see cref="IncompleteStop"/> is a tree kill that
/// did work and failed on some process. <see cref="AlreadyExited"/> is an exception that proves
/// <c>Kill</c> never acted. <see cref="Propagate"/> leaves the exception as a test failure.
/// </summary>
internal enum KillStopDecision
{
    AlreadyExited,
    IncompleteStop,
    Propagate,
}

/// <summary>The reading of one exception from <c>Kill</c>. <see cref="Detail"/> is the inner error text.</summary>
internal readonly record struct KillStopReading(KillStopDecision Decision, string Detail);

/// <summary>
/// The result of a timeout stop. <see cref="IncompleteDetail"/> is set when the tree stop was
/// incomplete. <see cref="SettleTimedOut"/> is set when the wait after <c>Kill</c> ran out.
/// </summary>
internal readonly record struct StopResult(bool StoppedByUs, string? IncompleteDetail, bool SettleTimedOut)
{
    internal static StopResult NotOurs { get; } = new(false, IncompleteDetail: null, SettleTimedOut: false);
}

/// <summary>Text read from the child, and whether the read limit ran out.</summary>
internal readonly record struct CapturedText(string Text, bool TimedOut);

/// <summary>
/// Entry point for the SDL window-test process. A window test starts this assembly so Main runs
/// on the process main thread. SDL 3.5.0 Cocoa_CreateDevice returns null off that thread, and
/// video init then reports that no video device is available. xUnit 2.9 runs test methods on
/// worker threads, and the test host keeps its own main thread inside the runner. The same
/// process is used on Windows, Linux and macOS.
/// </summary>
public static class SdlWindowTestHost
{
    // Under the 360 second waits of the tests that start this host from an isolated vstest process.
    // Facts pass a shorter bound to WaitThenStop.
    private const int TimeoutMilliseconds = 300_000;

    // The root is gone as soon as Kill returns. A surviving grandchild keeps the pipes open, so
    // the wait after Kill and the pipe read both stop at this limit.
    internal const int StopSettleMilliseconds = 5_000;

    private static bool s_onHostMainThread;

    public static int Main(string[] args)
    {
        ProcessSafety.Initialize();
        ProcessMainThread.Remember();
        SdlVideoGuard.RecordChildEntryThread();
        if (args.Length == 1 && args[0] == "--record-entry-twice")
        {
            return SecondEntryRecord();
        }

        if (args.Length < 3 || args[0] != "--sdl-window-test")
        {
            Console.WriteLine("Usage: Aow.Game.Tests --sdl-window-test <type> <method> [arguments]");
            return 1;
        }

        try
        {
            return Run(typeName: args[1], methodName: args[2], values: args[3..]);
        }
        catch (Exception exception)
        {
            return Report(exception);
        }
    }

    // The first record already ran on this thread. A second record from another thread throws.
    private static int SecondEntryRecord()
    {
        Exception? found = null;
        Thread thread = new(() =>
        {
            try
            {
                SdlVideoGuard.RecordChildEntryThread();
            }
            catch (Exception exception)
            {
                found = exception;
            }
        });
        thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(5)) || found is null)
        {
            Console.WriteLine("The second entry record did not throw.");
            return 1;
        }

        Console.WriteLine(found.Message);
        return 0;
    }

    /// <summary>
    /// Runs the calling test method in the window-test process when the caller is the xUnit worker.
    /// Returns true when the caller hands the work off and returns. Returns false when this process
    /// is the host, so the caller runs the test body on the process main thread.
    /// </summary>
    internal static bool Dispatch(Type type, string methodName, ITestOutputHelper? output, params object[] arguments)
    {
        string key = Key(type, methodName: methodName, arguments: arguments);
        if (s_onHostMainThread)
        {
            return Environment.GetEnvironmentVariable(SdlDisplayHost.WindowTestProcessVariable) == key
                ? false
                : throw new InvalidOperationException($"The SDL window test host was asked for {type.FullName}.{methodName} and the dispatch key does not match.");
        }

        string assembly = typeof(SdlWindowTestHost).Assembly.Location;
        if (assembly.Length == 0)
        {
            throw new InvalidOperationException("The SDL window test assembly has no location.");
        }

        ProcessStartInfo start = new("dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add(assembly);
        start.ArgumentList.Add("--sdl-window-test");
        start.ArgumentList.Add(type.FullName ?? type.Name);
        start.ArgumentList.Add(methodName);
        foreach (object argument in arguments)
        {
            start.ArgumentList.Add(Serialize(argument));
        }

        start.Environment[SdlDisplayHost.WindowTestProcessVariable] = key;
        using Process process = Process.Start(start) ?? throw new InvalidOperationException("The SDL window test host did not start.");
        using CancellationTokenSource captureEnds = new();
        Task<string> outputTask = ReadPipe(process.StandardOutput, cancellation: captureEnds.Token);
        Task<string> errorTask = ReadPipe(process.StandardError, cancellation: captureEnds.Token);
        StopResult stop = WaitThenStop(process, timeoutMilliseconds: TimeoutMilliseconds);
        bool exited = process.WaitForExit(StopSettleMilliseconds);
        CapturedText captured = ReadCaptured(
            outputTask,
            error: errorTask,
            timeoutMilliseconds: StopSettleMilliseconds,
            cancelOnTimeout: captureEnds);
        int? exitCode = exited ? process.ExitCode : null;
        bool settleTimedOut = stop.SettleTimedOut || !exited;
        if (stop.StoppedByUs || settleTimedOut || captured.TimedOut)
        {
            Assert.Fail(HostFailureMessage(
                stoppedByUs: stop.StoppedByUs,
                exitCode: exitCode,
                captured: captured.Text,
                incompleteDetail: stop.IncompleteDetail,
                settleTimedOut: settleTimedOut,
                captureTimedOut: captured.TimedOut));
        }

        if (output is not null && captured.Text.Length > 0)
        {
            output.WriteLine(captured.Text);
        }

        if (exitCode is not 0)
        {
            Assert.Fail(HostFailureMessage(stoppedByUs: false, exitCode: exitCode, captured: captured.Text));
        }

        return true;
    }

    /// <summary>
    /// Waits up to <paramref name="timeoutMilliseconds"/> for the child to exit. Returns
    /// <see cref="StopResult.NotOurs"/> when the child exits in that time, so the caller reports
    /// the child's own result. Otherwise it stops the child.
    /// </summary>
    internal static StopResult WaitThenStop(Process process, int timeoutMilliseconds)
        => process.WaitForExit(timeoutMilliseconds)
            ? StopResult.NotOurs
            : StopAfterTimedWait(process, reportedStillRunning: static child => !child.HasExited);

    /// <summary>
    /// The failure text for a timed-out child or for a child that exited on its own. A stop by this
    /// host is the timeout sentence. An incomplete tree stop adds that fact and the inner error
    /// texts. A wait or a pipe read that runs out names that limit and keeps the text captured so
    /// far. Any other nonzero exit keeps the captured text, or names the child's exit code when
    /// the capture is empty.
    /// </summary>
    internal static string HostFailureMessage(
        bool stoppedByUs,
        int? exitCode,
        string captured,
        string? incompleteDetail = null,
        bool settleTimedOut = false,
        bool captureTimedOut = false)
    {
        string message = stoppedByUs
            ? TimeoutMessage(incompleteDetail)
            : captured.Length == 0
                ? exitCode is int code
                    ? $"The SDL window test host exited with code {code}."
                    : "The SDL window test host did not exit."
                : captured;
        if (settleTimedOut)
        {
            message = message + Environment.NewLine + "The wait after the stop ran out.";
        }

        if (captureTimedOut)
        {
            message = message + Environment.NewLine + "Reading the child's output ran out.";
        }

        if (stoppedByUs && captured.Length > 0)
        {
            message = message + Environment.NewLine + captured;
        }

        return message;
    }

    /// <summary>
    /// Stops a child that the timed wait reported as still running, using <c>Process.Kill</c> on
    /// the whole tree.
    /// </summary>
    internal static StopResult StopAfterTimedWait(Process process, Func<Process, bool> reportedStillRunning)
        => StopAfterTimedWait(
            process,
            reportedStillRunning: reportedStillRunning,
            kill: static child => child.Kill(entireProcessTree: true));

    /// <summary>
    /// Stops a child that the timed wait reported as still running. The result says this host
    /// stopped the child when the child was still running directly before <paramref name="kill"/>
    /// and <paramref name="kill"/> returned without an exception. A child that exits in that gap,
    /// and a kill that then returns without an exception, is also a stop by this host. That is the
    /// gap the issue defines. Windows <c>Kill</c> on an exited process returns without an exception.
    /// Unix kill treats ESRCH as no error. The result says the child ended by itself when the child
    /// had already exited before the kill, or when the kill throws an exception that proves it never
    /// acted because the process had already ended. The caller then reports the child's own exit
    /// code and its own failure text. An <see cref="AggregateException"/> from a tree kill means the
    /// kill did work. The result says this host stopped the child, and the message names the
    /// incomplete stop and the inner error texts. The exit code is not a test of who stopped the
    /// child. <paramref name="reportedStillRunning"/> is the timed wait's report. A true report on a
    /// child that has since exited says the child ended by itself, without calling
    /// <paramref name="kill"/>. The wait after a stop is <see cref="StopSettleMilliseconds"/>.
    /// </summary>
    internal static StopResult StopAfterTimedWait(Process process, Func<Process, bool> reportedStillRunning, Action<Process> kill)
    {
        if (!reportedStillRunning(process))
        {
            return StopResult.NotOurs;
        }

        // The timed wait can be stale. The state directly before Kill decides.
        if (process.HasExited)
        {
            return StopResult.NotOurs;
        }

        try
        {
            // .NET Process.Kill passes -1 to TerminateProcess. TerminateProcess takes any exit code.
            // A return from Kill is this stop. The exit code is not read.
            kill(process);
        }
        catch (Exception exception)
        {
            bool processHasExited = ProcessHasExited(process);
            KillStopReading reading = ReadKillException(exception, processHasExited: processHasExited);
            if (reading.Decision == KillStopDecision.AlreadyExited)
            {
                // The child exited between the HasExited check and Kill. Kill never acted.
                // The caller reports the child's own exit code and its own failure text.
                return StopResult.NotOurs;
            }

            if (reading.Decision == KillStopDecision.Propagate)
            {
                throw;
            }

            bool settled = process.WaitForExit(StopSettleMilliseconds);
            return new StopResult(StoppedByUs: true, IncompleteDetail: reading.Detail, SettleTimedOut: !settled);
        }

        bool exited = process.WaitForExit(StopSettleMilliseconds);
        return new StopResult(StoppedByUs: true, IncompleteDetail: null, SettleTimedOut: !exited);
    }

    /// <summary>
    /// Reads one exception from a tree kill. An <see cref="AggregateException"/> means the kill did
    /// work, including when the direct child has already exited because the kill stopped it and then
    /// failed on a grandchild. <see cref="InvalidOperationException"/> or <see cref="Win32Exception"/>
    /// proves the kill never acted only when the process had already ended.
    /// </summary>
    internal static KillStopReading ReadKillException(Exception exception, bool processHasExited)
        => exception is AggregateException aggregate
            ? new KillStopReading(KillStopDecision.IncompleteStop, Detail: IncompleteDetail(aggregate))
            : processHasExited && exception is InvalidOperationException or Win32Exception
                ? new KillStopReading(KillStopDecision.AlreadyExited, Detail: "")
                : new KillStopReading(KillStopDecision.Propagate, Detail: "");

    private static string TimeoutMessage(string? incompleteDetail)
    {
        string message = "SDL window test host timed out.";
        if (incompleteDetail is null)
        {
            return message;
        }

        message = message + Environment.NewLine + "The stop was incomplete.";
        return incompleteDetail.Length == 0
            ? message
            : message + Environment.NewLine + incompleteDetail;
    }

    private static string IncompleteDetail(AggregateException aggregate)
    {
        string detail = string.Join(
            separator: Environment.NewLine,
            values: aggregate.InnerExceptions.Select(static inner => inner.Message));
        return detail.Length == 0 ? aggregate.Message : detail;
    }

    private static bool ProcessHasExited(Process process)
    {
        try
        {
            return process.HasExited;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    private static int Run(string typeName, string methodName, string[] values)
    {
        // Before type lookup and the display skip, so a parent call fails with no display and no window.
        SdlTestStartGuard.Guard?.Invoke(SdlSubsystemStart.Video);
        Type type = typeof(SdlWindowTestHost).Assembly.GetType(typeName, throwOnError: false)
            ?? throw new InvalidOperationException($"SDL window test type {typeName} was not found.");
        MethodInfo method = RequireMethod(type, methodName: methodName, argumentCount: values.Length);
        if (DisplayProbe.MissingDisplayReason is string missing)
        {
            Console.WriteLine(missing);
            return 2;
        }

        if (!TryInitializeVideo(out string sdlError))
        {
            Console.WriteLine(VideoInitFailed(sdlError));
            return 1;
        }

        s_onHostMainThread = true;
        object instance = CreateInstance(type, output: new HostOutput());
        // A routed test body does not yield after the dispatch guard, because a continuation on a
        // pool thread leaves the main thread macOS needs.
        object? result = method.Invoke(instance, parameters: ConvertArguments(method, values: values));
        if (result is Task task)
        {
            task.GetAwaiter().GetResult();
        }

        return 0;
    }

    private static bool TryInitializeVideo(out string sdlError)
    {
        // The same guard SdlDisplayHost runs. A parent call fails here, before SDL_Init.
        SdlTestStartGuard.Guard?.Invoke(SdlSubsystemStart.Video);
        if (SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO))
        {
            SDL_Quit();
            sdlError = "";
            return true;
        }

        sdlError = SDL_GetError() ?? "";
        return false;
    }

    private static string VideoInitFailed(string sdlError)
        => VideoInitFailure(sdlError, coreGraphicsError: DisplayProbe.CoreGraphicsError);

    internal static string VideoInitFailure(string sdlError, int? coreGraphicsError)
    {
        string error = sdlError.Length == 0 ? "empty SDL_GetError message" : sdlError;
        string coreGraphics = coreGraphicsError is int cgError
            ? $" CGGetOnlineDisplayList returned CGError {cgError}."
            : "";
        return $"SDL video init failed: {error}.{coreGraphics} Platform: {PlatformLabel()}. Process main thread: {ProcessMainThread.IsProcessMainThread}.";
    }

    private static string PlatformLabel()
    {
        string name = OperatingSystem.IsWindows() ? "Windows"
            : OperatingSystem.IsLinux() ? "Linux"
            : OperatingSystem.IsMacOS() ? "macOS"
            : "unknown";

        return $"{name} ({RuntimeInformation.OSDescription})";
    }

    private static int Report(Exception exception)
    {
        if (exception is TargetInvocationException { InnerException: { } inner })
        {
            exception = inner;
        }

        if (exception.Message.StartsWith("SDL:", comparisonType: StringComparison.Ordinal))
        {
            Console.WriteLine($"SDL call failed: {exception.Message}. Platform: {PlatformLabel()}. Process main thread: {ProcessMainThread.IsProcessMainThread}.");
        }

        Console.WriteLine(exception);
        return 1;
    }

    private static MethodInfo RequireMethod(Type type, string methodName, int argumentCount)
    {
        MethodInfo? found = null;
        foreach (MethodInfo candidate in type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
        {
            if (candidate.Name != methodName)
            {
                continue;
            }

            if (found is not null)
            {
                throw new InvalidOperationException($"SDL window test {type.FullName}.{methodName} is overloaded.");
            }

            found = candidate;
        }

        if (found is null)
        {
            throw new InvalidOperationException($"SDL window test {type.FullName}.{methodName} was not found.");
        }

        if (found.GetParameters().Length != argumentCount)
        {
            throw new InvalidOperationException($"SDL window test {type.FullName}.{methodName} takes {found.GetParameters().Length} arguments and the host received {argumentCount}.");
        }

        bool marked = found.IsDefined(typeof(SdlWindowFactAttribute), inherit: true)
            || found.IsDefined(typeof(SdlWindowTheoryAttribute), inherit: true);
        return marked
            ? found
            : throw new InvalidOperationException($"SDL window test {type.FullName}.{methodName} is not a window test.");
    }

    private static object CreateInstance(Type type, ITestOutputHelper output)
    {
        if (type.GetConstructor([typeof(ITestOutputHelper)]) is ConstructorInfo withOutput)
        {
            object created = withOutput.Invoke([output]);
            return created;
        }

        if (type.GetConstructor(Type.EmptyTypes) is ConstructorInfo parameterless)
        {
            object created = parameterless.Invoke(null);
            return created;
        }

        throw new InvalidOperationException($"SDL window test {type.FullName} has no usable constructor.");
    }

    private static object[] ConvertArguments(MethodInfo method, string[] values)
    {
        ParameterInfo[] parameters = method.GetParameters();
        object[] converted = new object[parameters.Length];
        for (int i = 0; i < parameters.Length; i++)
        {
            converted[i] = ConvertArgument(parameters[i].ParameterType, value: values[i]);
        }

        return converted;
    }

    private static object ConvertArgument(Type type, string value) => type == typeof(int)
        ? int.Parse(value, provider: CultureInfo.InvariantCulture)
        : type == typeof(string)
            ? value
            : type == typeof(bool)
                ? bool.Parse(value)
                : throw new InvalidOperationException($"SDL window test argument type {type.FullName} is not supported.");

    private static string Serialize(object argument) => argument switch
    {
        int number => number.ToString(CultureInfo.InvariantCulture),
        string text => text,
        bool flag => flag ? "true" : "false",
        _ => throw new InvalidOperationException($"SDL window test argument type {argument.GetType().FullName} is not supported."),
    };

    private static string Key(Type type, string methodName, object[] arguments)
    {
        List<string> parts = [type.FullName ?? type.Name, methodName];
        foreach (object argument in arguments)
        {
            parts.Add(Serialize(argument));
        }

        return string.Join(separator: '|', values: parts);
    }

    internal static async Task<string> ReadPipe(StreamReader reader, CancellationToken cancellation)
    {
        StringBuilder builder = new();
        char[] buffer = new char[4_096];
        while (true)
        {
            int count;
            try
            {
                count = await reader.ReadAsync(buffer.AsMemory(), cancellationToken: cancellation).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            if (count == 0)
            {
                break;
            }

            _ = builder.Append(buffer, startIndex: 0, charCount: count);
        }

        return builder.ToString();
    }

    internal static CapturedText ReadCaptured(
        Task<string> output,
        Task<string> error,
        int timeoutMilliseconds,
        CancellationTokenSource? cancelOnTimeout = null)
    {
        if (Task.WaitAll([output, error], millisecondsTimeout: timeoutMilliseconds))
        {
            return new CapturedText(output.Result + error.Result, TimedOut: false);
        }

        cancelOnTimeout?.Cancel();
        if (cancelOnTimeout is not null)
        {
            _ = Task.WaitAll([output, error], millisecondsTimeout: timeoutMilliseconds);
        }

        return new CapturedText(FinishedText(output) + FinishedText(error), TimedOut: true);
    }

    private static string FinishedText(Task<string> task)
        => task.Status == TaskStatus.RanToCompletion ? task.Result : "";

    private sealed class HostOutput : ITestOutputHelper
    {
        public void WriteLine(string message) => Console.WriteLine(message);

        public void WriteLine(string format, params object[] args)
            => Console.WriteLine(string.Format(provider: CultureInfo.InvariantCulture, format: format, args: args));
    }
}
