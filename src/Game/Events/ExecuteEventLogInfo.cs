// Translated from EventLog.pas.

using Aow.Game.Session;

namespace Aow.Game.Events;

public struct ExecuteEventLogInfo
{
    public EventLog Log { get; set; }
    public ExecuteDoneEvent? Done { get; set; }
    public bool Immediate { get; set; }

    /// <summary>The showing of a queued entry whose window is open, otherwise null.</summary>
    internal EventLogShowing? Showing { get; set; }

    /// <summary>True while the window of a queued entry is open.</summary>
    internal readonly bool IsOpen => Showing is not null;

    /// <summary>True when a queued entry waited for the end of a battle.</summary>
    internal bool HasWaitedForBattle { get; set; }

    /// <summary>The seated player when the entry joined the queue.</summary>
    internal PlayerId? Seat { get; set; }

    /// <summary>True when that player was still in the game then.</summary>
    internal bool WasSeatPlaying { get; set; }

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override readonly bool Equals(object? obj)
        => throw new NotSupportedException("ExecuteEventLogInfo does not support value equality or identity hashing (issue 417).");

    public override readonly int GetHashCode()
        => throw new NotSupportedException("ExecuteEventLogInfo does not support identity hashing on the game thread (issue 417).");
}
