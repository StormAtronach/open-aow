using System.Globalization;
using Aow.Formats.Tree;
using Aow.Game.AI;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Recording;

/// <summary>
/// Replays a <see cref="RecordedStream"/> (issue 343, step 2). Host actions marked
/// <c>outsideStream</c> are re-run through the host callback, and the input events those actions
/// added are skipped because re-running the action adds them again. In
/// <see cref="TokenReplayMode.Injected"/> mode every other input event is materialized from its
/// recorded document node and injected into its recorded queue. In
/// <see cref="TokenReplayMode.LiveAI"/> mode AI-origin inputs stay in the schedule for live add
/// verification while the live AI produces them, and recorded human and host inputs are injected
/// at their recorded add clock (<c>addIndex</c>), token counter (<c>addCounter</c>) and add day
/// (<c>addDay</c>).
/// </summary>
/// <remarks>
/// <para>
/// Production callers construct the injector through <see cref="FromFile"/>, which parses the
/// stream, builds the schedule, decodes event documents and materializes events on an
/// <see cref="IsolatedThread"/> while the game thread waits, so replay adds no identity hash to the
/// game thread (#417). The public constructor taking a <see cref="RecordedStream"/> is a test seam
/// that builds its schedule on the calling thread. No hashed table keyed by a live game object is
/// used.
/// </para>
/// </remarks>
public sealed class TokenInjector : IDisposable
{
    private const int DefaultStallFrames = 60;
    // Calibrated from the 14-scenario oracle corpus peak (429 active no-progress frames in
    // large_igor): 2_000 frames leaves a 4.66x margin while bounding wedged loops.
    private const int DefaultActiveStallFrames = 2_000;

    private readonly StrategicMap _map;
    private readonly GameEngine _engine;
    private readonly TokenExecutor _executor;
    private readonly Func<RecordedHostAction, bool>? _runHostAction;
    private readonly Func<RecordedInput, TokenEvent>? _customMaterialize;
    private readonly IsolatedThread _isolated;
    private readonly List<ScheduledStep> _steps;
    private readonly List<RecordedInput> _expectedAIInputs;
    private readonly int _stallFrames;
    private readonly int _activeStallFrames;
    private int _nextIndex;
    private int _nextExpectedAIIndex;
    private int _completedExecutions;
    private bool _hasPlace;
    private int _placeDay;
    private int _placeCounter;
    private long _placeAdds;
    private int _placeRound;
    private int _framesAtPlace;
    private ProgressSnapshot _lastProgress;
    private bool _hasProgress;
    private int _noProgressFrames;
    private int _idleFrames;
    private int _stalledActiveFrames;
    private bool _isDisposed;

    /// <summary>
    /// Test seam that accepts an in-memory <see cref="RecordedStream"/> and builds its replay
    /// schedule on the calling thread. Production replay uses <see cref="FromFile"/> so parsing and
    /// schedule creation stay on <see cref="IsolatedThread"/> (#417).
    /// </summary>
    public TokenInjector(
        StrategicMap map,
        RecordedStream stream,
        Func<RecordedHostAction, bool>? runHostAction = null,
        Func<RecordedInput, TokenEvent>? materialize = null,
        int stallFrames = DefaultStallFrames,
        TokenReplayMode mode = TokenReplayMode.Injected,
        int activeStallFrames = DefaultActiveStallFrames,
        long initialAddCount = 0,
        long? endAddIndexExclusive = null,
        int startHostActionIndex = 0,
        int? endHostActionIndexExclusive = null)
        : this(
            map,
            schedule: BuildSchedule(
                stream,
                mode: mode,
                startAddIndex: initialAddCount,
                endAddIndexExclusive: endAddIndexExclusive,
                startHostActionIndex: startHostActionIndex,
                endHostActionIndexExclusive: endHostActionIndexExclusive),
            isolated: new IsolatedThread("Token injector"),
            runHostAction: runHostAction,
            materialize: materialize,
            stallFrames: stallFrames,
            activeStallFrames: activeStallFrames,
            mode: mode,
            initialAddCount: initialAddCount)
    {
    }

