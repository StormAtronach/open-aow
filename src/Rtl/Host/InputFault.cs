namespace Aow.Rtl.Host;

/// <summary>
/// The playable SDL host's stand-in for <c>TApplication.HandleException</c>. An exception that
/// leaves a pumped input handler is logged, a postmortem save is attempted, and the frame loop
/// continues. <see cref="StateUnknown"/> stays set until the process ends. The test hosts and the
/// headless host do not call <see cref="NoteIgnored"/>, so a defect still fails the run.
/// </summary>
public static class InputFault
{
    public const string Continued = "The game hit an error and continued.";

    public const string LaterSaveWarning = "This save was written after an ignored exception. The game state is not known to be valid.";

    // Shown once after a frame that left a draw out (deviations.md section 130). The host appends the open log path.
    public const string DrawLeftOut = "The game hit an error while drawing and left that part out. The detail is in ";

    public const string DrawLogName = "openaow.log";

    // One test's flag and delegates. A parallel collection does not observe them, and the
    // process flag stays clear when the test ends.
    private static readonly AsyncLocal<TestScope?> s_scope = new();

    private static TestScope Process { get; } = new(previous: null);

    private static TestScope Current => s_scope.Value ?? Process;

    public static bool StateUnknown
    {
        get => Current.StateUnknown;
        private set => Current.StateUnknown = value;
    }

    internal static bool Handling
    {
        get => Current.Handling;
        private set => Current.Handling = value;
    }

    internal static bool WritingPostmortem
    {
        get => Current.WritingPostmortem;
        private set => Current.WritingPostmortem = value;
    }

    public static Func<string?>? WritePostmortem
    {
        get => Current.WritePostmortem;
        set => Current.WritePostmortem = value;
    }

    public static Action<string>? ShowMessage
    {
        get => Current.ShowMessage;
        set => Current.ShowMessage = value;
    }

    public static void NoteIgnored(Exception error)
    {
        if (Handling)
        {
            HostLog.HostError(RtlHost.Logger, error: error, location: "InputFault.Nested");
            return;
        }

        Handling = true;
        StateUnknown = true;
        try
        {
            try
            {
                HostLog.HostError(RtlHost.Logger, error: error, location: "InputFault");
            }
            catch (Exception logError)
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: logError);
            }

            Func<string?>? writer = WritePostmortem;
            string? saved = null;
            bool failed = writer is null;
            if (writer is null)
            {
                HostLog.Error(RtlHost.Logger, text: "The postmortem save failed. No writer is installed.");
            }
            else
            {
                try
                {
                    using IDisposable hold = HoldPostmortemWrite();
                    saved = writer();
                    failed = Blank(saved);
                    if (failed)
                    {
                        HostLog.Error(RtlHost.Logger, text: "The postmortem save failed.");
                    }
                    else
                    {
                        HostLog.Error(RtlHost.Logger, text: $"A postmortem save was written to {saved}.");
                    }
                }
                catch (Exception saveError)
                {
                    failed = true;
                    HostLog.HostError(RtlHost.Logger, error: saveError, location: "InputFault.Postmortem");
                }
            }

            string message = failed
                ? $"{Continued} The postmortem save failed."
                : $"{Continued} A postmortem save was written to {saved}.";
            try
            {
                ShowMessage?.Invoke(message);
            }
            catch (Exception shown)
            {
                HostLog.HostError(RtlHost.Logger, error: shown, location: "InputFault.Message");
            }
        }
        finally
        {
            Handling = false;
        }
    }

    public static void MarkStateUnknown() => StateUnknown = true;

    internal static void MarkStateUnknownForTests() => MarkStateUnknown();

    internal static IDisposable HoldPostmortemWrite()
    {
        bool previous = WritingPostmortem;
        WritingPostmortem = true;
        return new WriteHold(previous);
    }

    internal static IDisposable IsolateForTests() => new Scope();

    // A writer returns a path, or nothing. Spaces alone are nothing. The strings check rejects
    // string.IsNullOrWhiteSpace, so the space test stays local.
    private static bool Blank(string? path)
    {
        if (path is null || path.Length == 0)
        {
            return true;
        }

        foreach (char character in path)
        {
            if (character is not (' ' or '\t' or '\r' or '\n'))
            {
                return false;
            }
        }

        return true;
    }

    private sealed class WriteHold(bool previous) : IDisposable
    {
        public void Dispose() => WritingPostmortem = previous;
    }

    private sealed class TestScope(TestScope? previous) : IDisposable
    {
        public bool StateUnknown { get; set; }
        public bool Handling { get; set; }
        public bool WritingPostmortem { get; set; }
        public Func<string?>? WritePostmortem { get; set; }
        public Action<string>? ShowMessage { get; set; }

        public void Dispose()
        {
            if (s_scope.Value == this)
            {
                s_scope.Value = previous;
            }
        }
    }

    private sealed class Scope : IDisposable
    {
        private readonly TestScope _installed = new(s_scope.Value);

        public Scope() => s_scope.Value = _installed;

        public void Dispose() => _installed.Dispose();
    }
}
