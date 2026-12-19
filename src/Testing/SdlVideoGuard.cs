using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Aow.Platform;

namespace Aow.Testing;

/// <summary>
/// Fails a test that starts SDL video off the child entry thread, and fails any open of an audio
/// device. The build compiles this file into a test project whose resolved reference closure
/// contains Aow.Platform, including a reference that arrives through another project. A project
/// whose name ends in .Tests gets IsTestProject from Directory.Build.props. This file names every
/// type it uses, so it needs no global using from the project and no internals grant. The game
/// does not compile it and leaves the hook unset.
/// </summary>
internal static class SdlVideoGuard
{
    private static Thread? s_childEntryThread;

    // 1 after the first child entry record. A second record throws and leaves the first thread.
    private static int s_entryRecorded;

    // On Windows the id is recorded only from RecordChildEntryThread, which runs on the child
    // entry thread. Zero means the parent, where the main thread is not known. Linux and macOS
    // read the main thread from the operating system and do not use this field.
    private static uint s_windowsMainThreadId;

    [SuppressMessage("Usage", checkId: "CA2255", Justification = "The guard installs when the test assembly loads. A test project that is a library still compiles this file.")]
    [ModuleInitializer]
    internal static void Install()
        => SdlTestStartGuard.Install(ThrowIfRefused);

    /// <summary>
    /// Records the calling thread as the child entry thread when this assembly is the process
    /// entry assembly. The child Main calls this on the process main thread. A second call from
    /// any thread throws and leaves the first record in place. On Windows this call is the only
    /// place that records the main thread id. A call from the test host does not record a
    /// thread, so the guard keeps failing video starts there. The parent message says the main
    /// thread is not known on Windows.
    /// </summary>
    internal static void RecordChildEntryThread()
    {
        if (Assembly.GetEntryAssembly() != typeof(SdlVideoGuard).Assembly)
        {
            return;
        }

        if (Interlocked.Exchange(ref s_entryRecorded, value: 1) != 0)
        {
            throw new InvalidOperationException("The child entry thread is already recorded.");
        }

        RememberMainThread();
        s_childEntryThread = Thread.CurrentThread;
    }

    private static void ThrowIfRefused(SdlSubsystemStart start)
    {
        if (start == SdlSubsystemStart.Audio)
        {
            throw new NotSupportedException(
                $"{CallerName()} reached SDL audio in a test process. Tests do not open an audio device.");
        }

        if (ReferenceEquals(Thread.CurrentThread, s_childEntryThread))
        {
            return;
        }

        throw new InvalidOperationException(VideoMessage());
    }

    private static string VideoMessage()
    {
        string name = CallerName();
        return name == "an unknown test"
            ? $"an unknown test reached SDL video outside the window-test process. {MainThreadSentence()} Process {Environment.ProcessId}. Use [SdlWindowFact]."
            : $"{name} reached SDL video outside the window-test process. Use [SdlWindowFact].";
    }

    private static string MainThreadSentence()
    {
        int threadId = Environment.CurrentManagedThreadId;
        if (OperatingSystem.IsWindows() && s_windowsMainThreadId == 0)
        {
            return $"Thread {threadId}. The main thread is not known on Windows.";
        }

        string main = IsProcessMainThread ? "is" : "is not";
        return $"Thread {threadId} {main} the process main thread.";
    }

    private static string CallerName()
    {
        StackTrace trace = new();
        string? generated = null;
        foreach (StackFrame frame in trace.GetFrames() ?? [])
        {
            MethodBase? method = frame.GetMethod();
            if (method is null)
            {
                continue;
            }

            string? fact = FactName(method);
            if (fact is not null)
            {
                return fact;
            }

            generated ??= GeneratedName(method);
        }

        return generated ?? "an unknown test";
    }

    // Fact and theory attributes are matched by name so this file compiles without a Xunit using.
    private static string? FactName(MethodBase method)
    {
        foreach (object attribute in method.GetCustomAttributes(inherit: false))
        {
            if (!IsFactAttribute(attribute))
            {
                continue;
            }

            Type? type = method.DeclaringType;
            string typeName = type?.FullName ?? type?.Name ?? "unknown";
            return $"{typeName}.{method.Name}";
        }

        return null;
    }

    private static bool IsFactAttribute(object attribute)
    {
        for (Type? type = attribute.GetType(); type is not null; type = type.BaseType)
        {
            if (type.Namespace == "Xunit" && type.Name is "FactAttribute" or "TheoryAttribute")
            {
                return true;
            }
        }

        return false;
    }

    // An async test method is a state machine named <Method>d__N on the test class.
    // After the method yields, that MoveNext is the frame that still carries the test name.
    private static string? GeneratedName(MethodBase method)
    {
        if (method.Name != "MoveNext"
            || method.DeclaringType is not Type generated
            || generated.DeclaringType is not Type owner)
        {
            return null;
        }

        string generatedName = generated.Name;
        int open = generatedName.IndexOf('<');
        int close = generatedName.IndexOf('>');
        if (open < 0 || close <= open)
        {
            return null;
        }

        string typeName = owner.FullName ?? owner.Name;
        return $"{typeName}.{generatedName[(open + 1)..close]}";
    }

    private static void RememberMainThread()
    {
        if (OperatingSystem.IsWindows())
        {
            s_windowsMainThreadId = GetCurrentThreadId();
        }
    }

    private static bool IsProcessMainThread => OperatingSystem.IsWindows()
        ? s_windowsMainThreadId != 0 && GetCurrentThreadId() == s_windowsMainThreadId
        : OperatingSystem.IsLinux()
            ? ThreadId() == ProcessId()
            : OperatingSystem.IsMacOS() && PthreadMainNp() == 1;

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("libc", EntryPoint = "gettid")]
    private static extern int ThreadId();

    [DllImport("libc", EntryPoint = "getpid")]
    private static extern int ProcessId();

    [DllImport("libc", EntryPoint = "pthread_main_np")]
    private static extern int PthreadMainNp();
}