    private TokenInjector(
        StrategicMap map,
        Schedule schedule,
        IsolatedThread isolated,
        Func<RecordedHostAction, bool>? runHostAction,
        Func<RecordedInput, TokenEvent>? materialize,
        int stallFrames,
        int activeStallFrames,
        TokenReplayMode mode,
        long initialAddCount)
    {
        _map = map;
        _executor = (map.TokenManager ?? throw new InvalidOperationException("The map has no token manager.")).TokenExecutor;
        _engine = map.GetEngine() ?? throw new InvalidOperationException("The map has no engine.");
        _runHostAction = runHostAction;
        _customMaterialize = materialize;
        _stallFrames = stallFrames;
        _activeStallFrames = activeStallFrames;
        Mode = mode;
        _isolated = isolated;
        _steps = schedule.Steps;
        _expectedAIInputs = schedule.ExpectedAIInputs;
        AddCount = initialAddCount;
        int scheduledInputs = 0;
        int scheduledActions = 0;
        for (int i = 0; i < _steps.Count; i++)
        {
            if (_steps[i].Input is not null)
            {
                scheduledInputs += 1;
            }
            else if (_steps[i].HostAction is not null)
            {
                scheduledActions += 1;
            }
        }

        TotalScheduledInputs = scheduledInputs;
        TotalScheduledHostActions = scheduledActions;
        StartHostActionIndex = schedule.StartHostActionIndex;
        _ = SyncFramesAtPlace();
        TokenExecutor.TokenEventAdded += OnAdded;
        TokenExecutor.TokenEventExecuted += OnExecuted;
        TokenExecutor.ProcessStarting += OnProcessStarting;
        TokenExecutor.ProcessCompleted += OnProcessCompleted;
    }

    /// <summary>
    /// Parses <paramref name="path"/> and builds the replay schedule on the injector's isolated
    /// thread so setup adds no identity hash to the game thread (#417).
    /// </summary>
    public static TokenInjector FromFile(
        StrategicMap map,
        string path,
        int? step = null,
        Func<RecordedHostAction, bool>? runHostAction = null,
        int stallFrames = DefaultStallFrames,
        TokenReplayMode mode = TokenReplayMode.Injected,
        int activeStallFrames = DefaultActiveStallFrames,
        long initialAddCount = 0,
        long? endAddIndexExclusive = null,
        int startHostActionIndex = 0,
        int? endHostActionIndexExclusive = null)
    {
        IsolatedThread isolated = new("Token injector");
        try
        {
            (Schedule? schedule, string? error) = isolated.Run(() =>
            {
                RecordedStream stream = RecordedStream.ParseFile(path, step: step);
                return BuildSchedule(
                    stream,
                    mode: mode,
                    startAddIndex: initialAddCount,
                    endAddIndexExclusive: endAddIndexExclusive,
                    startHostActionIndex: startHostActionIndex,
                    endHostActionIndexExclusive: endHostActionIndexExclusive);
            });
            return error is not null || schedule is null
                ? throw new InvalidDataException($"Failed to load recorded token events from {path}: {error ?? "null schedule"}")
                : new TokenInjector(
                    map,
                    schedule: schedule,
                    isolated: isolated,
                    runHostAction: runHostAction,
                    materialize: null,
                    stallFrames: stallFrames,
                    activeStallFrames: activeStallFrames,
                    mode: mode,
                    initialAddCount: initialAddCount);
        }
        catch
        {
            isolated.Dispose();
            throw;
        }
    }

    /// <summary>Whether replay suppresses AI and injects all inputs, or injects human and host inputs while the AI plays.</summary>
    public TokenReplayMode Mode { get; }

    /// <summary>Input events scheduled for direct injection (excluding adds inside re-run outside-stream actions).</summary>
    public int TotalScheduledInputs { get; }

    /// <summary>Outside-stream host actions scheduled to re-run.</summary>
    public int TotalScheduledHostActions { get; }

    /// <summary>Host action start index configured for this replay slice.</summary>
    public int StartHostActionIndex { get; }

    /// <summary>Current add clock count tracked by this injector.</summary>
    public long AddCount { get; private set; }

    /// <summary>Input events injected so far.</summary>
    public int InjectedCount { get; private set; }

    /// <summary>Outside-stream host actions re-run so far.</summary>
    public int HostActionsRun { get; private set; }

    /// <summary>AI-origin input lines kept for live-AI add verification.</summary>
    public int KeptAICount => _expectedAIInputs.Count;

    /// <summary>Kept AI-origin input lines observed and matched during live-AI replay.</summary>
    public int SeenAICount { get; private set; }

    /// <summary>Longest run of consecutive frames with no change in progress state.</summary>
    public int MaxNoProgressFrames { get; private set; }

    /// <summary>Longest run of consecutive active-work frames with no change in progress state.</summary>
    public int MaxActiveNoProgressFrames { get; private set; }

