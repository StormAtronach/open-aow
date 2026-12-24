// Translated from EventLog.pas.

using Aow.Game.Session;

namespace Aow.Game.Events;

public struct ExecuteEventLogInfo
{
    public EventLog Log { get; set; }
    public ExecuteDoneEvent? Done { get; set; }
    public bool Immediate { get; set; }

    /// <summary>True while the window of a queued entry is open.</summary>
    internal bool IsOpen { get; set; }

    /// <summary>True when a queued entry waited for the end of a battle.</summary>
    internal bool HasWaitedForBattle { get; set; }

    /// <summary>The seated player when the entry joined the queue.</summary>
    internal PlayerId? Seat { get; set; }

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override readonly bool Equals(object? obj)
        => throw new NotSupportedException("ExecuteEventLogInfo does not support value equality or identity hashing (issue 417).");

    public override readonly int GetHashCode()
        => throw new NotSupportedException("ExecuteEventLogInfo does not support identity hashing on the game thread (issue 417).");
}
