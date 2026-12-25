using Aow.Game.Events;
using Aow.Rtl.Host;

namespace Aow.Game.World.Map;

/// <summary>
/// How the event queue opens an entry and takes it back (docs/specs/deviations.md section 166). Every showing
/// gives its lock back once, whatever happens to the window.
/// </summary>
public sealed partial class StrategicMap
{
    private void ShowEventLog(int index)
    {
        EventLogShowing showing = new(ExecuteEventLogDone);
        _executeEventLogCallBacks.GetItem(index).Showing = showing;
        ExecuteEventLogInfo info = _executeEventLogCallBacks.GetItem(index);
        info.Done = showing.ReportDone;
        ExecuteEventLogEventArgs arguments = new(info);
        try
        {
            ExecutingEventLog?.Invoke(this, e: arguments);
        }
        catch when (!GateSwitches.EmulateOriginalBugs)
        {
            // The callback of the entry can fail too. The failure of the window is the one that leaves.
            TeardownSequence.RunRelease(name: "event log callback", release: () => showing.ReportDone(info.Log));
            throw;
        }

        if (arguments.HasFailed && !GateSwitches.EmulateOriginalBugs)
        {
            showing.ReportDone(info.Log);
        }
    }

    // A log that opens beside the queue. Its callback gets one answer, also when the window fails.
    private void ShowImmediateEventLog(ExecuteEventLogInfo info)
    {
        EventLogShowing? showing = null;
        if (info.Done is { } done && !GateSwitches.EmulateOriginalBugs)
        {
            showing = new EventLogShowing(_ => done(info.Log));
            info.Done = showing.ReportDone;
        }

        ExecuteEventLogEventArgs arguments = new(info);
        ExecutingEventLog?.Invoke(this, e: arguments);
        if (arguments.HasFailed)
        {
            showing?.ReportDone(info.Log);
        }
    }

    // Completes the entries that are no longer due, and returns the place of the next one to open, or -1.
    private int SkipPassedEventLogs()
    {
        int index = FindNextEventLog();
        while (index != -1 && !IsStillDue(_executeEventLogCallBacks.GetItem(index)))
        {
            CompleteEventLog(index);
            index = FindNextEventLog();
        }

        return index;
    }

    private void CompleteEventLog(int index)
    {
        ExecuteEventLogInfo info = _executeEventLogCallBacks.GetItem(index);
        _executeEventLogCallBacks.Delete(index);
        try
        {
            info.Done?.Invoke(info.Log);
        }
        finally
        {
            TeardownSequence.RunRelease(name: "event log release", release: () => _ = info.Log.Release());
        }
    }
}