    /// <summary>True when every scheduled input, host action and kept AI-origin input has been processed.</summary>
    public bool IsExhausted => _nextIndex >= _steps.Count && SeenAICount >= _expectedAIInputs.Count;

    /// <summary>True when replay stopped because a scheduled place was passed, a live add diverged from a skipped AI-origin input, kept AI-origin inputs were left unseen, or no progress happened inside the stall window.</summary>
    public bool IsStalled { get; private set; }

    /// <summary>Names the waiting step and game state when <see cref="IsStalled"/> is true.</summary>
    public string? StallReason { get; private set; }

    /// <summary>Records an external replay stall reason (for example, an invalid segment start).</summary>
    public void Stall(string reason) => SetStall(reason);

    /// <summary>
    /// Called when the replay loop finishes to fail loudly if any kept AI-origin input was never
    /// observed on the live add clock (issue 343, step 3 entry item 3).
    /// </summary>
    public void VerifyComplete()
    {
        if (IsStalled || SeenAICount >= _expectedAIInputs.Count)
        {
            return;
        }

        int missingIndex = _nextExpectedAIIndex < _expectedAIInputs.Count ? _nextExpectedAIIndex : SeenAICount;
        RecordedInput missing = _expectedAIInputs[missingIndex];
        int remaining = _expectedAIInputs.Count - SeenAICount;
        SetStall(
            $"replay ended with {remaining} unobserved ai-origin input(s), first missing: {missing.ClassName} " +
            $"(line {missing.LineNumber}, queue {missing.Queue}, seat {FormatSeat(missing.Seat)}, " +
            $"addIndex {missing.AddIndex}, addDay {missing.AddDay}, addCounter {missing.AddCounter}, addFrames {missing.AddFrames})");
    }

    /// <summary>Names the currently waiting scheduled step (or exhaustion summary) for diagnostics and watchdog timeouts.</summary>
    public string DescribeWaitingStep()
    {
        if (_nextIndex < _steps.Count)
        {
            ScheduledStep waitingStep = _steps[_nextIndex];
            return waitingStep.HostAction is { } action
                ? $"waiting for host action '{action.Action}' (line {action.LineNumber}, day {action.Day}, counter {action.Counter}, addsAtStart {action.AddsAtStart}, addFrames {action.AddFrames})"
                : $"waiting for {waitingStep.Input!.ClassName} (line {waitingStep.Input.LineNumber}, seat {FormatSeat(waitingStep.Input.Seat)}, addDay {waitingStep.Input.AddDay}, day {FormatOptionalInt(waitingStep.Input.Day)}, addCounter {waitingStep.Input.AddCounter}, counter {FormatOptionalInt(waitingStep.Input.Counter)}, addIndex {waitingStep.Input.AddIndex}, addFrames {waitingStep.Input.AddFrames})";
        }

        if (_nextExpectedAIIndex < _expectedAIInputs.Count)
        {
            RecordedInput expected = _expectedAIInputs[_nextExpectedAIIndex];
            return $"waiting for kept ai-origin {expected.ClassName} (line {expected.LineNumber}, seat {FormatSeat(expected.Seat)}, addDay {expected.AddDay}, addCounter {expected.AddCounter}, addIndex {expected.AddIndex}, addFrames {expected.AddFrames})";
        }

        return $"exhausted all {TotalScheduledInputs} recorded inputs, {TotalScheduledHostActions} host actions and {KeptAICount} kept ai inputs";
    }

