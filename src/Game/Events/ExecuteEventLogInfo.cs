// Translated from EventLog.pas.

namespace Aow.Game.Events;

public struct ExecuteEventLogInfo
{
    public EventLog Log { get; set; }
    public ExecuteDoneEvent? Done { get; set; }
    public bool Immediate { get; set; }

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override readonly bool Equals(object? obj)
        => throw new NotSupportedException("ExecuteEventLogInfo does not support value equality or identity hashing (issue 417).");

    public override readonly int GetHashCode()
        => throw new NotSupportedException("ExecuteEventLogInfo does not support identity hashing on the game thread (issue 417).");
}
