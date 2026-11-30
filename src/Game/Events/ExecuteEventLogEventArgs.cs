namespace Aow.Game.Events;

/// <summary>An event log entry about to execute on the strategic map (issue 326).</summary>
public sealed class ExecuteEventLogEventArgs(ExecuteEventLogInfo info) : EventArgs
{
    public ExecuteEventLogInfo Info { get; } = info;
}