    /// <summary>
    /// Runs any leading outside-stream host actions that belong to initial setup before the first
    /// day save: <c>equip-items</c>, <c>research-spell</c> and the initial <c>cast-global</c>.
    /// Checks the recorded day, token counter and add clock.
    /// </summary>
    public void RunInitialActions()
    {
        if (IsStalled)
        {
            return;
        }

        bool hasRunInitialCast = false;
        while (!IsStalled && _nextIndex < _steps.Count && _steps[_nextIndex].HostAction is { } action)
        {
            bool isInitial = action.Action is "equip-items" or "research-spell"
                || (action.Action == "cast-global" && !hasRunInitialCast && action.Counter == 0 && action.AddsAtStart == 0);
            if (!isInitial)
            {
                break;
            }

            if (_map.Day > action.Day)
            {
                SetStall($"passed recorded day for initial host action '{action.Action}' (line {action.LineNumber}, day {action.Day}, counter {action.Counter}) at day {_map.Day}, seat {CurrentSeatNumber()}, counter {_executor.TokenCounter}");
                return;
            }

            if (_map.Day < action.Day)
            {
                break;
            }

            if (AddCount > action.AddsAtStart)
            {
                SetStall($"add clock {AddCount} passed recorded addsAtStart {action.AddsAtStart} for initial host action '{action.Action}' (line {action.LineNumber}, day {action.Day}, counter {action.Counter}) at day {_map.Day}, seat {CurrentSeatNumber()}, counter {_executor.TokenCounter}");
                return;
            }

            if (AddCount < action.AddsAtStart)
            {
                break;
            }

            if (_executor.TokenCounter > action.Counter)
            {
                SetStall($"token counter {_executor.TokenCounter} passed recorded counter {action.Counter} for initial host action '{action.Action}' (line {action.LineNumber}, day {action.Day}) at day {_map.Day}, seat {CurrentSeatNumber()}, addClock {AddCount}");
                return;
            }

            if (_executor.TokenCounter < action.Counter)
            {
                break;
            }

            int framesAtPlace = SyncFramesAtPlace();
            if (framesAtPlace > action.AddFrames)
            {
                SetStall($"frame count {framesAtPlace} passed recorded addFrames {action.AddFrames} for initial host action '{action.Action}' (line {action.LineNumber}, day {action.Day}, counter {action.Counter}) at day {_map.Day}, seat {CurrentSeatNumber()}, addClock {AddCount}");
                return;
            }

            if (framesAtPlace < action.AddFrames)
            {
                break;
            }

            if (_runHostAction is null)
            {
                throw new InvalidOperationException($"Recorded outside-stream host action '{action.Action}' (line {action.LineNumber}) has no replay handler.");
            }

            if (!_runHostAction(action))
            {
                throw new InvalidOperationException($"Initial outside-stream host action '{action.Action}' (line {action.LineNumber}) was not ready.");
            }

            if (action.Action == "cast-global")
            {
                hasRunInitialCast = true;
            }

            _nextIndex += 1;
            HostActionsRun += 1;
        }
    }

