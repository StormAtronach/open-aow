using System.Runtime.CompilerServices;
using Aow.Formats.Json;
using Aow.Formats.Tree;
using Aow.Game.AI;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Host;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Recording;

/// <summary>
/// Records the token event stream of one map (recordings.md 4, step 1 of issue 343). It writes
/// one line of minimal JSON to <c>trace.jsonl</c> after each executed event completes, and one
/// line to <c>events.jsonl</c> for each input event, in the order the inputs first executed, with
/// a marker line for each host action in that order.
/// </summary>
/// <remarks>
/// <para>
/// An input is an event added while the executor executes nothing. An event added while
/// <see cref="TokenExecutor.Executing"/> is true comes from the execution of the event that runs,
/// and is listed in that event's trace line as derived. The executor executes one event at a time
/// and never inside another's execution: only <see cref="TokenExecutor.Process"/> and the system
/// events execute, and both run from the frame. The recorder counts any nested execution in
/// <see cref="NestedCount"/> and marks its trace line.
/// </para>
/// <para>
/// The executor numbers events and adds the end of each local batch itself
/// (<see cref="TokenControl.PrefetchTokenEvents"/>), so those events have no add and are no input.
/// They are in the trace. The recorder reads the event, the executor's counters, the map's day and
/// both seeds, and changes none of them.
/// </para>
/// <para>
/// An input's document node comes from the tree its persistence writes when it is added,
/// with its token counter back at -1, the value of an added event. Inputs the game drops before
/// they execute keep their add-time capture and are written as unexecuted lines when the recorder
/// closes. The recorder maps the trees to document nodes and writes <c>events.jsonl</c> when it
/// stops, after the game, because the document backend fills caches the first time it maps a class
/// (<see cref="TokenEventDocument"/>). Reflection and the tree writer run on an
/// <see cref="IsolatedThread"/> for the same reason.
/// </para>
/// <para>
/// A fault of the recorder leaves the game state alone. Every handler catches it, the recorder
/// counts it in <see cref="FaultCount"/>, names the first in <see cref="Fault"/> and records
/// nothing more. Isolated work (capture, trace formatting and trace writing) and recorder
/// bookkeeping throw nothing on the game thread, so no recorder or trace-writer fault shifts the
/// game thread's identity hashes. An input whose document node fails to map gets a line with a
/// null <c>event</c> and its <c>documentError</c>.
/// </para>
/// </remarks>
public sealed class TokenRecorder : IDisposable
{
    private readonly StrategicMap _map;
    private readonly TokenExecutor _executor;
    private readonly EngineHooks _hooks;
    private readonly TextWriter _events;
    private readonly TextWriter _trace;
    private readonly Func<TokenEvent, Func<JsonObject>> _capture;
    private readonly List<PendingLine> _pending = [];
    private readonly Func<string?>? _site;
    private readonly Func<int>? _sampleHash;
    private readonly IsolatedThread _isolated;
    // Lists found by reference, not tables: a table hashes the event, and AOW0004 keeps identity
    // hashes out of product code (issue 417). An input the game drops without executing it stays
    // in the list. The desktop recorder of step 5 bounds it.
    private readonly List<InputEvent> _inputs = [];
    private readonly List<Execution> _running = [];
    private readonly Stack<Execution> _executing = [];
    private readonly Stack<HostAction> _hostActions = [];
    private long _executionsBegun;
    private bool _hasPlace;
    private int _placeDay;
    private int _placeCounter;
    private long _placeAdds;
    private int _placeRound;
    private int _framesAtPlace;
    private bool _isSubscribed;
    private bool _disposed;

