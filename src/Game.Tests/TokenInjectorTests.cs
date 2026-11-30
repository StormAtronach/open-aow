using System.Text.Json;
using Aow.Engine.Nodes;
using Aow.Game.AI;
using Aow.Game.Commands;
using Aow.Game.Host;
using Aow.Game.Net;
using Aow.Game.Recording;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using FormatJson = Aow.Formats.Json;

namespace Aow.Game.Tests;

/// <summary>
/// Injected replay of issue 343, step 2: document deserialization, add-clock scheduling of
/// outside-stream host actions versus injected inputs, trace equality on clean replay, and
/// first-mismatch detection when an event is edited or removed.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class TokenInjectorTests
{
    [Fact]
    public void TokenEventDocumentRoundTripsRealTokenEvents()
    {
        using EndTurnTokenEvent endTurn = new(null!)
        {
            Holder = EngineFixture.Engine,
            Day = 9,
            Player = PlayerId.Player2,
            Mode = EndTurnTokenEventMode.CancelEndTurn,
        };
        FormatJson.JsonObject endTurnDocument = TokenEventDocument.Write(endTurn, engine: EngineFixture.Engine);
        using TokenEvent readBackEndTurn = TokenEventDocument.Read(endTurnDocument, className: "EndTurnTokenEvent", engine: EngineFixture.Engine);
        EndTurnTokenEvent materializedEndTurn = Assert.IsType<EndTurnTokenEvent>(readBackEndTurn);
        Assert.Equal(-1, materializedEndTurn.TokenCounter);
        Assert.Equal(9, materializedEndTurn.Day);
        Assert.Equal(PlayerId.Player2, materializedEndTurn.Player);
        Assert.Equal(EndTurnTokenEventMode.CancelEndTurn, materializedEndTurn.Mode);

        using ArmyDefaultMoveTokenEvent move = new(null!) { Holder = EngineFixture.Engine };
        _ = move.Path.Add(new PathStep(Location: new MapCoordinate(X: 3, Y: 4, MapLevel: 0), MoveCost: 2));
        _ = move.Path.Add(new PathStep(Location: new MapCoordinate(X: 4, Y: 4, MapLevel: 0), MoveCost: 0));
        FormatJson.JsonObject moveDocument = TokenEventDocument.Write(move, engine: EngineFixture.Engine);
        using TokenEvent readBackMove = TokenEventDocument.Read(moveDocument, className: "ArmyDefaultMoveTokenEvent", engine: EngineFixture.Engine);
        ArmyDefaultMoveTokenEvent materializedMove = Assert.IsType<ArmyDefaultMoveTokenEvent>(readBackMove);
        Assert.Equal(2, materializedMove.Path.Count);
        Assert.Equal(new MapCoordinate(X: 3, Y: 4, MapLevel: 0), materializedMove.Path[0].Location);
        Assert.Equal(new MapCoordinate(X: 4, Y: 4, MapLevel: 0), materializedMove.Path[1].Location);
    }

    [Fact]
    public void InjectedReplayReproducesTheRecordedTraceWithAIOff()
    {
        (string recordedEvents, List<string> recordedTrace) = RecordSequence();

        List<string> replayedTrace = ReplaySequence(recordedEvents, summary: out TokenInjectorSummary summary);

        Assert.False(summary.IsStalled, userMessage: summary.StallReason ?? "");
        Assert.True(summary.IsExhausted);
        Assert.Equal(2, summary.InjectedCount);
        Assert.Equal(1, summary.HostActionsRun);
        Assert.Equal(recordedTrace, replayedTrace);
    }

    [Fact]
    public void OutsideStreamMarkersReRunAndSkipTheirAddsWhileInStreamMarkersInject()
    {
        using ReplayMap map = new();
        map.Map.Day = 3;
        map.Map.CurrentPlayer = PlayerId.Player1;
        string eventsText;
        using (StringWriter events = new() { NewLine = "\n" })
        using (StringWriter trace = new() { NewLine = "\n" })
        using (TokenRecorder recorder = new(map.Map, events: events, trace: trace))
        {
            // Add index 0: plain input before any host action.
            map.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null!) { Holder = EngineFixture.Engine, SyncValue = 11 });
            // Outside-stream host action covering add index 1.
            using (recorder.HostInput("capture-locations", alwaysMarks: true, outsideStream: true))
            {
                map.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null!) { Holder = EngineFixture.Engine, SyncValue = 22 });
            }

            // In-stream host action covering add index 2.
            using (recorder.HostInput("leader-attack", alwaysMarks: true, outsideStream: false))
            {
                map.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null!) { Holder = EngineFixture.Engine, SyncValue = 33 });
            }

            map.Drain();
            recorder.Dispose();
            eventsText = events.ToString();
        }

        List<string> actionsReRun = [];
        List<int> executedSyncValues = [];
        using ReplayMap replay = new();
        replay.Map.Day = 3;
        replay.Map.CurrentPlayer = PlayerId.Player1;
        replay.Map.TokenManager!.TokenExecutor.SetExecuteTokenEventHandler(tokenEvent =>
        {
            if (tokenEvent is SyncTokenEvent sync)
            {
                executedSyncValues.Add(sync.SyncValue);
            }
        });
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, runHostAction: action =>
        {
            actionsReRun.Add(action.Action);
            replay.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null!) { Holder = EngineFixture.Engine, SyncValue = 22 });
            return true;
        });

        Assert.Equal(2, injector.TotalScheduledInputs);
        Assert.Equal(1, injector.TotalScheduledHostActions);
        for (int i = 0; i < 12 && !injector.IsExhausted; i++)
        {
            injector.Step();
            replay.Map.TokenManager.Process();
        }

        replay.Drain();
        Assert.Equal(["capture-locations"], actionsReRun);
        Assert.Equal([11, 22, 33], executedSyncValues);
    }

    [Fact]
    public void EditingOneRecordedEventProducesAMismatchNamingThatEvent()
    {
        (string recordedEvents, List<string> recordedTrace) = RecordSequence();
        List<string> lines = [.. recordedEvents.Split('\n', options: StringSplitOptions.RemoveEmptyEntries)];
        // Replace the StructureTokenEvent line with a SyncTokenEvent at the same place.
        int editIndex = lines.FindIndex(static line => line.Contains("\"StructureTokenEvent\"", comparisonType: StringComparison.Ordinal));
        Assert.True(editIndex >= 0);
        using (JsonDocument parsed = JsonDocument.Parse(lines[editIndex]))
        {
            JsonElement root = parsed.RootElement;
            FormatJson.JsonObject replacement = new FormatJson.JsonObject()
                .Add("seat", new FormatJson.JsonInteger(root.GetProperty("seat").GetInt32()))
                .Add("queue", new FormatJson.JsonString("player"))
                .Add("origin", new FormatJson.JsonString("human"))
                .Add("counter", new FormatJson.JsonInteger(root.GetProperty("counter").GetInt32()))
                .Add("round", new FormatJson.JsonInteger(0))
                .Add("addCounter", new FormatJson.JsonInteger(root.GetProperty("addCounter").GetInt32()))
                .Add("addRound", new FormatJson.JsonInteger(0))
                .Add("addDay", new FormatJson.JsonInteger(root.GetProperty("addDay").GetInt32()))
                .Add("addIndex", new FormatJson.JsonInteger(root.GetProperty("addIndex").GetInt64()))
                .Add("day", new FormatJson.JsonInteger(root.GetProperty("day").GetInt32()))
                .Add("class", new FormatJson.JsonString("SyncTokenEvent"))
                .Add("event", new FormatJson.JsonObject()
                    .Add("TokenCounter", new FormatJson.JsonInteger(-1))
                    .Add("SyncValue", new FormatJson.JsonInteger(99)));
            lines[editIndex] = FormatJson.JsonWriter.ToMinimalText(replacement);
        }

        List<string> replayedTrace = ReplaySequence(string.Join('\n', values: lines) + "\n", summary: out _);

        TraceMismatch? mismatch = FirstMismatch(replayedTrace, expected: recordedTrace);
        Assert.NotNull(mismatch);
        Assert.Equal(2, mismatch.LineNumber);
        Assert.Equal(1, mismatch.Seat);
        Assert.Equal("SyncTokenEvent", mismatch.ActualClass);
        Assert.Equal("StructureTokenEvent", mismatch.ExpectedClass);
    }

    [Fact]
    public void RemovingOneRecordedEventProducesAMismatchNamingThatEvent()
    {
        (string recordedEvents, List<string> recordedTrace) = RecordSequence();
        List<string> lines = [.. recordedEvents.Split('\n', options: StringSplitOptions.RemoveEmptyEntries)];
        int removeIndex = lines.FindIndex(static line => line.Contains("\"StructureTokenEvent\"", comparisonType: StringComparison.Ordinal));
        Assert.True(removeIndex >= 0);
        lines.RemoveAt(removeIndex);

        List<string> replayedTrace = ReplaySequence(string.Join('\n', values: lines) + "\n", summary: out TokenInjectorSummary summary);

        Assert.True(summary.IsStalled);
        Assert.NotNull(summary.StallReason);
        Assert.Contains("NegotiateTokenEvent", actualString: summary.StallReason, comparisonType: StringComparison.Ordinal);
        Assert.Contains("addIndex 2", actualString: summary.StallReason, comparisonType: StringComparison.Ordinal);
        TraceMismatch? mismatch = FirstMismatch(replayedTrace, expected: recordedTrace);
        Assert.NotNull(mismatch);
        Assert.Equal(2, mismatch.LineNumber);
        Assert.Equal(1, mismatch.Seat);
        Assert.Null(mismatch.ActualClass);
        Assert.Equal("StructureTokenEvent", mismatch.ExpectedClass);
    }

    [Fact]
    public void MissingProgressStallsAndNamesTheWaitingEvent()
    {
        using ReplayMap replay = new();
        replay.Map.Day = 1;
        replay.Map.CurrentPlayer = PlayerId.Player1;
        string eventsText = """{"seat":2,"queue":"player","origin":"ai","counter":1,"round":0,"addCounter":1,"addRound":0,"addDay":1,"addIndex":0,"day":1,"class":"SyncTokenEvent","event":{"TokenCounter":-1}}""" + "\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 3);

        for (int i = 0; i < 5 && !injector.IsStalled; i++)
        {
            injector.Step();
            replay.Map.TokenManager!.Process();
        }

        Assert.True(injector.IsStalled);
        Assert.NotNull(injector.StallReason);
        Assert.Contains("SyncTokenEvent", injector.StallReason, comparisonType: StringComparison.Ordinal);
        Assert.Contains("seat 2", injector.StallReason, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void LiveAIReplaySkipsAIInputsAndReproducesTheRecordedTrace()
    {
        (string recordedEvents, List<string> recordedTrace) = RecordLiveAISequence();

        List<string> replayedTrace = ReplayLiveAISequence(recordedEvents, summary: out TokenInjectorSummary summary);

        Assert.False(summary.IsStalled, userMessage: summary.StallReason ?? "");
        Assert.True(summary.IsExhausted);
        // Only the host input on day 2 and the human input on day 3 are scheduled. The AI input is skipped.
        Assert.Equal(2, summary.InjectedCount);
        Assert.Equal(1, summary.HostActionsRun);
        Assert.Equal(recordedTrace, replayedTrace);
    }

    [Fact]
    public void LiveAIReplayDetectsAnEditedRecordedEvent()
    {
        (string recordedEvents, List<string> recordedTrace) = RecordLiveAISequence();
        List<string> lines = [.. recordedEvents.Split('\n', options: StringSplitOptions.RemoveEmptyEntries)];
        int editIndex = lines.FindIndex(static line => line.Contains("\"StructureTokenEvent\"", comparisonType: StringComparison.Ordinal));
        Assert.True(editIndex >= 0);
        using (JsonDocument parsed = JsonDocument.Parse(lines[editIndex]))
        {
            JsonElement root = parsed.RootElement;
            FormatJson.JsonObject replacement = new FormatJson.JsonObject()
                .Add("seat", new FormatJson.JsonInteger(root.GetProperty("seat").GetInt32()))
                .Add("queue", new FormatJson.JsonString("player"))
                .Add("origin", new FormatJson.JsonString("host"))
                .Add("counter", new FormatJson.JsonInteger(root.GetProperty("counter").GetInt32()))
                .Add("round", new FormatJson.JsonInteger(0))
                .Add("addCounter", new FormatJson.JsonInteger(root.GetProperty("addCounter").GetInt32()))
                .Add("addRound", new FormatJson.JsonInteger(0))
                .Add("addDay", new FormatJson.JsonInteger(root.GetProperty("addDay").GetInt32()))
                .Add("addIndex", new FormatJson.JsonInteger(root.GetProperty("addIndex").GetInt64()))
                .Add("day", new FormatJson.JsonInteger(root.GetProperty("day").GetInt32()))
                .Add("class", new FormatJson.JsonString("SyncTokenEvent"))
                .Add("event", new FormatJson.JsonObject()
                    .Add("TokenCounter", new FormatJson.JsonInteger(-1))
                    .Add("SyncValue", new FormatJson.JsonInteger(88)));
            lines[editIndex] = FormatJson.JsonWriter.ToMinimalText(replacement);
        }

        List<string> replayedTrace = ReplayLiveAISequence(string.Join('\n', values: lines) + "\n", summary: out _);

        TraceMismatch? mismatch = FirstMismatch(replayedTrace, expected: recordedTrace);
        Assert.NotNull(mismatch);
        Assert.Equal(2, mismatch.LineNumber);
        Assert.Equal(1, mismatch.Seat);
        Assert.Equal("SyncTokenEvent", mismatch.ActualClass);
        Assert.Equal("StructureTokenEvent", mismatch.ExpectedClass);
    }

    [Fact]
    public void LiveAIReplayDetectsARemovedRecordedEvent()
    {
        (string recordedEvents, List<string> recordedTrace) = RecordLiveAISequence();
        List<string> lines = [.. recordedEvents.Split('\n', options: StringSplitOptions.RemoveEmptyEntries)];
        int removeIndex = lines.FindIndex(static line => line.Contains("\"StructureTokenEvent\"", comparisonType: StringComparison.Ordinal));
        Assert.True(removeIndex >= 0);
        lines.RemoveAt(removeIndex);

        List<string> replayedTrace = ReplayLiveAISequence(string.Join('\n', values: lines) + "\n", summary: out _);

        TraceMismatch? mismatch = FirstMismatch(replayedTrace, expected: recordedTrace);
        Assert.NotNull(mismatch);
        Assert.Equal(2, mismatch.LineNumber);
        Assert.Equal(1, mismatch.Seat);
        Assert.Equal("NegotiateTokenEvent", mismatch.ActualClass);
        Assert.Equal("StructureTokenEvent", mismatch.ExpectedClass);
    }

    [Fact]
    public void ThrowingExecuteTokenEventHandlerStillDeletesTheEventAndAdvances()
    {
        using ReplayMap replay = new();
        TokenExecutor executor = replay.Map.TokenManager!.TokenExecutor;
        int logCalls = 0;
        executor.SetExecuteTokenEventHandler(_ =>
        {
            logCalls += 1;
            throw new InvalidOperationException("token log fault");
        });

        TokenEvent systemEvent = new SyncTokenEvent(null!) { Holder = EngineFixture.Engine, SyncValue = 1 };
        executor.AddSystemEvent(systemEvent);
        _ = systemEvent.Release();
        replay.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null!) { Holder = EngineFixture.Engine, SyncValue = 2 });
        replay.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null!) { Holder = EngineFixture.Engine, SyncValue = 3 });

        replay.Drain();

        Assert.Equal(0, executor.SystemEvents.Count);
        Assert.Equal(0, executor.Events.Count);
        Assert.False(executor.Executing);
        Assert.Equal(3, executor.TokenCounter);
        Assert.Equal(3, logCalls);
    }

    [Fact]
    public void ThrowingRecorderObserversStillDeleteTheEventAndAdvance()
    {
        using ReplayMap replay = new();
        TokenExecutor executor = replay.Map.TokenManager!.TokenExecutor;
        int addedCalls = 0;
        int executingCalls = 0;
        int executedCalls = 0;
        int validatedCalls = 0;
        void OnAdded(object? sender, TokenEventAddedEventArgs e)
        {
            if (ReferenceEquals(sender, executor))
            {
                addedCalls += 1;
                throw new InvalidOperationException("added observer fault");
            }
        }

        void OnExecuting(object? sender, TokenEventExecutingEventArgs e)
        {
            if (ReferenceEquals(sender, executor))
            {
                executingCalls += 1;
                throw new InvalidOperationException("executing observer fault");
            }
        }

        void OnExecuted(object? sender, TokenEventExecutedEventArgs e)
        {
            if (ReferenceEquals(sender, executor))
            {
                executedCalls += 1;
                throw new InvalidOperationException("executed observer fault");
            }
        }

        void OnValidated(object? sender, TokenEventValidatedEventArgs e)
        {
            if (ReferenceEquals(sender, executor))
            {
                validatedCalls += 1;
                throw new InvalidOperationException("validated observer fault");
            }
        }

        TokenExecutor.TokenEventAdded += OnAdded;
        TokenExecutor.TokenEventExecuting += OnExecuting;
        TokenExecutor.TokenEventExecuted += OnExecuted;
        TokenExecutor.TokenEventValidated += OnValidated;
        try
        {
            TokenEvent systemEvent = new SyncTokenEvent(null!) { Holder = EngineFixture.Engine, SyncValue = 10 };
            executor.AddSystemEvent(systemEvent);
            _ = systemEvent.Release();
            replay.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null!) { Holder = EngineFixture.Engine, SyncValue = 20 });
            executor.ReportValidated(new SyncTokenEvent(null!) { Holder = EngineFixture.Engine }, isValid: true);
            replay.Drain();
        }
        finally
        {
            TokenExecutor.TokenEventAdded -= OnAdded;
            TokenExecutor.TokenEventExecuting -= OnExecuting;
            TokenExecutor.TokenEventExecuted -= OnExecuted;
            TokenExecutor.TokenEventValidated -= OnValidated;
        }

        Assert.Equal(0, executor.SystemEvents.Count);
        Assert.Equal(0, executor.Events.Count);
        Assert.False(executor.Executing);
        Assert.Equal(2, executor.TokenCounter);
        Assert.Equal(2, addedCalls);
        Assert.Equal(2, executingCalls);
        Assert.Equal(2, executedCalls);
        Assert.Equal(1, validatedCalls);
    }

    [Fact]
    public void LiveAIRetryingEventWithActiveAIStallsInsideActiveWindow()
    {
        using ReplayMap replay = new();
        replay.InstallField();
        replay.Map.Day = 2;
        replay.Map.CurrentPlayer = PlayerId.Player1;
        replay.Map.Players.GetPlayers(PlayerId.Player1)!.PlayerType = PlayerType.Cpu3;
        _ = replay.Map.AIExecutor.ActivatePlayer(PlayerId.Player1);
        Assert.True(replay.Map.AIExecutor.Status.Contains(AIExecutorStatuses.Enabled));

        // Queue a retrying event so TokenExecutor.ExecuteCount advances on every frame while no
        // execution completes and AIExecutor stays Enabled.
        RetryingProbeTokenEvent retrying = new();
        replay.Add(PlayerId.Player1, tokenEvent: retrying);

        string eventsText = "{\"seat\":1,\"queue\":\"player\",\"origin\":\"host\",\"counter\":5,\"round\":0,\"addCounter\":5,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":9}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 3, mode: TokenReplayMode.LiveAI, activeStallFrames: 8);

        for (int i = 0; i < 15 && !injector.IsStalled; i++)
        {
            injector.Step();
            replay.Map.TokenManager!.Process();
        }

        Assert.True(injector.IsStalled);
        Assert.NotNull(injector.StallReason);
        Assert.Contains("8 active frames", actualString: injector.StallReason, comparisonType: StringComparison.Ordinal);
        Assert.Contains("SyncTokenEvent", actualString: injector.StallReason, comparisonType: StringComparison.Ordinal);
        Assert.Equal(0, injector.InjectedCount);
        Assert.True(retrying.Attempts >= 8);
    }

    [Fact]
    public void InjectedReplayWaitsPastIdleStallWindowWhilePlayerIsBusy()
    {
        using ReplayMap replay = new();
        replay.InstallField();
        replay.Map.Day = 1;
        replay.Map.CurrentPlayer = PlayerId.Player1;
        Player player = replay.Map.Players.GetPlayers(PlayerId.Player1)!;
        player.LockBusy();

        string eventsText = "{\"seat\":1,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":11}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 4, mode: TokenReplayMode.Injected, activeStallFrames: 15);

        // Stay busy on day 1 past the 4-frame idle stall window while waiting for day 2.
        for (int i = 0; i < 7; i++)
        {
            injector.Step();
            replay.Map.TokenManager!.Process();
            Assert.False(injector.IsStalled);
        }

        Assert.Equal(0, injector.InjectedCount);
        player.UnlockBusy();
        replay.Map.Day = 2;
        injector.Step();
        replay.Drain();

        Assert.False(injector.IsStalled);
        Assert.True(injector.IsExhausted);
        Assert.Equal(1, injector.InjectedCount);
    }

    [Fact]
    public void AdvancingDayPastScheduledInputStallsInsteadOfInjecting()
    {
        using ReplayMap replay = new();
        replay.InstallField();
        replay.Map.Day = 3;
        replay.Map.CurrentPlayer = PlayerId.Player1;

        string eventsText = "{\"seat\":1,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":19}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 10);

        injector.Step();

        Assert.True(injector.IsStalled);
        Assert.False(injector.IsExhausted);
        Assert.Equal(0, injector.InjectedCount);
        Assert.NotNull(injector.StallReason);
        Assert.Contains("passed recorded addDay", actualString: injector.StallReason, comparisonType: StringComparison.Ordinal);
        Assert.Contains("SyncTokenEvent", actualString: injector.StallReason, comparisonType: StringComparison.Ordinal);
        Assert.Contains("addDay 2", actualString: injector.StallReason, comparisonType: StringComparison.Ordinal);
        Assert.Contains("day 3", actualString: injector.StallReason, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void RunInitialActionsStallsWhenDayHasPassedRecordedInitialAction()
    {
        using ReplayMap replay = new();
        replay.InstallField();
        replay.Map.Day = 2;
        replay.Map.CurrentPlayer = PlayerId.Player1;

        string eventsText = "{\"host\":\"equip-items\",\"outsideStream\":true,\"counter\":0,\"round\":0,\"day\":1,\"addsAtStart\":0,\"adds\":0}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        bool wasRun = false;
        using TokenInjector injector = new(replay.Map, stream: stream, runHostAction: _ =>
        {
            wasRun = true;
            return true;
        });

        injector.RunInitialActions();

        Assert.False(wasRun);
        Assert.True(injector.IsStalled);
        Assert.NotNull(injector.StallReason);
        Assert.Contains("equip-items", actualString: injector.StallReason, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void LiveAIReplayStallsOnAddClockWhenFlippedHumanInputLeavesGap()
    {
        using ReplayMap replay = new();
        replay.InstallField();
        replay.Map.Day = 2;
        replay.Map.CurrentPlayer = PlayerId.Player1;
        replay.Map.Players.GetPlayers(PlayerId.Player1)!.PlayerType = PlayerType.Human;

        // First human input is flipped to ai (skipped), leaving the second input waiting at addIndex 1.
        string eventsText =
            "{\"seat\":1,\"queue\":\"player\",\"origin\":\"ai\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":23}}\n" +
            "{\"seat\":1,\"queue\":\"player\",\"origin\":\"host\",\"counter\":1,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":1,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":24}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 3, mode: TokenReplayMode.LiveAI);

        for (int i = 0; i < 6 && !injector.IsStalled; i++)
        {
            injector.Step();
            replay.Map.TokenManager!.Process();
        }

        Assert.True(injector.IsStalled);
        Assert.Equal(0, injector.InjectedCount);
        Assert.NotNull(injector.StallReason);
        Assert.Contains("addIndex 1", actualString: injector.StallReason, comparisonType: StringComparison.Ordinal);
        Assert.Contains("addClock 0", actualString: injector.StallReason, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void LiveAIReplayStallsWhenFlippedHumanInputOnBusySeatIsOvertakenByOtherAIActivity()
    {
        using ReplayMap replay = new();
        replay.InstallField();
        replay.Map.Day = 2;
        replay.Map.CurrentPlayer = PlayerId.Player1;
        replay.Map.Players.GetPlayers(PlayerId.Player1)!.PlayerType = PlayerType.Human;
        replay.Map.Players.GetPlayers(PlayerId.Player2)!.PlayerType = PlayerType.Cpu3;

        // Human input on seat 1 is flipped to ai at addIndex 0 while AI activity on seat 2 adds
        // NegotiateTokenEvent, advancing the add clock to 1.
        string eventsText =
            "{\"seat\":1,\"queue\":\"player\",\"origin\":\"ai\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":23}}\n" +
            "{\"seat\":2,\"queue\":\"player\",\"origin\":\"ai\",\"counter\":1,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":1,\"day\":2,\"class\":\"NegotiateTokenEvent\",\"event\":{\"TokenCounter\":-1}}\n" +
            "{\"seat\":1,\"queue\":\"player\",\"origin\":\"host\",\"counter\":2,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":2,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":24}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 10, mode: TokenReplayMode.LiveAI);

        replay.Add(PlayerId.Player2, tokenEvent: new NegotiateTokenEvent(null!) { Holder = EngineFixture.Engine, Location = new MapCoordinate(X: -1, Y: 0, MapLevel: 0) });

        Assert.True(injector.IsStalled);
        Assert.NotNull(injector.StallReason);
        Assert.Contains("addIndex 0", actualString: injector.StallReason, comparisonType: StringComparison.Ordinal);
        Assert.Contains("NegotiateTokenEvent", actualString: injector.StallReason, comparisonType: StringComparison.Ordinal);
        Assert.Contains("SyncTokenEvent", actualString: injector.StallReason, comparisonType: StringComparison.Ordinal);
        Assert.Contains("seat 2", actualString: injector.StallReason, comparisonType: StringComparison.Ordinal);
        Assert.Contains("seat 1", actualString: injector.StallReason, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void LiveAIReplayStallsWhenLiveAIAddsEventAtHumanAddIndex()
    {
        using ReplayMap replay = new();
        replay.InstallField();
        replay.Map.Day = 2;
        replay.Map.CurrentPlayer = PlayerId.Player1;
        replay.Map.Players.GetPlayers(PlayerId.Player1)!.PlayerType = PlayerType.Cpu3;

        string eventsText = "{\"seat\":1,\"queue\":\"player\",\"origin\":\"host\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":25}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 10, mode: TokenReplayMode.LiveAI);

        // Live AI adds at addIndex 0 where the recording had a host input: the add-clock gate stalls.
        replay.Add(PlayerId.Player1, tokenEvent: new NegotiateTokenEvent(null!) { Holder = EngineFixture.Engine, Location = new MapCoordinate(X: -1, Y: 0, MapLevel: 0) });
        injector.Step();

        Assert.True(injector.IsStalled);
        Assert.NotNull(injector.StallReason);
        Assert.Contains("add clock 1 passed recorded addIndex 0", actualString: injector.StallReason, comparisonType: StringComparison.Ordinal);
        Assert.Contains("SyncTokenEvent", actualString: injector.StallReason, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void InjectsConsecutiveCoQueuedInputsAcrossQueuesAndSeatsBeforeExecution()
    {
        using ReplayMap replay = new();
        replay.InstallField();
        replay.Map.Day = 2;
        replay.Map.CurrentPlayer = PlayerId.Player1;
        TokenExecutor executor = replay.Map.TokenManager!.TokenExecutor;
        int derivedAdded = 0;

        // Input A (Player1, addIndex 0) derives a system event when executed. Input B (Player2,
        // addIndex 1) and Input C (System, addIndex 2) were co-queued at addCounter 0 before A ran.
        string eventsText =
            "{\"seat\":1,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":1}}\n" +
            "{\"seat\":2,\"queue\":\"player\",\"origin\":\"human\",\"counter\":2,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":1,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":2}}\n" +
            "{\"seat\":null,\"queue\":\"system\",\"origin\":\"human\",\"counter\":1,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":2,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":3}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(
            replay.Map,
            stream: stream,
            materialize: input => input.AddIndex == 0
                ? new DerivingProbeTokenEvent(() =>
                {
                    derivedAdded += 1;
                    TokenEvent derived = new SyncTokenEvent(null!) { Holder = EngineFixture.Engine, SyncValue = 99 };
                    executor.AddSystemEvent(derived);
                    _ = derived.Release();
                })
                : new SyncTokenEvent(null!) { Holder = EngineFixture.Engine, SyncValue = (int)input.AddIndex + 1 },
            stallFrames: 10);

        // First Step must inject all three co-queued inputs before Process executes A and derives.
        injector.Step();
        Assert.False(injector.IsStalled, userMessage: injector.StallReason ?? "");
        Assert.Equal(3, injector.InjectedCount);
        Assert.True(injector.IsExhausted);
        Assert.Equal(1, replay.Map.TokenManager.GetTokenControl(PlayerId.Player1)!.Count);
        Assert.Equal(1, replay.Map.TokenManager.GetTokenControl(PlayerId.Player2)!.Count);
        Assert.Equal(1, executor.SystemEvents.Count);

        replay.Map.TokenManager.Process();
        injector.Step();
        replay.Drain();
        Assert.False(injector.IsStalled, userMessage: injector.StallReason ?? "");
        Assert.Equal(1, derivedAdded);
    }

    [Fact]
    public void ParsingRecordingWithoutAddDayFailsNamingMissingFieldAndPredatingRecording()
    {
        // A real recording from before the add-place fields lacks both addCounter and addDay.
        string preChangeLine = "{\"seat\":1,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":0,\"addRound\":0,\"addIndex\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1}}\n";

        InvalidDataException preChangeError = Assert.Throws<InvalidDataException>(() => RecordedStream.Parse(new StringReader(preChangeLine)));

        Assert.Contains("addCounter", actualString: preChangeError.Message, comparisonType: StringComparison.Ordinal);
        Assert.Contains("predates the add-counter field", actualString: preChangeError.Message, comparisonType: StringComparison.Ordinal);

        // A line with addCounter present and addDay absent fails naming addDay and the add-day field.
        string missingAddDayLine = "{\"seat\":1,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addIndex\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1}}\n";

        InvalidDataException missingAddDayError = Assert.Throws<InvalidDataException>(() => RecordedStream.Parse(new StringReader(missingAddDayLine)));

        Assert.Contains("addDay", actualString: missingAddDayError.Message, comparisonType: StringComparison.Ordinal);
        Assert.Contains("predates the add-day field", actualString: missingAddDayError.Message, comparisonType: StringComparison.Ordinal);

        // A present non-integer addDay reports the type error instead of blaming an old recording.
        string nonIntegerAddDayLine = "{\"seat\":1,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":\"2\",\"addIndex\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1}}\n";

        InvalidDataException nonIntegerError = Assert.Throws<InvalidDataException>(() => RecordedStream.Parse(new StringReader(nonIntegerAddDayLine)));

        Assert.Contains("non-integer 'addDay'", actualString: nonIntegerError.Message, comparisonType: StringComparison.Ordinal);
        Assert.DoesNotContain("predates", actualString: nonIntegerError.Message, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void StallDuringHostActionStopsStepAndKeepsFirstStallReason()
    {
        using ReplayMap replay = new();
        replay.InstallField();
        replay.Map.Day = 2;
        replay.Map.CurrentPlayer = PlayerId.Player1;

        string eventsText =
            "{\"host\":\"capture-locations\",\"outsideStream\":true,\"counter\":0,\"round\":0,\"day\":2,\"addsAtStart\":0,\"adds\":1}\n" +
            "{\"seat\":1,\"queue\":\"player\",\"origin\":\"ai\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":1,\"day\":2,\"class\":\"NegotiateTokenEvent\",\"event\":{\"TokenCounter\":-1}}\n" +
            "{\"seat\":1,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":2,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":9}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));

        // The host action adds two events instead of one, colliding with the kept ai-origin line at
        // addIndex 1. Step stops before the human input at addIndex 2 and preserves the first reason.
        using TokenInjector injector = new(
            replay.Map,
            stream: stream,
            mode: TokenReplayMode.LiveAI,
            runHostAction: _ =>
            {
                replay.Map.TokenManager!.GetTokenControl(PlayerId.Player1)!.AddEvent(new SyncTokenEvent(null!) { Holder = EngineFixture.Engine, SyncValue = 1 });
                replay.Map.TokenManager.GetTokenControl(PlayerId.Player1)!.AddEvent(new SyncTokenEvent(null!) { Holder = EngineFixture.Engine, SyncValue = 2 });
                return true;
            },
            materialize: static _ => new SyncTokenEvent(null!) { Holder = EngineFixture.Engine, SyncValue = 9 },
            stallFrames: 10);

        injector.Step();

        Assert.True(injector.IsStalled);
        Assert.Equal(1, injector.HostActionsRun);
        Assert.Equal(0, injector.InjectedCount);
        Assert.Contains("addIndex 1", actualString: injector.StallReason ?? "", comparisonType: StringComparison.Ordinal);
        Assert.Contains("SyncTokenEvent", actualString: injector.StallReason ?? "", comparisonType: StringComparison.Ordinal);
        Assert.Contains("NegotiateTokenEvent", actualString: injector.StallReason ?? "", comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void InjectsSystemQueueInputAtRecordedAddIndexWhenExecutorIsIdle()
    {
        using ReplayMap replay = new();
        replay.InstallField();
        replay.Map.Day = 2;
        replay.Map.CurrentPlayer = PlayerId.Player1;
        List<int> executedValues = [];
        replay.Map.TokenManager!.TokenExecutor.SetExecuteTokenEventHandler(tokenEvent =>
        {
            if (tokenEvent is SyncTokenEvent sync)
            {
                executedValues.Add(sync.SyncValue);
            }
        });

        string eventsText = "{\"seat\":null,\"queue\":\"system\",\"origin\":\"human\",\"counter\":1,\"round\":0,\"addCounter\":1,\"addRound\":0,\"addDay\":2,\"addIndex\":1,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":303}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 10);

        // At addClock 0 the system input at addIndex 1 must wait.
        injector.Step();
        Assert.Equal(0, injector.InjectedCount);
        Assert.False(injector.IsStalled);

        // Adding and executing one prior event advances the add clock and token counter to 1.
        replay.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null!) { Holder = EngineFixture.Engine, SyncValue = 101 });
        replay.Drain();

        injector.Step();
        Assert.Equal(1, injector.InjectedCount);
        Assert.True(injector.IsExhausted);
        Assert.Equal(1, replay.Map.TokenManager.TokenExecutor.SystemEvents.Count);
        replay.Drain();
        Assert.Equal([101, 303], executedValues);
    }

    [Fact]
    public void InjectsSimultaneousPlayerAndSystemInputsAtRecordedAddRoundAndAddIndex()
    {
        using ReplayMap replay = new();
        replay.InstallField();
        replay.Map.SetupPlayerControl(PlayMode.Simultaneous, connection: PlayerConnectionType.Local);
        replay.Map.Day = 2;
        replay.Map.CurrentPlayer = PlayerId.Player1;
        TokenExecutor executor = replay.Map.TokenManager!.TokenExecutor;
        void AdvanceToRound(int targetRound)
        {
            while (executor.Round < targetRound)
            {
                executor.ActivateNextTacticalBattle();
            }
        }

        AdvanceToRound(1);

        string eventsText =
            "{\"seat\":2,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":2,\"addCounter\":0,\"addRound\":2,\"addDay\":2,\"addIndex\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":401}}\n" +
            "{\"seat\":null,\"queue\":\"system\",\"origin\":\"human\",\"counter\":1,\"round\":3,\"addCounter\":0,\"addRound\":3,\"addDay\":2,\"addIndex\":1,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":402}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 10);

        // Round 1 is before addRound 2, so Player2 stays waiting even in Simultaneous mode.
        injector.Step();
        Assert.Equal(0, injector.InjectedCount);

        // At Round 2, Player2 injects even though CurrentPlayer is Player1.
        AdvanceToRound(2);
        injector.Step();
        Assert.Equal(1, injector.InjectedCount);
        Assert.Equal(1, replay.Map.TokenManager.GetTokenControl(PlayerId.Player2)!.Count);

        // System event at addRound 3 waits until Round reaches 3.
        injector.Step();
        Assert.Equal(1, injector.InjectedCount);
        AdvanceToRound(3);
        injector.Step();
        Assert.Equal(2, injector.InjectedCount);
        Assert.True(injector.IsExhausted);
        Assert.Equal(1, executor.SystemEvents.Count);
    }

    [Fact]
    public void InjectsInputQueuedAcrossDayChangeOnRecordedAddDay()
    {
        using ReplayMap replay = new();
        replay.InstallField();
        replay.Map.Day = 1;
        replay.Map.CurrentPlayer = PlayerId.Player1;

        // Recorded with addDay 1 (day when added) and day 2 (day when first executed).
        string eventsText = "{\"seat\":1,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":1,\"addIndex\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":505}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 10);

        // Must inject on day 1 (addDay), not wait for day 2 (execution day).
        injector.Step();
        Assert.False(injector.IsStalled, userMessage: injector.StallReason ?? "");
        Assert.True(injector.IsExhausted);
        Assert.Equal(1, injector.InjectedCount);
        Assert.Equal(1, replay.Map.TokenManager!.GetTokenControl(PlayerId.Player1)!.Count);
    }

    [Fact]
    public void StallsWhenAddClockPassesRecordedAddIndex()
    {
        using ReplayMap replay = new();
        replay.InstallField();
        replay.Map.Day = 2;
        replay.Map.CurrentPlayer = PlayerId.Player1;

        string eventsText = "{\"seat\":1,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":606}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 10);

        // Advance the add clock to 1 before Step runs.
        replay.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null!) { Holder = EngineFixture.Engine, SyncValue = 1 });
        injector.Step();

        Assert.True(injector.IsStalled);
        Assert.Equal(0, injector.InjectedCount);
        Assert.NotNull(injector.StallReason);
        Assert.Contains("add clock 1 passed recorded addIndex 0", actualString: injector.StallReason, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void TracksMaxNoProgressFramesAndDescribesWaitingStep()
    {
        using ReplayMap replay = new();
        replay.InstallField();
        replay.Map.Day = 1;
        replay.Map.CurrentPlayer = PlayerId.Player1;
        Player player = replay.Map.Players.GetPlayers(PlayerId.Player1)!;
        player.LockBusy();

        string eventsText = "{\"seat\":1,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":707}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 4, mode: TokenReplayMode.Injected, activeStallFrames: 15);

        Assert.Contains("SyncTokenEvent", actualString: injector.DescribeWaitingStep(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("addIndex 0", actualString: injector.DescribeWaitingStep(), comparisonType: StringComparison.Ordinal);

        for (int i = 0; i < 6; i++)
        {
            injector.Step();
        }

        // First Step establishes the initial snapshot, next 5 frames have no progress while busy.
        Assert.Equal(5, injector.MaxNoProgressFrames);
        Assert.Equal(5, injector.MaxActiveNoProgressFrames);
        player.UnlockBusy();
        replay.Map.Day = 2;
        injector.Step();
        Assert.True(injector.IsExhausted);
        Assert.Contains("exhausted all 1 recorded inputs", actualString: injector.DescribeWaitingStep(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void InjectingIntoFreshMapWithoutPriorSaveReplaysRecordedTrace()
    {
        // Inject a real recorded move event (carrying PathStepImage and ArmyMoveModes) via
        // TokenInjector.FromFile into a fresh map with no prior save, verifying trace and explicit
        // random-draw replay without a prior save. The game-thread #417 hazard is tested separately
        // through --record-hash-samples.
        List<RandomTraceEvent> recordedRandom = [];
        List<string> recordedTrace;
        string tempEvents = Path.Combine(Path.GetTempPath(), $"openaow-fresh-inject-{Guid.NewGuid():N}.jsonl");
        Action<RandomTraceEvent>? previousTrace = DelphiRandom.RandomTrace;
        try
        {
            using (ReplayMap recorded = new())
            {
                recorded.InstallField();
                recorded.Map.Day = 1;
                recorded.Map.CurrentPlayer = PlayerId.Player1;
                DelphiRandom.RandSeed = 123_456_789;
                recorded.Map.DefendersSeed = 123_456_789;
                DelphiRandom.RandomTrace = recordedRandom.Add;
                using StringWriter eventsWriter = new() { NewLine = "\n" };
                using StringWriter traceWriter = new() { NewLine = "\n" };
                using (TokenRecorder recorder = new(recorded.Map, events: eventsWriter, trace: traceWriter))
                {
                    ArmyDefaultMoveTokenEvent move = new(null!) { Holder = EngineFixture.Engine };
                    _ = move.Path.AddMapCoordinate(0, 0, 0);
                    recorded.Add(PlayerId.Player1, tokenEvent: move);
                    recorded.Drain();
                    _ = recorded.Map.Random(10_000);
                    _ = DelphiRandom.Random(10_000);
                }

                DelphiRandom.RandomTrace = null;
                File.WriteAllText(tempEvents, contents: eventsWriter.ToString());
                recordedTrace = Lines(traceWriter);
            }

            List<RandomTraceEvent> replayedRandom = [];
            List<string> replayedTrace;
            bool previousSuppress = HeadlessHooks.SuppressAI;
            HeadlessHooks.SuppressAI = true;
            try
            {
                using ReplayMap replay = new();
                replay.InstallField();
                replay.Map.Day = 1;
                replay.Map.CurrentPlayer = PlayerId.Player1;
                DelphiRandom.RandSeed = 123_456_789;
                replay.Map.DefendersSeed = 123_456_789;
                DelphiRandom.RandomTrace = replayedRandom.Add;
                using StringWriter eventsWriter = new() { NewLine = "\n" };
                using StringWriter traceWriter = new() { NewLine = "\n" };
                using (TokenRecorder recorder = new(replay.Map, events: eventsWriter, trace: traceWriter))
                using (TokenInjector injector = TokenInjector.FromFile(replay.Map, path: tempEvents, mode: TokenReplayMode.Injected))
                {
                    for (int i = 0; i < 16 && !injector.IsStalled && !injector.IsExhausted; i++)
                    {
                        injector.Step();
                        replay.Map.TokenManager!.Process();
                    }

                    replay.Drain();
                    Assert.False(injector.IsStalled, userMessage: injector.StallReason);
                    Assert.True(injector.IsExhausted);
                    Assert.Equal(1, injector.InjectedCount);
                    _ = replay.Map.Random(10_000);
                    _ = DelphiRandom.Random(10_000);
                }

                DelphiRandom.RandomTrace = null;
                replayedTrace = Lines(traceWriter);
            }
            finally
            {
                HeadlessHooks.SuppressAI = previousSuppress;
            }

            Assert.NotEmpty(recordedRandom);
            Assert.Equal(recordedTrace, replayedTrace);
            Assert.Equal(recordedRandom, replayedRandom);
        }
        finally
        {
            DelphiRandom.RandomTrace = previousTrace;
            if (File.Exists(tempEvents))
            {
                File.Delete(tempEvents);
            }
        }
    }

    private static (string EventsText, List<string> TraceLines) RecordLiveAISequence()
    {
        using ReplayMap recorded = new();
        recorded.InstallField();
        recorded.Map.Day = 2;
        recorded.Map.CurrentPlayer = PlayerId.Player1;
        recorded.Map.Players.GetPlayers(PlayerId.Player1)!.PlayerType = PlayerType.Cpu3;
        DelphiRandom.RandSeed = 123_456_789;
        recorded.Map.DefendersSeed = 123_456_789;
        using StringWriter events = new() { NewLine = "\n" };
        using StringWriter trace = new() { NewLine = "\n" };
        using (TokenRecorder recorder = new(recorded.Map, events: events, trace: trace))
        {
            using (recorder.HostInput("capture-locations", alwaysMarks: true, outsideStream: true))
            {
                recorded.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null!) { Holder = EngineFixture.Engine, SyncValue = 7 });
            }

            recorded.Drain();
            using (recorder.HostInput("leader-attack", alwaysMarks: true, outsideStream: false))
            {
                recorded.Add(PlayerId.Player1, tokenEvent: new StructureTokenEvent(null!) { Holder = EngineFixture.Engine });
            }

            recorded.Drain();
            recorded.Add(PlayerId.Player1, tokenEvent: new NegotiateTokenEvent(null!) { Holder = EngineFixture.Engine, Location = new MapCoordinate(X: -1, Y: 0, MapLevel: 0) });
            recorded.Drain();
            recorded.Map.Day = 3;
            recorded.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null!) { Holder = EngineFixture.Engine, SyncValue = 42 });
            recorded.Drain();
        }

        // Mark the day-2 NegotiateTokenEvent as AI-origin so live-AI replay skips it and lets the AI produce it.
        List<string> lines = [.. events.ToString().Split('\n', options: StringSplitOptions.RemoveEmptyEntries)];
        int aiIndex = lines.FindIndex(static line => line.Contains("\"NegotiateTokenEvent\"", comparisonType: StringComparison.Ordinal));
        Assert.True(aiIndex >= 0);
        lines[aiIndex] = lines[aiIndex].Replace("\"origin\":\"human\"", newValue: "\"origin\":\"ai\"", comparisonType: StringComparison.Ordinal);
        return (string.Join('\n', values: lines) + "\n", Lines(trace));
    }

    private static List<string> ReplayLiveAISequence(string eventsText, out TokenInjectorSummary summary)
    {
        using ReplayMap replay = new();
        replay.InstallField();
        replay.Map.Day = 2;
        replay.Map.CurrentPlayer = PlayerId.Player1;
        replay.Map.Players.GetPlayers(PlayerId.Player1)!.PlayerType = PlayerType.Cpu3;
        DelphiRandom.RandSeed = 123_456_789;
        replay.Map.DefendersSeed = 123_456_789;
        using StringWriter events = new() { NewLine = "\n" };
        using StringWriter trace = new() { NewLine = "\n" };
        using TokenRecorder recorder = new(replay.Map, events: events, trace: trace);
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, runHostAction: action =>
        {
            if (action.Action != "capture-locations")
            {
                return false;
            }

            using (recorder.HostInput("capture-locations", alwaysMarks: true, outsideStream: true))
            {
                replay.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null!) { Holder = EngineFixture.Engine, SyncValue = 7 });
            }

            return true;
        }, stallFrames: 10, mode: TokenReplayMode.LiveAI);

        bool aiActed = false;
        for (int i = 0; i < 30 && !injector.IsStalled && !injector.IsExhausted; i++)
        {
            injector.Step();
            // After day-2 host actions finish, the live AI acts on day 2 and advances to day 3.
            if (!aiActed && replay.Map.Day == 2 && replay.Map.TokenManager!.PlayerReady(PlayerId.Player1))
            {
                aiActed = true;
                replay.Add(PlayerId.Player1, tokenEvent: new NegotiateTokenEvent(null!) { Holder = EngineFixture.Engine, Location = new MapCoordinate(X: -1, Y: 0, MapLevel: 0) });
                replay.Drain();
                replay.Map.Day = 3;
                continue;
            }

            replay.Map.TokenManager!.Process();
        }

        replay.Drain();
        summary = new TokenInjectorSummary(
            injector.InjectedCount,
            HostActionsRun: injector.HostActionsRun,
            IsExhausted: injector.IsExhausted,
            IsStalled: injector.IsStalled,
            StallReason: injector.StallReason);
        recorder.Dispose();
        return Lines(trace);
    }

    private static (string EventsText, List<string> TraceLines) RecordSequence()
    {
        using ReplayMap recorded = new();
        recorded.InstallField();
        recorded.Map.Day = 2;
        recorded.Map.CurrentPlayer = PlayerId.Player1;
        DelphiRandom.RandSeed = 123_456_789;
        recorded.Map.DefendersSeed = 123_456_789;
        using StringWriter events = new() { NewLine = "\n" };
        using StringWriter trace = new() { NewLine = "\n" };
        using (TokenRecorder recorder = new(recorded.Map, events: events, trace: trace))
        {
            using (recorder.HostInput("capture-locations", alwaysMarks: true, outsideStream: true))
            {
                recorded.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null!) { Holder = EngineFixture.Engine, SyncValue = 7 });
            }

            recorded.Drain();
            recorded.Add(PlayerId.Player1, tokenEvent: new StructureTokenEvent(null!) { Holder = EngineFixture.Engine });
            recorded.Drain();
            recorded.Add(PlayerId.Player1, tokenEvent: new NegotiateTokenEvent(null!) { Holder = EngineFixture.Engine, Location = new MapCoordinate(X: -1, Y: 0, MapLevel: 0) });
            recorded.Drain();
        }

        return (events.ToString(), Lines(trace));
    }

    private static List<string> ReplaySequence(string eventsText, out TokenInjectorSummary summary)
    {
        using ReplayMap replay = new();
        replay.InstallField();
        replay.Map.Day = 2;
        replay.Map.CurrentPlayer = PlayerId.Player1;
        DelphiRandom.RandSeed = 123_456_789;
        replay.Map.DefendersSeed = 123_456_789;
        bool previousSuppress = HeadlessHooks.SuppressAI;
        HeadlessHooks.SuppressAI = true;
        try
        {
            using StringWriter events = new() { NewLine = "\n" };
            using StringWriter trace = new() { NewLine = "\n" };
            using TokenRecorder recorder = new(replay.Map, events: events, trace: trace);
            RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
            using TokenInjector injector = new(replay.Map, stream: stream, runHostAction: action =>
            {
                if (action.Action != "capture-locations")
                {
                    return false;
                }

                using (recorder.HostInput("capture-locations", alwaysMarks: true, outsideStream: true))
                {
                    replay.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null!) { Holder = EngineFixture.Engine, SyncValue = 7 });
                }

                return true;
            }, stallFrames: 10);

            for (int i = 0; i < 30 && !injector.IsStalled && !injector.IsExhausted; i++)
            {
                injector.Step();
                replay.Map.TokenManager!.Process();
            }

            replay.Drain();
            summary = new TokenInjectorSummary(
                injector.InjectedCount,
                HostActionsRun: injector.HostActionsRun,
                IsExhausted: injector.IsExhausted,
                IsStalled: injector.IsStalled,
                StallReason: injector.StallReason);
            recorder.Dispose();
            return Lines(trace);
        }
        finally
        {
            HeadlessHooks.SuppressAI = previousSuppress;
        }
    }

    private static TraceMismatch? FirstMismatch(List<string> actual, List<string> expected)
    {
        int count = Math.Max(actual.Count, expected.Count);
        for (int i = 0; i < count; i++)
        {
            string? left = i < actual.Count ? actual[i] : null;
            string? right = i < expected.Count ? expected[i] : null;
            if (left == right)
            {
                continue;
            }

            using JsonDocument? leftDoc = left is null ? null : JsonDocument.Parse(left);
            using JsonDocument? rightDoc = right is null ? null : JsonDocument.Parse(right);
            JsonElement sample = (leftDoc ?? rightDoc)!.RootElement;
            int? seat = sample.GetProperty("seat").ValueKind == JsonValueKind.Null ? null : sample.GetProperty("seat").GetInt32();
            return new TraceMismatch(
                LineNumber: i + 1,
                Seat: seat,
                ActualClass: leftDoc?.RootElement.GetProperty("class").GetString(),
                ExpectedClass: rightDoc?.RootElement.GetProperty("class").GetString());
        }

        return null;
    }

    private static List<string> Lines(StringWriter writer) => [.. writer.ToString().Split('\n', options: StringSplitOptions.RemoveEmptyEntries)];

    private sealed record TokenInjectorSummary(int InjectedCount, int HostActionsRun, bool IsExhausted, bool IsStalled, string? StallReason);

    private sealed record TraceMismatch(int LineNumber, int? Seat, string? ActualClass, string? ExpectedClass);

    private sealed class RetryingProbeTokenEvent() : TokenEvent(null!)
    {
        public int Attempts { get; private set; }

        public override ExecuteResult Execute(TokenExecutor? tokenExecutor)
        {
            Attempts += 1;
            return ExecuteResult.Retry;
        }
    }

    private sealed class DerivingProbeTokenEvent(Action onExecute) : TokenEvent(null!)
    {
        public override ExecuteResult Execute(TokenExecutor? tokenExecutor)
        {
            onExecute();
            return ExecuteResult.Done;
        }
    }

    private sealed class ReplayMap : IDisposable
    {
        private readonly IDisposable _restore;

        internal StrategicMap Map { get; }

        public ReplayMap()
        {
            Map = new StrategicMap(null, holder: EngineFixture.Engine);
            _restore = EngineFixture.UseMap(Map);
            LocalPlayerCommunicationControl communication = new(EngineFixture.Engine);
            communication.Setup(Map.Players.Count);
            for (int i = 0; i < Map.Players.Count; i++)
            {
                communication.SetConnectionMode(mode: ConnectionMode.Global, index: PlayerId.FromInt32(i));
            }

            _ = Map.PlayerCommunicator.ActivatePlayerCommunicationControl(communication);
            communication.Release();
            Map.TokenManager!.Initialize(Map.PlayerCommunicator);
            Map.TokenManager.TokenExecutor.HoldTacticalBattle = true;
            Map.TokenManager.TokenExecutor.ActivateTacticalBattle(PlayerId.Player1.Value);
        }

        internal void InstallField()
        {
            MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = Map };
            MapLevel level = new(container);
            level.CreateMapFieldList(1, 1);
            container.Width = 1;
            container.Height = 1;
            container.LevelCount = 1;
            Map.MapContainer = container;
            EngineMessage.InitializeMessage(out EngineMessage message, messageId: 0x2000_0008, sender: Map);
            message.Payload = EngineFixture.Engine;
            level.MessageProc(ref message, sender: Map);
        }

        internal void Add(PlayerId player, TokenEvent tokenEvent)
        {
            Map.TokenManager!.GetTokenControl(player)!.AddEvent(tokenEvent);
            _ = tokenEvent.Release();
        }

        internal void Drain()
        {
            for (int i = 0; i < 8; i++)
            {
                Map.TokenManager!.Process();
            }
        }

        public void Dispose()
        {
            _restore.Dispose();
            Map.Dispose();
        }
    }
}