    /// <summary>
    /// Called once per frame before <see cref="StrategicMap.NewFrame"/>. Injects every consecutive
    /// due input across queues and seats before any execution runs, re-runs due outside-stream host
    /// actions, and tracks progress stalls.
    /// </summary>
    public void Step()
    {
        if (IsStalled)
        {
            return;
        }

        bool hasActed = false;
        while (!IsStalled && _nextIndex < _steps.Count)
        {
            int framesAtPlace = SyncFramesAtPlace();
            ScheduledStep step = _steps[_nextIndex];
            if (step.HostAction is { } action)
            {
                if (_map.Day > action.Day)
                {
                    SetStall($"passed recorded day for host action '{action.Action}' (line {action.LineNumber}, day {action.Day}, counter {action.Counter}) at day {_map.Day}, seat {CurrentSeatNumber()}, counter {_executor.TokenCounter}");
                    return;
                }

                if (AddCount > action.AddsAtStart)
                {
                    SetStall($"add clock {AddCount} passed recorded addsAtStart {action.AddsAtStart} for host action '{action.Action}' (line {action.LineNumber}, day {action.Day}, counter {action.Counter}) at day {_map.Day}, seat {CurrentSeatNumber()}, counter {_executor.TokenCounter}");
                    return;
                }

                if (_executor.TokenCounter > action.Counter)
                {
                    SetStall($"token counter {_executor.TokenCounter} passed recorded counter {action.Counter} for host action '{action.Action}' (line {action.LineNumber}, day {action.Day}) at day {_map.Day}, seat {CurrentSeatNumber()}, addClock {AddCount}");
                    return;
                }

                if (_map.Day == action.Day
                    && AddCount == action.AddsAtStart
                    && _executor.TokenCounter == action.Counter
                    && framesAtPlace > action.AddFrames)
                {
                    SetStall($"frame count {framesAtPlace} passed recorded addFrames {action.AddFrames} for host action '{action.Action}' (line {action.LineNumber}, day {action.Day}, counter {action.Counter}) at day {_map.Day}, seat {CurrentSeatNumber()}, addClock {AddCount}");
                    return;
                }

                if (!CanRunHostAction(action, framesAtPlace: framesAtPlace))
                {
                    break;
                }

                if (_runHostAction is null)
                {
                    throw new InvalidOperationException($"Recorded outside-stream host action '{action.Action}' (line {action.LineNumber}) has no replay handler.");
                }

                bool wasRun;
                _map.SynchronizeBegin();
                try
                {
                    wasRun = _runHostAction(action);
                }
                finally
                {
                    _map.SynchronizeEnd();
                }

                if (!wasRun)
                {
                    break;
                }

                _nextIndex += 1;
                HostActionsRun += 1;
                hasActed = true;
                continue;
            }

            RecordedInput input = step.Input!;
            if (_map.Day > input.AddDay)
            {
                SetStall($"passed recorded addDay for {input.ClassName} (line {input.LineNumber}, seat {FormatSeat(input.Seat)}, addDay {input.AddDay}, day {FormatOptionalInt(input.Day)}, addCounter {input.AddCounter}, counter {FormatOptionalInt(input.Counter)}) at day {_map.Day}, seat {CurrentSeatNumber()}, counter {_executor.TokenCounter}");
                return;
            }

            if (AddCount > input.AddIndex)
            {
                SetStall($"add clock {AddCount} passed recorded addIndex {input.AddIndex} for {input.ClassName} (line {input.LineNumber}, seat {FormatSeat(input.Seat)}, addDay {input.AddDay}, day {FormatOptionalInt(input.Day)}, addCounter {input.AddCounter}, counter {FormatOptionalInt(input.Counter)}) at day {_map.Day}, seat {CurrentSeatNumber()}, counter {_executor.TokenCounter}");
                return;
            }

            if (_executor.TokenCounter > input.AddCounter)
            {
                SetStall($"token counter {_executor.TokenCounter} passed recorded addCounter {input.AddCounter} for {input.ClassName} (line {input.LineNumber}, seat {FormatSeat(input.Seat)}, addDay {input.AddDay}, day {FormatOptionalInt(input.Day)}, addIndex {input.AddIndex}) at day {_map.Day}, seat {CurrentSeatNumber()}, addClock {AddCount}");
                return;
            }

            if (_map.Day == input.AddDay
                && AddCount == input.AddIndex
                && _executor.TokenCounter == input.AddCounter
                && (_map.PlayMode != PlayMode.Simultaneous || _executor.Round == input.AddRound)
                && framesAtPlace > input.AddFrames)
            {
                SetStall($"frame count {framesAtPlace} passed recorded addFrames {input.AddFrames} for {input.ClassName} (line {input.LineNumber}, seat {FormatSeat(input.Seat)}, addDay {input.AddDay}, addCounter {input.AddCounter}, addIndex {input.AddIndex}) at day {_map.Day}, seat {CurrentSeatNumber()}, counter {_executor.TokenCounter}");
                return;
            }

            if (!CanInject(input, framesAtPlace: framesAtPlace))
            {
                break;
            }

            Inject(step);
            _nextIndex += 1;
            InjectedCount += 1;
            hasActed = true;
        }

        if (IsStalled)
        {
            return;
        }

        ObserveProgress(hasActed);
    }

    private void OnAdded(object? sender, TokenEventAddedEventArgs e)
    {
        if (!ReferenceEquals(sender, _executor))
        {
            return;
        }

        long observedAddIndex = AddCount;
        AddCount += 1;
        _hasPlace = true;
        _placeDay = _map.Day;
        _placeCounter = _executor.TokenCounter;
        _placeAdds = AddCount;
        _placeRound = _executor.Round;
        _framesAtPlace = 0;
        if (IsStalled || _nextExpectedAIIndex >= _expectedAIInputs.Count)
        {
            return;
        }

        RecordedInput expected = _expectedAIInputs[_nextExpectedAIIndex];
        if (expected.AddIndex < observedAddIndex)
        {
            SetStall(
                $"add clock {observedAddIndex} passed unobserved ai-origin input {expected.ClassName} " +
                $"(line {expected.LineNumber}, queue {expected.Queue}, seat {FormatSeat(expected.Seat)}, addIndex {expected.AddIndex})");
            return;
        }

        if (expected.AddIndex != observedAddIndex)
        {
            return;
        }

        _nextExpectedAIIndex += 1;
        string actualClass = NameTable.Stored(e.TokenEvent.GetType());
        PlayerId? actualSeat = e.Queue == TokenEventQueue.Player ? e.Player : null;
        if (_executor.Executing || actualClass != expected.ClassName || actualSeat != expected.Seat || e.Queue != expected.Queue)
        {
            string kind = _executor.Executing ? "derived " : "";
            SetStall(
                $"live {kind}add at addIndex {observedAddIndex} did not match recorded ai-origin input (line {expected.LineNumber}): " +
                $"got {actualClass} (queue {e.Queue}, seat {FormatSeat(actualSeat)}), " +
                $"expected {expected.ClassName} (queue {expected.Queue}, seat {FormatSeat(expected.Seat)})");
            return;
        }

        SeenAICount += 1;
    }