    /// <param name="map">The map whose executor the recorder subscribes to.</param>
    /// <param name="events">Receives the input events, one line each.</param>
    /// <param name="trace">Receives the executed events, one line each.</param>
    /// <param name="capture">
    /// Takes an input event's state when it first executes and returns the writer of its document
    /// node, which runs when the recorder stops. Null captures the tree and maps it through the
    /// document backend (<see cref="TokenEventDocument"/>).
    /// </param>
    /// <param name="site">
    /// Names the code that adds an event, written as <c>site</c> on its line. Null writes no site.
    /// </param>
    /// <param name="recordHashSamples">
    /// Diagnostic mode (issue 417): samples <see cref="RuntimeHelpers.GetHashCode(object?)"/> on a
    /// fresh object on the game thread at each executed event and writes <c>hashSample</c> into
    /// <c>trace.jsonl</c>. Off for normal runs and never minted into baselines.
    /// </param>
    public TokenRecorder(StrategicMap map, TextWriter events, TextWriter trace, Func<TokenEvent, Func<JsonObject>>? capture = null, Func<string?>? site = null, bool recordHashSamples = false)
        : this(map, events: events, trace: trace, capture: capture, site: site, sampleHash: recordHashSamples ? SampleGameThreadHash : null)
    {
    }

    internal TokenRecorder(StrategicMap map, TextWriter events, TextWriter trace, Func<TokenEvent, Func<JsonObject>>? capture, Func<string?>? site, Func<int>? sampleHash)
    {
        _map = map;
        _executor = (map.TokenManager ?? throw new InvalidOperationException("The map has no token manager.")).TokenExecutor;
        _events = events;
        _trace = trace;
        GameEngine engine = map.GetEngine() ?? throw new InvalidOperationException("The map has no engine.");
        _hooks = engine.Hooks;
        _capture = capture ?? (tokenEvent =>
        {
            ObjectNode tree = TokenEventDocument.Capture(tokenEvent, engine: engine);
            string className = TokenEventDocument.ClassName(tokenEvent);
            return () => TokenEventDocument.AsAdded(TokenEventDocument.Write(tree, className: className));
        });
        _site = site;
        _sampleHash = sampleHash;
        _isolated = new IsolatedThread("Token recorder");
        _ = SyncFramesAtPlace();
        _hooks.TokenEventAdded += OnAdded;
        _hooks.TokenEventExecuting += OnExecuting;
        _hooks.TokenEventExecuted += OnExecuted;
        _hooks.TokenEventValidated += OnValidated;
        _hooks.ProcessStarting += OnProcessStarting;
        _hooks.ProcessCompleted += OnProcessCompleted;
        _isSubscribed = true;
    }

    private static int SampleGameThreadHash() => RuntimeHelpers.GetHashCode(new object());

    /// <summary>The input events recorded for <c>events.jsonl</c>.</summary>
    public int InputCount { get; private set; }

    /// <summary>The input events written as unexecuted when the recorder closed.</summary>
    public int UnexecutedInputCount { get; private set; }

    /// <summary>Total token event adds observed so far (the 0-based add clock).</summary>
    public long AddCount { get; private set; }

    /// <summary>The executed events written to <c>trace.jsonl</c>.</summary>
    public int ExecutedCount { get; private set; }

    /// <summary>The events added during an execution.</summary>
    public int DerivedCount { get; private set; }

    /// <summary>The executions that began inside another execution. The executor makes none.</summary>
    public int NestedCount { get; private set; }

    /// <summary>The host actions with a marker line in <c>events.jsonl</c>.</summary>
    public int HostActionCount { get; private set; }

    /// <summary>The faults of the recorder. After the first one it records nothing more.</summary>
    public int FaultCount { get; private set; }

    /// <summary>The first fault: where it happened, the exception type and its message.</summary>
    public string? Fault { get; private set; }

    /// <summary>
    /// Restores the add clock when resuming a recorded segment from a mid-game save (issue 343,
    /// step 3) so re-recorded <c>addIndex</c> values align with the source recording.
    /// </summary>
    public void RestoreAddCount(long addCount)
    {
        AddCount = addCount;
        _hasPlace = false;
        _framesAtPlace = 0;
        _ = SyncFramesAtPlace();
    }

