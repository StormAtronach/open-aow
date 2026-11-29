namespace Aow.Game.Invariants;

/// <summary>The payload of <see cref="InvariantChecks.Violated"/>: the violation a check found.</summary>
public sealed class InvariantViolationEventArgs(InvariantViolation violation) : EventArgs
{
    public InvariantViolation Violation { get; } = violation;
}
