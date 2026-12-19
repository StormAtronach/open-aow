using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using Aow.Platform;
using Aow.Testing;
using SDL;
using Xunit.Abstractions;
using static SDL.SDL3;

namespace Aow.Game.Tests;

/// <summary>
/// Entry point for the SDL window-test process. A window test starts this assembly so Main runs
/// on the process main thread. SDL 3.5.0 Cocoa_CreateDevice returns null off that thread, and
/// video init then reports that no video device is available. xUnit 2.9 runs test methods on
/// worker threads, and the test host keeps its own main thread inside the runner. The same
/// process is used on Windows, Linux and macOS.
/// </summary>
public static class SdlWindowTestHost
{
    // TerminateProcess uses this exit code.
    private const int WindowsTerminateExitCode = -1;

    // A signal death is 128 plus the signal number. SIGKILL is 9.
    private const int UnixSignalKillExitCode = 128 + 9;

    // Under the 360 second waits of the tests that start this host from an isolated vstest process.
    private const int TimeoutMilliseconds = 300_000;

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
        Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
        Task<string> errorTask = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeoutMilliseconds)
            && StopAfterTimedWait(process, reportedStillRunning: child => !child.HasExited))
        {
            process.WaitForExit();
            string partial = ReadCaptured(outputTask, error: errorTask);
            Assert.Fail("SDL window test host timed out." + Environment.NewLine + partial);
        }

        process.WaitForExit();
        string text = ReadCaptured(outputTask, error: errorTask);
        if (output is not null && text.Length > 0)
        {
            output.WriteLine(text);
        }

        if (process.ExitCode != 0)
        {
            Assert.Fail(text.Length == 0 ? $"The SDL window test host exited with code {process.ExitCode}." : text);
        }

        return true;
    }

    /// <summary>
    /// Stops a child that the timed wait reported as still running. Returns true when this call
    /// stopped the child. The caller then reports a timeout. Returns false when the child exited
    /// on its own before the stop. The caller then reports the child's own result.
    /// <paramref name="reportedStillRunning"/> lets a test report the child as still running after
    /// the child has already exited, which is the race between the timed wait and the stop.
    /// </summary>
    internal static bool StopAfterTimedWait(Process process, Func<Process, bool> reportedStillRunning)
    {
        if (!reportedStillRunning(process))
        {
            return false;
        }

        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception exception) when (StopFailedBecauseExited(process, exception: exception))
        {
            // The child exited before the stop. The caller reports the child's own result.
        }

        process.WaitForExit();
        return process.ExitCode is WindowsTerminateExitCode or UnixSignalKillExitCode;
    }

    // An exception from Kill after the child has exited is the race. The exit code stays the child's.
    private static bool StopFailedBecauseExited(Process process, Exception exception)
    {
        if (exception is not (InvalidOperationException or Win32Exception or AggregateException))
        {
            return false;
        }

        if (exception is AggregateException aggregate
            && aggregate.InnerExceptions.Any(innerException =>
                innerException is not (InvalidOperationException or Win32Exception)))
        {
            return false;
        }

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
    {
        string error = sdlError.Length == 0 ? "empty SDL_GetError message" : sdlError;
        return $"SDL video init failed: {error}. Platform: {PlatformLabel()}. Process main thread: {ProcessMainThread.IsProcessMainThread}.";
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

    private static string ReadCaptured(Task<string> output, Task<string> error)
        => output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult();

    private sealed class HostOutput : ITestOutputHelper
    {
        public void WriteLine(string message) => Console.WriteLine(message);

        public void WriteLine(string format, params object[] args)
            => Console.WriteLine(string.Format(provider: CultureInfo.InvariantCulture, format: format, args: args));
    }
}