    /// <summary>
    /// Marks a host action until the scope ends: a directed input of the headless host that stands
    /// in for a player. The events added in the scope have the origin
    /// <see cref="TokenEventOrigin.Host"/>, even when the action runs inside the AI's processing.
    /// A marker slot is reserved at scope start, so nested scopes keep their outer marker before
    /// their inner marker in <c>events.jsonl</c>. The marker records the action, whether it changes
    /// state outside the token stream (<paramref name="outsideStream"/>), the executor's counter,
    /// round, the day, add clock (<c>addsAtStart</c>) and frames at that place (<c>addFrames</c>)
    /// at its start, and the count of adds in the scope. Passing <paramref name="alwaysMarks"/> or
    /// <paramref name="outsideStream"/> writes the marker even with no add. Otherwise an action
    /// with no add leaves no marker.
    /// </summary>
    public HostInputScope HostInput(string action, bool alwaysMarks, bool outsideStream = false)
    {
        int addFrames = SyncFramesAtPlace();
        PendingLine? placeholder = null;
        if (_isSubscribed)
        {
            placeholder = new PendingLine(line: null, document: null, site: null);
            _pending.Add(placeholder);
        }

        _hostActions.Push(new HostAction(action, AlwaysMarks: alwaysMarks, OutsideStream: outsideStream, Counter: _executor.TokenCounter, Round: _executor.Round, Day: _map.Day, AddsAtStart: AddCount, AddFrames: addFrames, Placeholder: placeholder));
        return new HostInputScope(this);
    }

    private void EndHostInput()
    {
        if (!_hostActions.TryPop(out HostAction? action))
        {
            return;
        }

        if (!_isSubscribed || action.Placeholder is null)
        {
            RemovePending(action.Placeholder);
            return;
        }

        long adds = AddCount - action.AddsAtStart;
        if (adds == 0 && !action.AlwaysMarks && !action.OutsideStream)
        {
            RemovePending(action.Placeholder);
            return;
        }

        action.Placeholder.Line = new JsonObject()
            .Add("host", new JsonString(action.Name))
            .Add("outsideStream", new JsonBoolean(action.OutsideStream))
            .Add("counter", new JsonInteger(action.Counter))
            .Add("round", new JsonInteger(action.Round))
            .Add("day", new JsonInteger(action.Day))
            .Add("addsAtStart", new JsonInteger(action.AddsAtStart))
            .Add("adds", new JsonInteger(adds))
            .Add("addFrames", new JsonInteger(action.AddFrames));
        HostActionCount += 1;
    }

    private void RemovePending(PendingLine? target)
    {
        if (target is null)
        {
            return;
        }

        int index = _pending.FindIndex(item => ReferenceEquals(item, target));
        if (index >= 0)
        {
            _pending.RemoveAt(index);
        }
    }

    // An add is the AI's while the strategic AI executor processes, or while the battle AI holds
    // the turn of the add's seat. The battle AI stays Done until its end of turn succeeds, so
    // another seat's add in that window is human.
    private TokenEventOrigin Origin(PlayerId? player)
        => _hostActions.Count != 0 ? TokenEventOrigin.Host
            : _map.AIExecutor.Status.Contains(AIExecutorStatuses.Executing)
                || (_map.CombatMap is { AI.Status: BattleAI.AIStatus.Busy or BattleAI.AIStatus.Done } combat && (player is null || player == combat.CurrentPlayer))
            ? TokenEventOrigin.AI
            : TokenEventOrigin.Human;

    private static string OriginName(TokenEventOrigin origin) => origin switch
    {
        TokenEventOrigin.Human => "human",
        TokenEventOrigin.AI => "ai",
        TokenEventOrigin.Host => "host",
        _ => throw new ArgumentOutOfRangeException(nameof(origin)),
    };

    // A fault the recorder finds itself, or one from the isolated work: no exception on the game thread.
    private void Stop(string where, string error)
    {
        FaultCount += 1;
        Fault ??= $"{where}: {error}";
        Unsubscribe();
    }