    private void OnExecuted(object? sender, TokenEventExecutedEventArgs e)
    {
        if (ReferenceEquals(sender, _executor) && e.Result is ExecuteResult.Done or ExecuteResult.DoneHalt)
        {
            _completedExecutions += 1;
        }
    }

    private void OnProcessStarting(object? sender, EventArgs e)
    {
        if (ReferenceEquals(sender, _executor))
        {
            _ = SyncFramesAtPlace();
        }
    }

    private void OnProcessCompleted(object? sender, EventArgs e)
    {
        if (!ReferenceEquals(sender, _executor))
        {
            return;
        }

        int day = _map.Day;
        int counter = _executor.TokenCounter;
        int round = _executor.Round;
        if (_hasPlace && _placeDay == day && _placeCounter == counter && _placeAdds == AddCount && _placeRound == round)
        {
            _framesAtPlace += 1;
        }
        else
        {
            _hasPlace = true;
            _placeDay = day;
            _placeCounter = counter;
            _placeAdds = AddCount;
            _placeRound = round;
            _framesAtPlace = 0;
        }
    }

    private int SyncFramesAtPlace()
    {
        int day = _map.Day;
        int counter = _executor.TokenCounter;
        int round = _executor.Round;
        if (!_hasPlace || _placeDay != day || _placeCounter != counter || _placeAdds != AddCount || _placeRound != round)
        {
            _hasPlace = true;
            _placeDay = day;
            _placeCounter = counter;
            _placeAdds = AddCount;
            _placeRound = round;
            _framesAtPlace = 0;
        }

        return _framesAtPlace;
    }

    private static Schedule BuildSchedule(
        RecordedStream stream,
        TokenReplayMode mode,
        long startAddIndex = 0,
        long? endAddIndexExclusive = null,
        int startHostActionIndex = 0,
        int? endHostActionIndexExclusive = null)
    {
        List<RecordedHostAction> outsideActions = [];
        int hostActionEnd = endHostActionIndexExclusive ?? stream.HostActions.Count;
        for (int i = startHostActionIndex; i < stream.HostActions.Count && i < hostActionEnd; i++)
        {
            RecordedHostAction action = stream.HostActions[i];
            if (action.OutsideStream)
            {
                outsideActions.Add(action);
            }
        }

        List<ScheduledStep> steps = [];
        List<RecordedInput> expectedAIInputs = [];
        foreach (RecordedHostAction action in outsideActions)
        {
            steps.Add(new ScheduledStep(clockIndex: action.AddsAtStart, kind: 0, lineNumber: action.LineNumber, hostAction: action, input: null));
        }

        foreach (RecordedInput input in stream.Inputs)
        {
            if (input.AddIndex < startAddIndex || (endAddIndexExclusive is long limit && input.AddIndex >= limit))
            {
                continue;
            }

            if (CoveredByOutsideAction(input.AddIndex, outsideActions: outsideActions))
            {
                continue;
            }

            if (mode == TokenReplayMode.LiveAI && input.Origin == TokenEventOrigin.AI)
            {
                expectedAIInputs.Add(input);
                continue;
            }

            steps.Add(new ScheduledStep(clockIndex: input.AddIndex, kind: 1, lineNumber: input.LineNumber, hostAction: null, input: input));
        }

        steps.Sort(static (left, right) =>
        {
            int clock = left.ClockIndex.CompareTo(right.ClockIndex);
            if (clock != 0)
            {
                return clock;
            }

            int kind = left.Kind.CompareTo(right.Kind);
            return kind != 0 ? kind : left.LineNumber.CompareTo(right.LineNumber);
        });
        expectedAIInputs.Sort(static (left, right) =>
        {
            int clock = left.AddIndex.CompareTo(right.AddIndex);
            return clock != 0 ? clock : left.LineNumber.CompareTo(right.LineNumber);
        });
        return new Schedule(steps, expectedAIInputs: expectedAIInputs, startHostActionIndex: startHostActionIndex);
    }

