using Aow.Formats.Tree;
using Aow.Game.AI;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Host;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;

namespace Aow.Game.Recording;

/// <summary>
/// Replays a <see cref="RecordedStream"/> (issue 343, step 2). Host actions marked
/// <c>outsideStream</c> are re-run through the host callback, and the input events those actions
/// added are skipped because re-running the action adds them again. In
/// <see cref="TokenReplayMode.Injected"/> mode every other input event is materialized from its
/// recorded document node and injected into its recorded queue. In
/// <see cref="TokenReplayMode.LiveAI"/> mode AI-origin inputs are skipped so the live AI produces
/// them, while recorded human and host inputs are injected at their recorded places.
/// </summary>
/// <remarks>
/// <para>
/// Production callers construct the injector through <see cref="FromFile"/>, which parses the
/// stream, builds the schedule, decodes event documents and materializes events on an
/// <see cref="IsolatedThread"/> while the game thread waits, so replay adds no identity hash to the
/// game thread (#417). The public <see cref="RecordedStream"/> constructor is a test seam that
/// builds its schedule on the calling thread. No hashed table keyed by a live game object is used.
/// </para>
/// </remarks>
public sealed class TokenInjector : IDisposable
{
    private const int DefaultStallFrames = 60;
    private const int DefaultActiveStallFrames = 4_000;

