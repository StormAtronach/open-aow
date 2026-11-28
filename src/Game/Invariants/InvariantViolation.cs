using System.Globalization;

namespace Aow.Game.Invariants;

/// <summary>One broken invariant: the rule, a stable deduplication key, the day, the object that breaks it and what is wrong (issue 404).</summary>
/// <param name="Rule">The name of the rule.</param>
/// <param name="Key">A stable identity key built from ids the objects already carry, used to suppress repeat reports on one map.</param>
/// <param name="Day">The day of the game when the check ran.</param>
/// <param name="Subject">The object that breaks the rule, as described at the check.</param>
/// <param name="Message">What is wrong, in a sentence.</param>
public readonly record struct InvariantViolation(string Rule, string Key, int Day, string Subject, string Message)
{
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, handler: $"invariant {Rule} broken on day {Day} by {Subject}: {Message}");
}
