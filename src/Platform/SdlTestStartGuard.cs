namespace Aow.Platform;

/// <summary>
/// Test seam for an SDL video start and an SDL audio open. The game leaves
/// <see cref="Guard"/> unset, so a game run pays one null check at each start and calls no guard.
/// A test assembly installs one guard. A clear and a second install are refused.
/// </summary>
public static class SdlTestStartGuard
{
    private static int s_installed;

    /// <summary>The installed guard. Null in the game.</summary>
    public static Action<SdlSubsystemStart>? Guard { get; private set; }

    /// <summary>Installs the one guard. A null guard is a clear and is refused.</summary>
    public static void Install(Action<SdlSubsystemStart> guard)
    {
        if (guard is null)
        {
            throw new InvalidOperationException("The SDL start guard does not accept a clear.");
        }

        if (Interlocked.CompareExchange(ref s_installed, value: 1, comparand: 0) != 0)
        {
            throw new InvalidOperationException("The SDL start guard accepts one install.");
        }

        Guard = guard;
    }
}

/// <summary>Which SDL start the guard is checking.</summary>
public enum SdlSubsystemStart
{
    /// <summary>SDL video init, a window, a renderer or a message box.</summary>
    Video,

    /// <summary>An audio device open.</summary>
    Audio,
}