    private readonly StrategicMap _map;
    private readonly GameEngine _engine;
    private readonly TokenExecutor _executor;
    private readonly Func<RecordedHostAction, bool>? _runHostAction;
    private readonly Func<RecordedInput, TokenEvent>? _customMaterialize;
    private readonly IsolatedThread _isolated;
    private readonly List<ScheduledStep> _steps;
    private readonly List<RecordedInput> _skippedAIInputs;
    private readonly int _stallFrames;
    private readonly int _activeStallFrames;
    private int _nextIndex;
    private int _completedExecutions;
    private ProgressSnapshot _lastProgress;
    private bool _hasProgress;
    private int _idleFrames;
    private int _stalledActiveFrames;
    private bool _checkedSkippedOrigins;
    private bool _disposed;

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
        int activeStallFrames = DefaultActiveStallFrames)
        : this(
            map,
            schedule: BuildSchedule(stream, mode: mode),
            isolated: new IsolatedThread("Token injector"),
            runHostAction: runHostAction,
            materialize: materialize,
            stallFrames: stallFrames,
            activeStallFrames: activeStallFrames,
            mode: mode)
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
        TokenReplayMode mode)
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
        _skippedAIInputs = schedule.SkippedAIInputs;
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
        TokenExecutor.TokenEventExecuted += OnExecuted;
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
        int activeStallFrames = DefaultActiveStallFrames)
    {
        IsolatedThread isolated = new("Token injector");
        try
        {
            (Schedule? schedule, string? error) = isolated.Run(() =>
            {
                RecordedStream stream = RecordedStream.ParseFile(path, step: step);
                return BuildSchedule(stream, mode: mode);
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
                    mode: mode);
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

    /// <summary>Input events injected so far.</summary>
    public int InjectedCount { get; private set; }

    /// <summary>Outside-stream host actions re-run so far.</summary>
    public int HostActionsRun { get; private set; }

    /// <summary>True when every scheduled input and host action has been injected or run.</summary>
    public bool IsExhausted => _nextIndex >= _steps.Count;

    /// <summary>True when replay stopped because a scheduled place was passed, an AI-origin input targeted a human seat, or no progress happened inside the stall window.</summary>
    public bool IsStalled { get; private set; }

    /// <summary>Names the waiting step and game state when <see cref="IsStalled"/> is true.</summary>
    public string? StallReason { get; private set; }

    /// <summary>
    /// Runs any leading outside-stream host actions that belong to initial setup before the first
    /// day save: <c>equip-items</c>, <c>research-spell</c> and the initial <c>cast-global</c>.
    /// Applies the same day, queue and busy gates as <see cref="Step"/>.
    /// </summary>
    public void RunInitialActions()
    {
        if (IsStalled)
        {
            return;
        }

        bool ranInitialCast = false;
        while (_nextIndex < _steps.Count && _steps[_nextIndex].HostAction is { } action)
        {
            bool isInitial = action.Action is "equip-items" or "research-spell"
                || (action.Action == "cast-global" && !ranInitialCast && action.Counter == 0 && action.AddsAtStart == 0);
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

            if (!CanRunHostActionNow())
            {
                SetStall($"initial host action '{action.Action}' (line {action.LineNumber}, day {action.Day}, counter {action.Counter}) was not ready at day {_map.Day}, seat {CurrentSeatNumber()}, counter {_executor.TokenCounter}");
                return;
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
                ranInitialCast = true;
            }

            _nextIndex += 1;
            HostActionsRun += 1;
        }
    }

    /// <summary>
    /// Called once per frame before <see cref="StrategicMap.NewFrame"/>. Injects the next due
    /// event or re-runs the next due outside-stream host action, and tracks progress stalls.
    /// </summary>
    public void Step()
    {
        if (IsStalled)
        {
            return;
        }

        ValidateSkippedOrigins();
        if (IsStalled)
        {
            return;
        }

        bool acted = false;
        while (_nextIndex < _steps.Count)
        {
            ScheduledStep step = _steps[_nextIndex];
            if (step.HostAction is { } action)
            {
                if (_map.Day > action.Day)
                {
                    SetStall($"passed recorded day for host action '{action.Action}' (line {action.LineNumber}, day {action.Day}, counter {action.Counter}) at day {_map.Day}, seat {CurrentSeatNumber()}, counter {_executor.TokenCounter}");
                    return;
                }

                if (!CanRunHostAction(action))
                {
                    break;
                }

                if (_runHostAction is null)
                {
                    throw new InvalidOperationException($"Recorded outside-stream host action '{action.Action}' (line {action.LineNumber}) has no replay handler.");
                }

                bool ran;
                _map.SynchronizeBegin();
                try
                {
                    ran = _runHostAction(action);
                }
                finally
                {
                    _map.SynchronizeEnd();
                }

                if (!ran)
                {
                    break;
                }

                _nextIndex += 1;
                HostActionsRun += 1;
                acted = true;
                continue;
            }

            RecordedInput input = step.Input!;
            if (_map.Day > input.Day)
            {
                SetStall($"passed recorded day for {input.ClassName} (line {input.LineNumber}, seat {PlayerIdExtensions.ToOriginal(input.Seat)}, day {input.Day}, counter {input.Counter}) at day {_map.Day}, seat {CurrentSeatNumber()}, counter {_executor.TokenCounter}");
                return;
            }

            if (!CanInject(input))
            {
                break;
            }

            Inject(step);
            _nextIndex += 1;
            InjectedCount += 1;
            acted = true;

            if (!SharesLocalBatch(input))
            {
                break;
            }
        }

        ObserveProgress(acted);
    }

    private void OnExecuted(object? sender, TokenEventExecutedEventArgs e)
    {
        if (ReferenceEquals(sender, _executor) && e.Result is ExecuteResult.Done or ExecuteResult.DoneHalt)
        {
            _completedExecutions += 1;
        }
    }

    private void ValidateSkippedOrigins()
    {
        if (_checkedSkippedOrigins)
        {
            return;
        }

        _checkedSkippedOrigins = true;
        if (Mode != TokenReplayMode.LiveAI || HeadlessHooks.HandSeatToAI(PlayerType.Human))
        {
            return;
        }

        for (int i = 0; i < _skippedAIInputs.Count; i++)
        {
            RecordedInput skipped = _skippedAIInputs[i];
            if (skipped.Queue != TokenEventQueue.Player || skipped.Seat is not { } seat)
            {
                continue;
            }

            Player? player = _map.Players.GetPlayers(seat);
            if (player?.PlayerType == PlayerType.Human)
            {
                int seatNumber = PlayerIdExtensions.ToOriginal(seat);
                SetStall($"recorded ai-origin input {skipped.ClassName} (line {skipped.LineNumber}, day {skipped.Day}, counter {skipped.Counter}) targets human seat {seatNumber}");
                return;
            }
        }
    }

    private static Schedule BuildSchedule(RecordedStream stream, TokenReplayMode mode)
    {
        List<RecordedHostAction> outsideActions = [.. stream.HostActions.Where(static action => action.OutsideStream)];
        List<ScheduledStep> steps = [];
        List<RecordedInput> skippedAIInputs = [];
        foreach (RecordedHostAction action in outsideActions)
        {
            steps.Add(new ScheduledStep(clockIndex: action.AddsAtStart, kind: 0, lineNumber: action.LineNumber, hostAction: action, input: null));
        }

        foreach (RecordedInput input in stream.Inputs)
        {
            if (CoveredByOutsideAction(input.AddIndex, outsideActions: outsideActions))
            {
                continue;
            }

            if (mode == TokenReplayMode.LiveAI && input.Origin == TokenEventOrigin.AI)
            {
                skippedAIInputs.Add(input);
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
        return new Schedule(steps, skippedAIInputs);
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

    private bool CanRunHostActionNow()
    {
        return _map.CombatMap is null
            && !_executor.State.Contains(TokenExecutorStates.Executing)
            && _executor.SystemEvents.Count == 0
            && !AnyQueuedEvents()
            && (_map.Players.GetPlayers(_map.CurrentPlayer) is not { } current || !current.GetBusy());
    }

    private bool CanRunHostAction(RecordedHostAction action)
        => _map.Day == action.Day && CanRunHostActionNow();

    private bool CanInject(RecordedInput input)
    {
        if (_map.Day != input.Day)
        {
            return false;
        }

        if (input.Queue == TokenEventQueue.System)
        {
            return !_executor.State.Contains(TokenExecutorStates.Executing)
                && _executor.SystemEvents.Count == 0
                && (_map.PlayMode != PlayMode.Simultaneous || _executor.Round >= input.AddRound);
        }

        if (input.Queue != TokenEventQueue.Player || input.Seat is not { } seat)
        {
            throw new InvalidDataException($"Recorded input at line {input.LineNumber} has unsupported queue '{input.Queue}' or missing seat.");
        }

        if (_map.CombatMap is { } combat)
        {
            return combat.EndTurnPending
                && combat.Effects.Count == 0
                && combat.CurrentPlayer == seat
                && _map.TokenManager!.PlayerReady(seat);
        }

        Player? player = _map.Players.GetPlayers(seat);
        bool pbemReady = _map.PlayerControl is not PbemPlayerControl
            || player?.PlayerType != PlayerType.Human
            || (_map.SeatedPlayer == seat && (input.ClassName != "EndTurnTokenEvent" || !_map.RequestCombatType || !_map.HasPendingEventLogs));
        return player is not null
            && !player.GetBusy()
            && _map.TokenManager!.PlayerReady(seat)
            && (_map.PlayMode == PlayMode.Simultaneous
                ? _executor.Round >= input.AddRound
                : _map.CurrentPlayer == seat && pbemReady);
    }

    private bool SharesLocalBatch(RecordedInput previous)
    {
        if (_nextIndex >= _steps.Count || previous.Queue != TokenEventQueue.Player || previous.Seat is not { } seat)
        {
            return false;
        }

        if (_steps[_nextIndex].Input is not { } next || next.Queue != TokenEventQueue.Player || next.Seat != seat)
        {
            return false;
        }

        TokenControl? control = _map.TokenManager!.GetTokenControl(seat);
        return control is not null
            && control.Local()
            && next.Day == previous.Day
            && next.AddRound == previous.AddRound
            && next.Counter == previous.Counter + 1;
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
            (TokenEvent? materialized, string? error) = _isolated.Run(() =>
            {
                step.DecodedTree ??= TokenEventDocument.ReadTree(input.EventDocument, className: input.ClassName);
                return TokenEventDocument.Materialize(step.DecodedTree, className: input.ClassName, engine: _engine);
            });
            if (error is not null || materialized is null)
            {
                throw new InvalidDataException($"Failed to materialize {input.ClassName} (events.jsonl line {input.LineNumber}): {error ?? "null event"}");
            }

            tokenEvent = materialized;
        }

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

        _ = tokenEvent.Release();
    }

    private void ObserveProgress(bool acted)
    {
        ProgressSnapshot current = new(
            Counter: _executor.TokenCounter,
            CompletedExecutions: _completedExecutions,
            Day: _map.Day,
            CurrentSeat: CurrentSeatNumber(),
            NextIndex: _nextIndex);
        bool changed = acted || !_hasProgress || current != _lastProgress;
        _lastProgress = current;
        _hasProgress = true;
        if (changed)
        {
            _idleFrames = 0;
            _stalledActiveFrames = 0;
            return;
        }

        if (IsWaitingOnActiveWork())
        {
            _idleFrames = 0;
            _stalledActiveFrames += 1;
            if (_stalledActiveFrames < _activeStallFrames)
            {
                return;
            }

            SetStall(FormatStallReason(activeTimeout: true));
            return;
        }

        _stalledActiveFrames = 0;
        _idleFrames += 1;
        if (_idleFrames < _stallFrames)
        {
            return;
        }

        SetStall(FormatStallReason(activeTimeout: false));
    }

    private bool IsWaitingOnActiveWork()
    {
        bool liveAIBusy = Mode == TokenReplayMode.LiveAI
            && (_map.AIExecutor.Status.Contains(AIExecutorStatuses.Enabled)
                || _map.CombatMap is { AI.Status: not BattleAI.AIStatus.Idle });
        if (liveAIBusy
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

        return _map.Players.GetPlayers(_map.CurrentPlayer) is { } current && current.GetBusy();
    }

    private int CurrentSeatNumber()
        => PlayerIdExtensions.ToOriginal(_map.CombatMap is { } activeCombat ? activeCombat.CurrentPlayer : _map.CurrentPlayer);

    private string FormatStallReason(bool activeTimeout)
    {
        int currentSeat = CurrentSeatNumber();
        string prefix = activeTimeout ? $"stalled without progress for {_activeStallFrames} active frames" : "stalled";
        if (_nextIndex < _steps.Count)
        {
            ScheduledStep waiting = _steps[_nextIndex];
            return waiting.HostAction is { } action
                ? $"{prefix} waiting for host action '{action.Action}' (line {action.LineNumber}, day {action.Day}, counter {action.Counter}) at day {_map.Day}, seat {currentSeat}, counter {_executor.TokenCounter}"
                : $"{prefix} waiting for {waiting.Input!.ClassName} (line {waiting.Input.LineNumber}, seat {PlayerIdExtensions.ToOriginal(waiting.Input.Seat)}, day {waiting.Input.Day}, counter {waiting.Input.Counter}) at day {_map.Day}, seat {currentSeat}, counter {_executor.TokenCounter}";
        }

        return $"{prefix} after exhausting all {TotalScheduledInputs} recorded inputs at day {_map.Day}, seat {currentSeat}, counter {_executor.TokenCounter}";
    }

    private void SetStall(string reason)
    {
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
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        TokenExecutor.TokenEventExecuted -= OnExecuted;
        _isolated.Dispose();
    }

    private readonly record struct ProgressSnapshot(int Counter, int CompletedExecutions, int Day, int CurrentSeat, int NextIndex);

    private sealed class Schedule(List<ScheduledStep> steps, List<RecordedInput> skippedAIInputs)
    {
        public List<ScheduledStep> Steps { get; } = steps;

        public List<RecordedInput> SkippedAIInputs { get; } = skippedAIInputs;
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
