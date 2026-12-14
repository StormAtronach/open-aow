using System.Runtime.InteropServices;

namespace Aow.Game.Tests;

/// <summary>
/// The process main thread, in the sense SDL's Cocoa driver uses. On Apple platforms that is the
/// thread that ran <c>main</c>. <c>pthread_main_np</c> reports it, and only a result of 1 counts.
/// 0 is another thread. -1 means thread setup is incomplete. On Linux the main thread's tid equals
/// the pid. On Windows the host records the native thread id at the start of its entry point.
/// <c>SDL_IsMainThread</c> is a different fact on Windows and Linux, so the diagnostic does not
/// use it.
/// </summary>
internal static class ProcessMainThread
{
    private static uint s_windowsMainThreadId;

    public static void Remember()
    {
        if (OperatingSystem.IsWindows())
        {
            s_windowsMainThreadId = GetCurrentThreadId();
        }
    }

    public static bool IsProcessMainThread => OperatingSystem.IsWindows()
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