    private static bool CoveredByOutsideAction(long addIndex, List<RecordedHostAction> outsideActions)
    {
        for (int i = 0; i < outsideActions.Count; i++)
        {
            RecordedHostAction action = outsideActions[i];
            if (addIndex >= action.AddsAtStart && addIndex < action.AddsAtStart + action.Adds)
            {
                return true;
            }
        }

        return false;
    }

    private bool CanRunHostAction(RecordedHostAction action, int framesAtPlace)
        => _map.CombatMap is null
            && AddCount == action.AddsAtStart
            && _executor.TokenCounter == action.Counter
            && _map.Day == action.Day
            && framesAtPlace == action.AddFrames;

    private bool CanInject(RecordedInput input, int framesAtPlace)
    {
        if (AddCount != input.AddIndex
            || _executor.TokenCounter != input.AddCounter
            || _map.Day != input.AddDay
            || (_map.PlayMode == PlayMode.Simultaneous && _executor.Round < input.AddRound)
            || framesAtPlace != input.AddFrames)
        {
            return false;
        }

        if (input.Queue == TokenEventQueue.System)
        {
            return true;
        }

        if (input.Queue != TokenEventQueue.Player || input.Seat is not { } seat)
        {
            throw new InvalidDataException($"Recorded input at line {input.LineNumber} has unsupported queue '{input.Queue}' or missing seat.");
        }

        TokenControl? control = _map.TokenManager!.GetTokenControl(seat);
        return control is not null && !control.Remote();
    }

