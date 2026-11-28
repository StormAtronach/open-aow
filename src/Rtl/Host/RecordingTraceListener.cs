using System.Diagnostics;

namespace Aow.Rtl.Host;

/// <summary>
/// Turns Debug.Fail into a recorded run failure for a host that runs unattended (issue 404). The
/// default listener ends the process at the first failure, before the host writes its record of
/// the run. A host that installs this listener records each failure, goes on and fails the run
/// at its end.
/// </summary>
public sealed class RecordingTraceListener(Action<string> record) : DefaultTraceListener
{
    public override void Fail(string? message, string? detailMessage)
        => record(detailMessage is { Length: > 0 } ? $"{message}: {detailMessage}" : message ?? "");

    /// <summary>Replaces the trace listeners with one that hands each failure to the record.</summary>
    public static void Install(Action<string> record)
    {
        Trace.Listeners.Clear();
        _ = Trace.Listeners.Add(new RecordingTraceListener(record));
    }
}
