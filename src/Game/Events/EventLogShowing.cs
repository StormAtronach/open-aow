using Aow.Rtl.Host;

namespace Aow.Game.Events;

/// <summary>
/// One showing of an event log in a window. The window can report its log done more than once, and the queue can
/// do it for a window that failed. Only the first report counts (docs/specs/deviations.md section 166). With
/// <see cref="GateSwitches.EmulateOriginalBugs"/> every report counts, as in the original.
/// </summary>
internal sealed class EventLogShowing(Action<EventLogShowing> close)
{
    private bool _isReported;

    /// <summary>The done callback that the window receives.</summary>
    public void ReportDone(EventLog _)
    {
        if (_isReported && !GateSwitches.EmulateOriginalBugs)
        {
            return;
        }

        _isReported = true;
        close(this);
    }
}
