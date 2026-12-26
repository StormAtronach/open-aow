using System.Diagnostics;
using Aow.Game.Commands;
using Aow.Game.Invariants.Rules;
using Aow.Game.Net;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Invariants;

/// <summary>
/// The invariant checker of issue 404. It runs every rule after each token event that ends a turn,
/// and the cheap rules after every other executed token event. It is on in every build while the
/// product is not stable (user, 2026-11-26). A violation writes an error to the game log, raises
/// <see cref="Violated"/> for the host and fails Debug builds and tests through Debug.Fail. The
/// checker reads the game without mutating state, drawing random numbers or taking the first
/// identity hash of any object on the game thread (issue 417), and the oracle neutrality check
/// pins byte-equal saves and random traces with the checker on and off. Each engine has its own
/// checker in its <see cref="Host.EngineHooks"/>. The rules are the same for all of them.
/// </summary>
public sealed class InvariantChecks
{
    /// <summary>The rule name reported when a rule, subscriber or trace listener throws during a check.</summary>
    public const string CheckerFaultRule = "checker-fault";

    // The violation keys already reported, by the map they were found on, searched by reference so
    // no object receives an identity hash. Keys are strings built from stable ids so a persistent
    // break logs and raises Violated once per map across moves and days, and dead map entries are
    // pruned on report.
    private readonly List<(WeakReference<StrategicMap> Map, HashSet<string> Keys)> _reported = [];

    // Nesting depth of TokenExecutor.ExecuteTokenEvent on the game thread. Kept here rather than
    // on TokenExecutor so TokenExecutor preserves the original's snapshotted field layout.
    private int _executionDepth;

    // Optional test-only rule run before the built-in rules in AfterTokenEvent to test the
    // exception barrier and up-front shared-list build.
    private InvariantRule? _extraRuleForTest;

    /// <summary>
    /// Whether the checks run. On by default in every build. A host turns them off only to measure
    /// their cost or check neutrality.
    /// </summary>
    public bool IsEnabled { get; set; } = true;

    // Cheap-path exemption: the eight cheap rules (UnitTableRule, UnitHolderRule, PlayerArmiesRule,
    // PlayerSlotsRule, PlayerStructuresRule, StructureIdsRule, PlayerHeroesRule and
    // AIGroupMembershipRule) read only registries, player lists and AI groups. Only the eight
    // turn-end rules consume the shared map and site lists: FieldSpriteListRule walks Fields, and
    // OneArmyPerFieldRule, ArmyLocationRule, ArmySizeRule, ArmyTroopsRule, ArmyRegistrationRule,
    // HitPointsRule and MovePointsRule read ArmySprites, UnownedArmySprites and SiteArmies. Both
    // AfterTokenEvent and Check therefore skip BuildSharedLists when isCheapOnly is true. Any new
    // cheap rule that reads one of those lists requires revisiting this exemption.
    /// <summary>The rules, the structural ones first.</summary>
    public static IReadOnlyList<InvariantRule> Rules { get; } =
    [
        new UnitTableRule(),
        new UnitHolderRule(),
        new FieldSpriteListRule(),
        new OneArmyPerFieldRule(),
        new ArmyLocationRule(),
        new ArmySizeRule(),
        new ArmyTroopsRule(),
        new PlayerArmiesRule(),
        new ArmyRegistrationRule(),
        new PlayerSlotsRule(),
        new PlayerStructuresRule(),
        new StructureIdsRule(),
        new PlayerHeroesRule(),
        new AIGroupMembershipRule(),
        new HitPointsRule(),
        new MovePointsRule(),
    ];

    /// <summary>The number of checks this checker ran.</summary>
    public long CheckCount { get; private set; }

    /// <summary>The time those checks took.</summary>
    public TimeSpan CheckTime { get; private set; }

    /// <summary>Raised once for each distinct violation key a check finds on a map.</summary>
    public event EventHandler<InvariantViolationEventArgs>? Violated;