    private void Inject(ScheduledStep step)
    {
        RecordedInput input = step.Input!;
        TokenEvent tokenEvent;
        if (_customMaterialize is not null)
        {
            tokenEvent = _customMaterialize(input);
        }
        else
        {
            (TokenEvent? decodedEvent, string? error) = _isolated.Run(() =>
            {
                step.DecodedTree ??= TokenEventDocument.ReadTree(input.EventDocument, className: input.ClassName);
                return TokenEventDocument.Materialize(step.DecodedTree, className: input.ClassName, engine: _engine);
            });
            if (error is not null || decodedEvent is null)
            {
                throw new InvalidDataException($"Failed to materialize {input.ClassName} (events.jsonl line {input.LineNumber}): {error ?? "null event"}");
            }

            tokenEvent = decodedEvent;
        }

        RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () =>
        {
            tokenEvent.TokenCounter = -1;
            if (input.Queue == TokenEventQueue.System)
            {
                _executor.AddSystemEvent(tokenEvent);
            }
            else
            {
                TokenControl control = _map.TokenManager!.GetTokenControl(input.Seat)
                    ?? throw new InvalidOperationException($"No token control for seat {input.Seat} (events.jsonl line {input.LineNumber}).");
                control.AddEvent(tokenEvent);
            }
        });
    }

    private void ObserveProgress(bool hasActed)
    {
        int waitingFrame = IsWaitingForAddFrames() ? _framesAtPlace : -1;
        ProgressSnapshot snapshot = new(
            Counter: _executor.TokenCounter,
            CompletedExecutions: _completedExecutions,
            AddCount: AddCount,
            Day: _map.Day,
            CurrentSeat: CurrentSeatNumber(),
            NextIndex: _nextIndex,
            WaitingFrame: waitingFrame);
        bool hasChanged = hasActed || !_hasProgress || snapshot != _lastProgress;
        _lastProgress = snapshot;
        _hasProgress = true;
        if (hasChanged)
        {
            _noProgressFrames = 0;
            _idleFrames = 0;
            _stalledActiveFrames = 0;
            return;
        }

        _noProgressFrames += 1;
        if (_noProgressFrames > MaxNoProgressFrames)
        {
            MaxNoProgressFrames = _noProgressFrames;
        }

        if (IsWaitingOnActiveWork())
        {
            _idleFrames = 0;
            _stalledActiveFrames += 1;
            if (_stalledActiveFrames > MaxActiveNoProgressFrames)
            {
                MaxActiveNoProgressFrames = _stalledActiveFrames;
            }

            if (_stalledActiveFrames < _activeStallFrames)
            {
                return;
            }

            SetStall(FormatStallReason(isActiveTimeout: true));
            return;
        }

        _stalledActiveFrames = 0;
        _idleFrames += 1;
        if (_idleFrames < _stallFrames)
        {
            return;
        }

        SetStall(FormatStallReason(isActiveTimeout: false));
    }

    private bool IsWaitingOnActiveWork()
    {
        bool isLiveAIBusy = Mode == TokenReplayMode.LiveAI
            && (_map.AIExecutor.Status.Contains(AIExecutorStatuses.Enabled)
                || _map.CombatMap is { AI.Status: not BattleAI.AIStatus.Idle });
        if (isLiveAIBusy
            || _executor.State.Contains(TokenExecutorStates.Executing)
            || _executor.SystemEvents.Count != 0
            || AnyQueuedEvents()
            || (_map.CombatMap is { } combat && (combat.Effects.Count != 0 || !combat.EndTurnPending)))
        {
            return true;
        }

        if (_nextIndex < _steps.Count && _steps[_nextIndex].Input is { Queue: TokenEventQueue.Player, Seat: { } seat })
        {
            Player? player = _map.Players.GetPlayers(seat);
            if (player is not null && (player.GetBusy() || !_map.TokenManager!.PlayerReady(seat)))
            {
                return true;
            }
        }

        return _map.Players.GetPlayers(_map.CurrentPlayer) is { } currentPlayer && currentPlayer.GetBusy();
    }

    private bool IsWaitingForAddFrames()
    {
        if (_nextIndex >= _steps.Count)
        {
            return false;
        }

        int framesAtPlace = SyncFramesAtPlace();
        ScheduledStep step = _steps[_nextIndex];
        if (step.HostAction is { } action)
        {
            return _map.Day == action.Day
                && AddCount == action.AddsAtStart
                && _executor.TokenCounter == action.Counter
                && framesAtPlace < action.AddFrames;
        }

        RecordedInput input = step.Input!;
        return _map.Day == input.AddDay
            && AddCount == input.AddIndex
            && _executor.TokenCounter == input.AddCounter
            && (_map.PlayMode != PlayMode.Simultaneous || _executor.Round == input.AddRound)
            && framesAtPlace < input.AddFrames;
    }

    private int CurrentSeatNumber()
        => PlayerIdExtensions.ToOriginal(_map.CombatMap is { } activeCombat ? activeCombat.CurrentPlayer : _map.CurrentPlayer);

    private static string FormatSeat(PlayerId? seat)
        => seat is { } player ? PlayerIdExtensions.ToOriginal(player).ToString(CultureInfo.InvariantCulture) : "none";

    private static string FormatOptionalInt(int? value)
        => value is int number ? number.ToString(CultureInfo.InvariantCulture) : "none";

    private string FormatStallReason(bool isActiveTimeout)
    {
        int currentSeat = CurrentSeatNumber();
        string prefix = isActiveTimeout ? $"stalled without progress for {_activeStallFrames} active frames" : "stalled";
        return $"{prefix} {DescribeWaitingStep()} at day {_map.Day}, seat {currentSeat}, counter {_executor.TokenCounter}, addClock {AddCount}, framesAtPlace {_framesAtPlace}";
    }

    private void SetStall(string reason)
    {
        if (IsStalled)
        {
            return;
        }

        IsStalled = true;
        StallReason = reason;
    }

    private bool AnyQueuedEvents()
    {
        TokenManager manager = _map.TokenManager!;
        for (int i = 0; i < manager.Count; i++)
        {
            if (manager.GetTokenControl(PlayerId.FromOriginal(i)) is { Count: > 0 })
            {
                return true;
            }
        }

        return false;
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        TokenExecutor.TokenEventAdded -= OnAdded;
        TokenExecutor.TokenEventExecuted -= OnExecuted;
        TokenExecutor.ProcessStarting -= OnProcessStarting;
        TokenExecutor.ProcessCompleted -= OnProcessCompleted;
        _isolated.Dispose();
    }

    private readonly record struct ProgressSnapshot(int Counter, int CompletedExecutions, long AddCount, int Day, int CurrentSeat, int NextIndex, int WaitingFrame);

    private sealed class Schedule(List<ScheduledStep> steps, List<RecordedInput> expectedAIInputs, int startHostActionIndex)
    {
        public List<ScheduledStep> Steps { get; } = steps;

        public List<RecordedInput> ExpectedAIInputs { get; } = expectedAIInputs;

        public int StartHostActionIndex { get; } = startHostActionIndex;
    }

    private sealed class ScheduledStep(long clockIndex, int kind, int lineNumber, RecordedHostAction? hostAction, RecordedInput? input)
    {
        public long ClockIndex { get; } = clockIndex;

        public int Kind { get; } = kind;

        public int LineNumber { get; } = lineNumber;

        public RecordedHostAction? HostAction { get; } = hostAction;

        public RecordedInput? Input { get; } = input;

        public ObjectNode? DecodedTree { get; set; }
    }
}
