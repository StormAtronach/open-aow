namespace Aow.Game.Events;

/// <summary>An event log entry about to execute on the strategic map (issue 326).</summary>
public sealed class ExecuteEventLogEventArgs(ExecuteEventLogInfo info) : EventArgs
{
    public ExecuteEventLogInfo Info { get; } = info;

    /// <summary>True when the handler caught an exception, so the log can have no window.</summary>
    internal bool HasFailed { get; set; }
}