    /// <summary>
    /// The violations of the rules in the world. Only the cheap rules run when
    /// <paramref name="isCheapOnly"/> is set. A fault while building the shared map and site lists
    /// returns one world <see cref="CheckerFaultRule"/> violation, matching <see cref="AfterTokenEvent"/>.
    /// </summary>
    public static IReadOnlyList<InvariantViolation> Check(InvariantWorld world, bool isCheapOnly = false)
    {
        List<InvariantViolation> violations = [];
        if (!isCheapOnly)
        {
            try
            {
                world.BuildSharedLists();
            }
            catch (Exception error)
            {
                violations.Add(FormatFault("world", tokenEvent: null, day: world.Day, error: error));
                return violations;
            }
        }

        foreach (InvariantRule rule in Rules)
        {
            if (!isCheapOnly || rule.IsCheap)
            {
                violations.AddRange(rule.Check(world));
            }
        }

        return violations;
    }

    internal void BeginTokenEvent() => _executionDepth += 1;

    internal void EndTokenEvent(StrategicMap? map, TokenEvent tokenEvent, ExecuteResult result, bool shouldCheck)
    {
        int depth = _executionDepth > 0 ? --_executionDepth : 0;
        if (depth == 0 && shouldCheck && result != ExecuteResult.Retry)
        {
            AfterTokenEvent(map, tokenEvent: tokenEvent);
        }
    }

    internal IDisposable WithExtraRuleForTest(InvariantRule rule)
    {
        InvariantRule? previous = _extraRuleForTest;
        _extraRuleForTest = rule;
        return new ExtraRuleScope(this, previous: previous);
    }

    /// <summary>
    /// Checks the map after the executor ran a token event to its end. An event that ends a turn
    /// takes every rule, any other event the cheap ones. A map at day 0 (before StartNewMap), in a
    /// battle, in the editor or on its way out holds intermediate state and is not checked. Each
    /// rule runs inside its own try so a throwing rule reports a checker-fault violation without
    /// hiding the other rules. An outer try catches world-build and reporting faults so the
    /// executor always completes event removal.
    /// </summary>
    internal void AfterTokenEvent(StrategicMap? map, TokenEvent? tokenEvent)
    {
        if (!IsEnabled)
        {
            return;
        }

        long started = Stopwatch.GetTimestamp();
        string runningPhase = "gate";
        bool counted = false;
        try
        {
            // A day-0 map has not run StartNewMap yet (AoWHSMap.PAS:2684), so heroes and leaders
            // still sit at their editor-created pre-start state.
            if (map is null || map.Day == 0 || map.CombatMap is not null || map.Combat is not null
                || map.Status.Contains(HexSpriteMapStatuses.Editting) || map.Status.Contains(HexSpriteMapStatuses.Destroying))
            {
                return;
            }

            runningPhase = "world";
            bool isCheapOnly = tokenEvent is null || !tokenEvent.EndsTurn;
            InvariantWorld world = InvariantWorld.Of(map, isFullCheck: !isCheapOnly);
            List<InvariantViolation> violations = [];

            void RunRule(InvariantRule rule)
            {
                if (isCheapOnly && !rule.IsCheap)
                {
                    return;
                }

                try
                {
                    violations.AddRange(rule.Check(world));
                }
                catch (Exception error)
                {
                    violations.Add(FormatFault(rule.Name, tokenEvent: tokenEvent, day: world.Day, error: error));
                }
            }

            if (_extraRuleForTest is InvariantRule extra)
            {
                RunRule(extra);
            }

            foreach (InvariantRule rule in Rules)
            {
                RunRule(rule);
            }

            CheckCount += 1;
            CheckTime += Stopwatch.GetElapsedTime(started);
            counted = true;
            runningPhase = "report";
            Report(map, violations: violations, tokenEvent: tokenEvent);
        }
        catch (Exception error)
        {
            if (!counted && map is not null)
            {
                CheckCount += 1;
                CheckTime += Stopwatch.GetElapsedTime(started);
            }

            InvariantViolation fault = FormatFault(runningPhase, tokenEvent: tokenEvent, day: SafeDay(map), error: error);
            ReportFault(map, fault: fault);
        }
    }