    // A fault that throws on the game thread, a writer's.
    private void Record(string where, Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            Stop(where, error: $"{exception.GetType().Name}: {exception.Message}");
        }
    }

    private T? Isolated<T>(string where, Func<T> work)
    {
        (T? result, string? error) = _isolated.Run(work);
        if (error is not null)
        {
            Stop(where, error: error);
        }

        return result;
    }

    private void Unsubscribe()
    {
        if (!_isSubscribed)
        {
            return;
        }

        _isSubscribed = false;
        _hooks.TokenEventAdded -= OnAdded;
        _hooks.TokenEventExecuting -= OnExecuting;
        _hooks.TokenEventExecuted -= OnExecuted;
        _hooks.TokenEventValidated -= OnValidated;
        _hooks.ProcessStarting -= OnProcessStarting;
        _hooks.ProcessCompleted -= OnProcessCompleted;
    }

    private void OnProcessStarting(object? sender, EventArgs e)
    {
        if (ReferenceEquals(sender, _executor))
        {
            Record(where: "frame start", action: () => _ = SyncFramesAtPlace());
        }
    }

    private void OnProcessCompleted(object? sender, EventArgs e)
    {
        if (ReferenceEquals(sender, _executor))
        {
            Record(where: "frame", action: ProcessCompleted);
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

    private void ProcessCompleted()
    {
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

    private void OnAdded(object? sender, TokenEventAddedEventArgs e)
    {
        if (ReferenceEquals(sender, _executor))
        {
            Record(where: "add", action: () => Added(e));
        }
    }

    private void OnExecuting(object? sender, TokenEventExecutingEventArgs e)
    {
        if (ReferenceEquals(sender, _executor))
        {
            Record(where: "execution start", action: () => Executing(e));
        }
    }

    private void OnValidated(object? sender, TokenEventValidatedEventArgs e)
    {
        if (ReferenceEquals(sender, _executor))
        {
            Record(where: "validation", action: () => Validated(e));
        }
    }

    private void OnExecuted(object? sender, TokenEventExecutedEventArgs e)
    {
        if (ReferenceEquals(sender, _executor))
        {
            Record(where: "execution end", action: () => Executed(e));
        }
    }

    private void Added(TokenEventAddedEventArgs e)
    {
        int addFrames = SyncFramesAtPlace();
        long addIndex = AddCount;
        AddCount += 1;
        _hasPlace = true;
        _placeDay = _map.Day;
        _placeCounter = _executor.TokenCounter;
        _placeAdds = AddCount;
        _placeRound = _executor.Round;
        _framesAtPlace = 0;
        string? site = _site?.Invoke();
        if (_executor.Executing)
        {
            DerivedCount += 1;
            if (_executing.TryPeek(out Execution? execution))
            {
                execution.Derived.Add(new DerivedEvent(EventType: e.TokenEvent.GetType(), Queue: e.Queue, Player: e.Player, Site: site));
            }
        }
        else
        {
            Type eventType = e.TokenEvent.GetType();
            (string ClassName, Func<JsonObject> Document)? captured = Isolated<(string, Func<JsonObject>)?>(where: "capture", work: () => (NameTable.Stored(eventType), _capture(e.TokenEvent)));
            if (captured is not { } input)
            {
                return;
            }

            _inputs.Add(new InputEvent(
                TokenEvent: e.TokenEvent,
                Queue: e.Queue,
                Player: e.Player,
                Origin: Origin(e.Player),
                AddCounter: _executor.TokenCounter,
                AddRound: _executor.Round,
                AddDay: _map.Day,
                AddIndex: addIndex,
                AddFrames: addFrames,
                ClassName: input.ClassName,
                Document: input.Document,
                Site: site));
        }
    }

    private void Executing(TokenEventExecutingEventArgs e)
    {
        bool nested = _executor.Executing;
        if (nested)
        {
            NestedCount += 1;
        }

        Execution? execution = _running.Find(running => ReferenceEquals(running.TokenEvent, e.TokenEvent));
        if (execution is null)
        {
            int index = _inputs.FindIndex(input => ReferenceEquals(input.TokenEvent, e.TokenEvent));
            InputEvent? added = index < 0 ? null : _inputs[index];
            _executionsBegun += 1;
            execution = new Execution
            {
                TokenEvent = e.TokenEvent,
                EventType = e.TokenEvent.GetType(),
                Counter = e.TokenEvent.TokenCounter,
                Round = _executor.Round,
                Day = _map.Day,
                // The batch of a token control executes in the executing state. A system event does not.
                Seat = _executor.State.Contains(TokenExecutorStates.Executing) ? _executor.PrefetchTokenControl?.Player : null,
                IsInput = added is not null,
                Order = _executionsBegun,
            };
            _running.Add(execution);
            if (added is not null)
            {
                _inputs.RemoveAt(index);
                AppendExecutedInput(execution, added: added);
            }
        }

        execution.Attempts += 1;
        execution.IsNested |= nested;
        _executing.Push(execution);
    }

    // A multiple move validates its moves and then executes them, and each move validates itself
    // again. The result of the event the executor runs is the one its trace line keeps.
    private void Validated(TokenEventValidatedEventArgs e)
    {
        if (_executing.TryPeek(out Execution? execution) && ReferenceEquals(execution.TokenEvent, e.TokenEvent))
        {
            execution.Validation = e.IsValid;
        }
    }

    private void Executed(TokenEventExecutedEventArgs e)
    {
        if (!_executing.TryPop(out Execution? execution) || !ReferenceEquals(execution.TokenEvent, e.TokenEvent))
        {
            Stop("execution end", error: "a token event ended an execution it did not begin");
            return;
        }

        if (e.Result is ExecuteResult.Done or ExecuteResult.DoneHalt)
        {
            int index = _running.FindIndex(running => ReferenceEquals(running, execution));
            _running.RemoveAt(index);
            WriteTrace(execution, result: e.Result == ExecuteResult.Done ? "done" : "halt");
        }
    }

    private void AppendExecutedInput(Execution execution, InputEvent added)
    {
        JsonObject line = new JsonObject()
            .Add("seat", Seat(added.Player, queue: added.Queue))
            .Add("queue", new JsonString(QueueName(added.Queue)))
            .Add("origin", new JsonString(OriginName(added.Origin)))
            .Add("counter", new JsonInteger(execution.Counter))
            .Add("round", new JsonInteger(execution.Round))
            .Add("addCounter", new JsonInteger(added.AddCounter))
            .Add("addRound", new JsonInteger(added.AddRound))
            .Add("addDay", new JsonInteger(added.AddDay))
            .Add("addIndex", new JsonInteger(added.AddIndex))
            .Add("addFrames", new JsonInteger(added.AddFrames))
            .Add("day", new JsonInteger(execution.Day))
            .Add("class", new JsonString(added.ClassName));
        _pending.Add(new PendingLine(line: line, document: added.Document, site: added.Site));
        InputCount += 1;
    }

    private void AppendUnexecutedInput(InputEvent added)
    {
        JsonObject line = new JsonObject()
            .Add("seat", Seat(added.Player, queue: added.Queue))
            .Add("queue", new JsonString(QueueName(added.Queue)))
            .Add("origin", new JsonString(OriginName(added.Origin)))
            .Add("executed", new JsonBoolean(false))
            .Add("counter", new JsonNull())
            .Add("round", new JsonNull())
            .Add("addCounter", new JsonInteger(added.AddCounter))
            .Add("addRound", new JsonInteger(added.AddRound))
            .Add("addDay", new JsonInteger(added.AddDay))
            .Add("addIndex", new JsonInteger(added.AddIndex))
            .Add("addFrames", new JsonInteger(added.AddFrames))
            .Add("day", new JsonNull())
            .Add("class", new JsonString(added.ClassName));
        _pending.Add(new PendingLine(line: line, document: added.Document, site: added.Site));
        InputCount += 1;
        UnexecutedInputCount += 1;
    }

    // After the game, one line at a time: the document backend maps an input's tree and the line
    // is written. A tree that fails to map leaves a line with a null event and the error.
    private void WriteLines()
    {
        foreach (PendingLine pending in _pending)
        {
            if (pending.Line is not { } line)
            {
                continue;
            }

            if (pending.Document is { } document)
            {
                (JsonObject? mapped, string? error) = _isolated.Run(document);
                _ = line.Add("event", mapped ?? (JsonValue)new JsonNull());
                if (error is not null)
                {
                    FaultCount += 1;
                    Fault ??= $"event document: {error}";
                    _ = line.Add("documentError", new JsonString(error));
                }
            }

            if (pending.Site is { } site)
            {
                _ = line.Add("site", new JsonString(site));
            }

            Record(where: "events write", action: () => _events.WriteLine(JsonWriter.ToMinimalText(line)));
        }

        _pending.Clear();
    }

    private void WriteTrace(Execution execution, string result)
    {
        int randSeed = _map.GetEngine().Random.Seed;
        int defendersSeed = _map.DefendersSeed;
        int? hashSample = _sampleHash?.Invoke();
        bool written = Isolated(where: "trace write", work: () =>
        {
            string className = NameTable.Stored(execution.EventType);
            JsonArray derived = new();
            foreach (DerivedEvent item in execution.Derived)
            {
                JsonObject entry = new JsonObject()
                    .Add("class", new JsonString(NameTable.Stored(item.EventType)))
                    .Add("queue", new JsonString(QueueName(item.Queue)))
                    .Add("seat", Seat(item.Player, queue: item.Queue));
                if (item.Site is { } site)
                {
                    _ = entry.Add("site", new JsonString(site));
                }

                _ = derived.Add(entry);
            }

            JsonObject line = new JsonObject()
                .Add("counter", new JsonInteger(execution.Counter))
                .Add("round", new JsonInteger(execution.Round))
                .Add("day", new JsonInteger(execution.Day))
                .Add("seat", execution.Seat is { } seat ? new JsonInteger(seat.Value) : new JsonNull())
                .Add("class", new JsonString(className))
                .Add("input", new JsonBoolean(execution.IsInput))
                .Add("result", new JsonString(result))
                .Add("attempts", new JsonInteger(execution.Attempts));
            if (execution.Validation is bool valid)
            {
                _ = line.Add("valid", new JsonBoolean(valid));
            }

            _ = line
                .Add("randSeed", new JsonInteger(randSeed))
                .Add("defendersSeed", new JsonInteger(defendersSeed));
            if (hashSample is int sample)
            {
                _ = line.Add("hashSample", new JsonInteger(sample));
            }

            _ = line.Add("derived", derived);
            if (execution.IsNested)
            {
                _ = line.Add("nested", new JsonBoolean(true));
            }

            _trace.WriteLine(JsonWriter.ToMinimalText(line));
            return true;
        });
        if (written)
        {
            ExecutedCount += 1;
        }
    }

    private static JsonValue Seat(PlayerId? player, TokenEventQueue queue)
        => queue == TokenEventQueue.Player && player is { } seat ? new JsonInteger(seat.Value) : new JsonNull();

    private static string QueueName(TokenEventQueue queue) => queue switch
    {
        TokenEventQueue.Player => "player",
        TokenEventQueue.System => "system",
        TokenEventQueue.Executor => "executor",
        _ => throw new ArgumentOutOfRangeException(nameof(queue)),
    };

    /// <summary>
    /// Stops recording and writes <c>events.jsonl</c>. An event still executing over several frames
    /// gets its trace line with the result <c>unfinished</c>, so a run that ends inside a move still
    /// shows it. A fault here is counted as any other and never thrown.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        bool isFaulted = FaultCount != 0;
        Unsubscribe();
        if (!isFaulted)
        {
            foreach (Execution execution in _running.OrderBy(static execution => execution.Order))
            {
                Record(where: "unfinished trace", action: () => WriteTrace(execution, result: "unfinished"));
            }

            foreach (InputEvent remaining in _inputs)
            {
                Record(where: "unexecuted input", action: () => AppendUnexecutedInput(remaining));
            }
        }

        _running.Clear();
        _inputs.Clear();
        WriteLines();
        Record(where: "isolated thread", action: _isolated.Dispose);
        Record(where: "events flush", action: _events.Flush);
        Record(where: "trace flush", action: _trace.Flush);
    }

    /// <summary>The scope of <see cref="HostInput"/>.</summary>
    public readonly struct HostInputScope : IDisposable
    {
        private readonly TokenRecorder? _recorder;

        internal HostInputScope(TokenRecorder recorder) => _recorder = recorder;

        public void Dispose() => _recorder?.EndHostInput();

        // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
        public override bool Equals(object? obj)
            => throw new NotSupportedException("HostInputScope does not support value equality or identity hashing (issue 417).");

        public override int GetHashCode()
            => throw new NotSupportedException("HostInputScope does not support identity hashing on the game thread (issue 417).");
    }

    // Holds a PendingLine reference on the game thread, so Equals and GetHashCode throw instead of
    // synthesizing an identity hash (issue 417).
    private sealed record HostAction(string Name, bool AlwaysMarks, bool OutsideStream, int Counter, int Round, int Day, long AddsAtStart, int AddFrames, PendingLine? Placeholder)
    {
        public bool Equals(HostAction? other)
            => throw new NotSupportedException("TokenRecorder.HostAction does not support value equality or identity hashing (issue 417).");

        public override int GetHashCode()
            => throw new NotSupportedException("TokenRecorder.HostAction does not support identity hashing on the game thread (issue 417).");
    }

    // Holds a live TokenEvent on the game thread, so Equals and GetHashCode throw instead of
    // synthesizing an identity hash over TokenEvent (issue 417).
    private sealed record InputEvent(TokenEvent TokenEvent, TokenEventQueue Queue, PlayerId? Player, TokenEventOrigin Origin, int AddCounter, int AddRound, int AddDay, long AddIndex, int AddFrames, string ClassName, Func<JsonObject> Document, string? Site)
    {
        public bool Equals(InputEvent? other)
            => throw new NotSupportedException("TokenRecorder.InputEvent does not support value equality or identity hashing (issue 417).");

        public override int GetHashCode()
            => throw new NotSupportedException("TokenRecorder.InputEvent does not support identity hashing on the game thread (issue 417).");
    }

    // Plain class residue under issue 417. The census and the hash guard cover structs and records,
    // so this class is outside both. Its GetHashCode is the ordinary reference hash. The recording
    // keeps these lines in a list and finds one of them with ReferenceEquals.
    // An input with the writer of its document node, or a host action's marker placeholder filled
    // when its scope ends so outer markers stay ahead of inner markers.
    private sealed class PendingLine(JsonObject? line, Func<JsonObject>? document, string? site)
    {
        public JsonObject? Line { get; set; } = line;

        public Func<JsonObject>? Document { get; } = document;

        public string? Site { get; } = site;
    }

    // Holds a Type on the game thread, so Equals and GetHashCode throw instead of synthesizing an
    // identity hash over EventType (issue 417).
    private sealed record DerivedEvent(Type EventType, TokenEventQueue Queue, PlayerId? Player, string? Site)
    {
        public bool Equals(DerivedEvent? other)
            => throw new NotSupportedException("TokenRecorder.DerivedEvent does not support value equality or identity hashing (issue 417).");

        public override int GetHashCode()
            => throw new NotSupportedException("TokenRecorder.DerivedEvent does not support identity hashing on the game thread (issue 417).");
    }

    // Mutable: an event that returns Retry executes again on later frames, and its attempts and
    // the events it derives add up until it completes.
    private sealed class Execution
    {
        public required TokenEvent TokenEvent { get; init; }

        public required Type EventType { get; init; }

        public required int Counter { get; init; }

        public required int Round { get; init; }

        public required int Day { get; init; }

        public required PlayerId? Seat { get; init; }

        public required bool IsInput { get; init; }

        public required long Order { get; init; }

        public List<DerivedEvent> Derived { get; } = [];

        public int Attempts { get; set; }

        public bool IsNested { get; set; }

        public bool? Validation { get; set; }
    }
}