    private void Report(StrategicMap map, IReadOnlyList<InvariantViolation> violations, TokenEvent? tokenEvent)
    {
        if (violations.Count == 0)
        {
            return;
        }

        foreach (InvariantViolation violation in violations)
        {
            ReportOne(map, violation: violation, tokenEvent: tokenEvent, swallowFailures: false);
        }
    }

    private void ReportOne(StrategicMap map, InvariantViolation violation, TokenEvent? tokenEvent, bool swallowFailures)
    {
        HashSet<string> reported = ReportedFor(map);
        if (!reported.Add(violation.Key))
        {
            return;
        }

        try
        {
            HostLog.InvariantBroken(RtlHost.LoggerFor("OpenAoW.Invariants"), rule: violation.Rule, day: violation.Day, subject: violation.Subject, text: violation.Message);
        }
        catch (Exception error)
        {
            if (!swallowFailures)
            {
                ReportFault(map, fault: FormatFault("report", tokenEvent: tokenEvent, day: SafeDay(map), error: error));
            }
        }

        try
        {
            Violated?.Invoke(map, e: new InvariantViolationEventArgs(violation));
        }
        catch (Exception error)
        {
            if (!swallowFailures)
            {
                ReportFault(map, fault: FormatFault("report", tokenEvent: tokenEvent, day: SafeDay(map), error: error));
            }
        }

        try
        {
            Debug.Fail(violation.ToString());
        }
        catch (Exception error)
        {
            if (!swallowFailures)
            {
                ReportFault(map, fault: FormatFault("report", tokenEvent: tokenEvent, day: SafeDay(map), error: error));
            }
        }
    }

    private void ReportFault(StrategicMap? map, InvariantViolation fault)
    {
        if (map is not null)
        {
            ReportOne(map, violation: fault, tokenEvent: null, swallowFailures: true);
            return;
        }

        try
        {
            HostLog.InvariantBroken(RtlHost.LoggerFor("OpenAoW.Invariants"), rule: fault.Rule, day: fault.Day, subject: fault.Subject, text: fault.Message);
        }
        catch
        {
            // A failing logger must not escape the checker barrier.
        }

        try
        {
            Violated?.Invoke(null, e: new InvariantViolationEventArgs(fault));
        }
        catch
        {
            // A failing subscriber must not escape the checker barrier.
        }

        try
        {
            Debug.Fail(fault.ToString());
        }
        catch
        {
            // A failing trace listener must not escape the checker barrier.
        }
    }

    private static InvariantViolation FormatFault(string source, TokenEvent? tokenEvent, int day, Exception? error)
    {
        string eventName = tokenEvent?.GetType().Name ?? "(none)";
        string errorName = error?.GetType().Name ?? nameof(Exception);
        string message = error?.Message ?? "";
        return new InvariantViolation(
            Rule: CheckerFaultRule,
            Key: $"{CheckerFaultRule}:{source}:{eventName}:{errorName}",
            Day: day,
            Subject: $"{source} after {eventName}",
            Message: $"{errorName}: {message}");
    }

    private static int SafeDay(StrategicMap? map)
    {
        try
        {
            return map?.Day ?? 0;
        }
        catch
        {
            return 0;
        }
    }

    private HashSet<string> ReportedFor(StrategicMap map)
    {
        HashSet<string>? found = null;
        for (int i = _reported.Count - 1; i >= 0; i--)
        {
            if (!_reported[i].Map.TryGetTarget(out StrategicMap? target))
            {
                _reported.RemoveAt(i);
            }
            else if (ReferenceEquals(target, map))
            {
                found = _reported[i].Keys;
            }
        }

        if (found is null)
        {
            found = [];
            _reported.Add((new WeakReference<StrategicMap>(map), found));
        }

        return found;
    }

    private sealed class ExtraRuleScope(InvariantChecks checks, InvariantRule? previous) : IDisposable
    {
        public void Dispose() => checks._extraRuleForTest = previous;
    }
}
