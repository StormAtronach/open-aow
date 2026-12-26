using System.Text.Json;
using Aow.Engine.Nodes;
using Aow.Game.AI;
using Aow.Game.AI.Groups;
using Aow.Game.Commands;
using Aow.Game.Host;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Recording;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Headless;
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
        using EndTurnTokenEvent endTurn = new(null)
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

        using ArmyDefaultMoveTokenEvent move = new(null) { Holder = EngineFixture.Engine };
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
            map.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 11 });
            // Outside-stream host action covering add index 1.
            using (recorder.HostInput("capture-locations", alwaysMarks: true, outsideStream: true))
            {
                map.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 22 });
            }

            // In-stream host action covering add index 2.
            using (recorder.HostInput("leader-attack", alwaysMarks: true, outsideStream: false))
            {
                map.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 33 });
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
        replay.Map.TokenManager.TokenExecutor.SetExecuteTokenEventHandler(tokenEvent =>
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
            replay.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 22 });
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
                .Add("addFrames", new FormatJson.JsonInteger(root.GetProperty("addFrames").GetInt32()))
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
        string eventsText = """{"seat":2,"queue":"player","origin":"ai","counter":1,"round":0,"addCounter":1,"addRound":0,"addDay":1,"addIndex":0,"addFrames":0,"day":1,"class":"SyncTokenEvent","event":{"TokenCounter":-1}}""" + "\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 3);

        for (int i = 0; i < 5 && !injector.IsStalled; i++)
        {
            injector.Step();
            replay.Map.TokenManager.Process();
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
                .Add("addFrames", new FormatJson.JsonInteger(root.GetProperty("addFrames").GetInt32()))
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
        TokenExecutor executor = replay.Map.TokenManager.TokenExecutor;
        int logCalls = 0;
        executor.SetExecuteTokenEventHandler(_ =>
        {
            logCalls += 1;
            throw new InvalidOperationException("token log fault");
        });

        TokenEvent systemEvent = new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 1 };
        executor.AddSystemEvent(systemEvent);
        _ = systemEvent.Release();
        replay.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 2 });
        replay.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 3 });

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
        TokenExecutor executor = replay.Map.TokenManager.TokenExecutor;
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

        EngineFixture.Engine.Hooks.TokenEventAdded += OnAdded;
        EngineFixture.Engine.Hooks.TokenEventExecuting += OnExecuting;
        EngineFixture.Engine.Hooks.TokenEventExecuted += OnExecuted;
        EngineFixture.Engine.Hooks.TokenEventValidated += OnValidated;
        try
        {
            TokenEvent systemEvent = new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 10 };
            executor.AddSystemEvent(systemEvent);
            _ = systemEvent.Release();
            replay.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 20 });
            executor.ReportValidated(new SyncTokenEvent(null) { Holder = EngineFixture.Engine }, isValid: true);
            replay.Drain();
        }
        finally
        {
            EngineFixture.Engine.Hooks.TokenEventAdded -= OnAdded;
            EngineFixture.Engine.Hooks.TokenEventExecuting -= OnExecuting;
            EngineFixture.Engine.Hooks.TokenEventExecuted -= OnExecuted;
            EngineFixture.Engine.Hooks.TokenEventValidated -= OnValidated;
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
        replay.Map.Players.GetPlayers(PlayerId.Player1).PlayerType = PlayerType.Cpu3;
        _ = replay.Map.AIExecutor.ActivatePlayer(PlayerId.Player1);
        Assert.True(replay.Map.AIExecutor.Status.Contains(AIExecutorStatuses.Enabled));

        // Queue a retrying event so TokenExecutor.ExecuteCount advances on every frame while no
        // execution completes and AIExecutor stays Enabled.
        RetryingProbeTokenEvent retrying = new();
        replay.Add(PlayerId.Player1, tokenEvent: retrying);

        string eventsText = "{\"seat\":1,\"queue\":\"player\",\"origin\":\"host\",\"counter\":5,\"round\":0,\"addCounter\":5,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"addFrames\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":9}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 3, mode: TokenReplayMode.LiveAI, activeStallFrames: 8);

        for (int i = 0; i < 15 && !injector.IsStalled; i++)
        {
            injector.Step();
            replay.Map.TokenManager.Process();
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
        Player player = replay.Map.Players.GetPlayers(PlayerId.Player1);
        player.LockBusy();

        string eventsText = "{\"seat\":1,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"addFrames\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":11}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 4, mode: TokenReplayMode.Injected, activeStallFrames: 15);

        // Stay busy on day 1 past the 4-frame idle stall window while waiting for day 2.
        for (int i = 0; i < 7; i++)
        {
            injector.Step();
            replay.Map.TokenManager.Process();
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

        string eventsText = "{\"seat\":1,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"addFrames\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":19}}\n";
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

        string eventsText = "{\"host\":\"equip-items\",\"outsideStream\":true,\"counter\":0,\"round\":0,\"day\":1,\"addsAtStart\":0,\"adds\":0,\"addFrames\":0}\n";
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
        replay.Map.Players.GetPlayers(PlayerId.Player1).PlayerType = PlayerType.Human;

        // First human input is flipped to ai (skipped), leaving the second input waiting at addIndex 1.
        string eventsText =
            "{\"seat\":1,\"queue\":\"player\",\"origin\":\"ai\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"addFrames\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":23}}\n" +
            "{\"seat\":1,\"queue\":\"player\",\"origin\":\"host\",\"counter\":1,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":1,\"addFrames\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":24}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 3, mode: TokenReplayMode.LiveAI);

        for (int i = 0; i < 6 && !injector.IsStalled; i++)
        {
            injector.Step();
            replay.Map.TokenManager.Process();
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
        replay.Map.Players.GetPlayers(PlayerId.Player1).PlayerType = PlayerType.Human;
        replay.Map.Players.GetPlayers(PlayerId.Player2).PlayerType = PlayerType.Cpu3;

        // Human input on seat 1 is flipped to ai at addIndex 0 while AI activity on seat 2 adds
        // NegotiateTokenEvent, advancing the add clock to 1.
        string eventsText =
            "{\"seat\":1,\"queue\":\"player\",\"origin\":\"ai\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"addFrames\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":23}}\n" +
            "{\"seat\":2,\"queue\":\"player\",\"origin\":\"ai\",\"counter\":1,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":1,\"addFrames\":0,\"day\":2,\"class\":\"NegotiateTokenEvent\",\"event\":{\"TokenCounter\":-1}}\n" +
            "{\"seat\":1,\"queue\":\"player\",\"origin\":\"host\",\"counter\":2,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":2,\"addFrames\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":24}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 10, mode: TokenReplayMode.LiveAI);

        replay.Add(PlayerId.Player2, tokenEvent: new NegotiateTokenEvent(null) { Holder = EngineFixture.Engine, Location = new MapCoordinate(X: -1, Y: 0, MapLevel: 0) });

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
        replay.Map.Players.GetPlayers(PlayerId.Player1).PlayerType = PlayerType.Cpu3;

        string eventsText = "{\"seat\":1,\"queue\":\"player\",\"origin\":\"host\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"addFrames\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":25}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 10, mode: TokenReplayMode.LiveAI);

        // Live AI adds at addIndex 0 where the recording had a host input: the add-clock gate stalls.
        replay.Add(PlayerId.Player1, tokenEvent: new NegotiateTokenEvent(null) { Holder = EngineFixture.Engine, Location = new MapCoordinate(X: -1, Y: 0, MapLevel: 0) });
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
        TokenExecutor executor = replay.Map.TokenManager.TokenExecutor;
        int derivedAdded = 0;

        // Input A (Player1, addIndex 0) derives a system event when executed. Input B (Player2,
        // addIndex 1) and Input C (System, addIndex 2) were co-queued at addCounter 0 before A ran.
        string eventsText =
            "{\"seat\":1,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"addFrames\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":1}}\n" +
            "{\"seat\":2,\"queue\":\"player\",\"origin\":\"human\",\"counter\":2,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":1,\"addFrames\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":2}}\n" +
            "{\"seat\":null,\"queue\":\"system\",\"origin\":\"human\",\"counter\":1,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":2,\"addFrames\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":3}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(
            replay.Map,
            stream: stream,
            materialize: input => input.AddIndex == 0
                ? new DerivingProbeTokenEvent(() =>
                {
                    derivedAdded += 1;
                    TokenEvent derived = new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 99 };
                    executor.AddSystemEvent(derived);
                    _ = derived.Release();
                })
                : new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = (int)input.AddIndex + 1 },
            stallFrames: 10);

        // First Step must inject all three co-queued inputs before Process executes A and derives.
        injector.Step();
        Assert.False(injector.IsStalled, userMessage: injector.StallReason ?? "");
        Assert.Equal(3, injector.InjectedCount);
        Assert.True(injector.IsExhausted);
        Assert.Equal(1, replay.Map.TokenManager.GetTokenControl(PlayerId.Player1).Count);
        Assert.Equal(1, replay.Map.TokenManager.GetTokenControl(PlayerId.Player2).Count);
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

        // A line with addCounter and addDay present but addFrames absent fails naming addFrames.
        string missingAddFramesLine = "{\"seat\":1,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1}}\n";

        InvalidDataException missingAddFramesError = Assert.Throws<InvalidDataException>(() => RecordedStream.Parse(new StringReader(missingAddFramesLine)));

        Assert.Contains("addFrames", actualString: missingAddFramesError.Message, comparisonType: StringComparison.Ordinal);
        Assert.Contains("predates the add-frames field", actualString: missingAddFramesError.Message, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void StallDuringHostActionStopsStepAndKeepsFirstStallReason()
    {
        using ReplayMap replay = new();
        replay.InstallField();
        replay.Map.Day = 2;
        replay.Map.CurrentPlayer = PlayerId.Player1;

        string eventsText =
            "{\"host\":\"capture-locations\",\"outsideStream\":true,\"counter\":0,\"round\":0,\"day\":2,\"addsAtStart\":0,\"adds\":1,\"addFrames\":0}\n" +
            "{\"seat\":1,\"queue\":\"player\",\"origin\":\"ai\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":1,\"addFrames\":0,\"day\":2,\"class\":\"NegotiateTokenEvent\",\"event\":{\"TokenCounter\":-1}}\n" +
            "{\"seat\":1,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":2,\"addFrames\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":9}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));

        // The host action adds two events instead of one, colliding with the kept ai-origin line at
        // addIndex 1. Step stops before the human input at addIndex 2 and preserves the first reason.
        using TokenInjector injector = new(
            replay.Map,
            stream: stream,
            mode: TokenReplayMode.LiveAI,
            runHostAction: _ =>
            {
                replay.Map.TokenManager.GetTokenControl(PlayerId.Player1).AddEvent(new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 1 });
                replay.Map.TokenManager.GetTokenControl(PlayerId.Player1).AddEvent(new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 2 });
                return true;
            },
            materialize: static _ => new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 9 },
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
        replay.Map.TokenManager.TokenExecutor.SetExecuteTokenEventHandler(tokenEvent =>
        {
            if (tokenEvent is SyncTokenEvent sync)
            {
                executedValues.Add(sync.SyncValue);
            }
        });

        string eventsText = "{\"seat\":null,\"queue\":\"system\",\"origin\":\"human\",\"counter\":1,\"round\":0,\"addCounter\":1,\"addRound\":0,\"addDay\":2,\"addIndex\":1,\"addFrames\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":303}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 10);

        // At addClock 0 the system input at addIndex 1 must wait.
        injector.Step();
        Assert.Equal(0, injector.InjectedCount);
        Assert.False(injector.IsStalled);

        // Adding and executing one prior event advances the add clock and token counter to 1.
        replay.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 101 });
        replay.Map.TokenManager.Process();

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
        TokenExecutor executor = replay.Map.TokenManager.TokenExecutor;
        void AdvanceToRound(int targetRound)
        {
            while (executor.Round < targetRound)
            {
                executor.ActivateNextTokenControl();
            }
        }

        AdvanceToRound(1);

        string eventsText =
            "{\"seat\":2,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":2,\"addCounter\":0,\"addRound\":2,\"addDay\":2,\"addIndex\":0,\"addFrames\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":401}}\n" +
            "{\"seat\":null,\"queue\":\"system\",\"origin\":\"human\",\"counter\":1,\"round\":3,\"addCounter\":0,\"addRound\":3,\"addDay\":2,\"addIndex\":1,\"addFrames\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":402}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 10);

        // Round 1 is before addRound 2, so Player2 stays waiting even in Simultaneous mode.
        injector.Step();
        Assert.Equal(0, injector.InjectedCount);

        // At Round 2, Player2 injects even though CurrentPlayer is Player1.
        AdvanceToRound(2);
        injector.Step();
        Assert.Equal(1, injector.InjectedCount);
        Assert.Equal(1, replay.Map.TokenManager.GetTokenControl(PlayerId.Player2).Count);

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
        string eventsText = "{\"seat\":1,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":1,\"addIndex\":0,\"addFrames\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":505}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 10);

        // Must inject on day 1 (addDay), not wait for day 2 (execution day).
        injector.Step();
        Assert.False(injector.IsStalled, userMessage: injector.StallReason ?? "");
        Assert.True(injector.IsExhausted);
        Assert.Equal(1, injector.InjectedCount);
        Assert.Equal(1, replay.Map.TokenManager.GetTokenControl(PlayerId.Player1).Count);
    }

    [Fact]
    public void StallsWhenAddClockPassesRecordedAddIndex()
    {
        using ReplayMap replay = new();
        replay.InstallField();
        replay.Map.Day = 2;
        replay.Map.CurrentPlayer = PlayerId.Player1;

        string eventsText = "{\"seat\":1,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"addFrames\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":606}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 10);

        // Advance the add clock to 1 before Step runs.
        replay.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 1 });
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
        Player player = replay.Map.Players.GetPlayers(PlayerId.Player1);
        player.LockBusy();

        string eventsText = "{\"seat\":1,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"addFrames\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":707}}\n";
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
        Action<RandomTraceEvent>? previousTrace = EngineFixture.Engine.Random.Trace;
        try
        {
            using (ReplayMap recorded = new())
            {
                recorded.InstallField();
                recorded.Map.Day = 1;
                recorded.Map.CurrentPlayer = PlayerId.Player1;
                EngineFixture.Engine.Random.Seed = 123_456_789;
                recorded.Map.DefendersSeed = 123_456_789;
                EngineFixture.Engine.Random.Trace = recordedRandom.Add;
                using StringWriter eventsWriter = new() { NewLine = "\n" };
                using StringWriter traceWriter = new() { NewLine = "\n" };
                using (TokenRecorder recorder = new(recorded.Map, events: eventsWriter, trace: traceWriter))
                {
                    ArmyDefaultMoveTokenEvent move = new(null) { Holder = EngineFixture.Engine };
                    _ = move.Path.AddMapCoordinate(0, 0, 0);
                    recorded.Add(PlayerId.Player1, tokenEvent: move);
                    recorded.Drain();
                    _ = recorded.Map.Random(10_000);
                    _ = EngineFixture.Engine.Random.Next(10_000);
                }

                EngineFixture.Engine.Random.Trace = null;
                File.WriteAllText(tempEvents, contents: eventsWriter.ToString());
                recordedTrace = Lines(traceWriter);
            }

            List<RandomTraceEvent> replayedRandom = [];
            List<string> replayedTrace;
            bool previousSuppress = EngineFixture.Engine.Hooks.SuppressAI;
            EngineFixture.Engine.Hooks.SuppressAI = true;
            try
            {
                using ReplayMap replay = new();
                replay.InstallField();
                replay.Map.Day = 1;
                replay.Map.CurrentPlayer = PlayerId.Player1;
                EngineFixture.Engine.Random.Seed = 123_456_789;
                replay.Map.DefendersSeed = 123_456_789;
                EngineFixture.Engine.Random.Trace = replayedRandom.Add;
                using StringWriter eventsWriter = new() { NewLine = "\n" };
                using StringWriter traceWriter = new() { NewLine = "\n" };
                using (TokenRecorder recorder = new(replay.Map, events: eventsWriter, trace: traceWriter))
                using (TokenInjector injector = TokenInjector.FromFile(replay.Map, path: tempEvents, mode: TokenReplayMode.Injected))
                {
                    for (int i = 0; i < 16 && !injector.IsStalled && !injector.IsExhausted; i++)
                    {
                        injector.Step();
                        replay.Map.TokenManager.Process();
                    }

                    replay.Drain();
                    Assert.False(injector.IsStalled, userMessage: injector.StallReason);
                    Assert.True(injector.IsExhausted);
                    Assert.Equal(1, injector.InjectedCount);
                    _ = replay.Map.Random(10_000);
                    _ = EngineFixture.Engine.Random.Next(10_000);
                }

                EngineFixture.Engine.Random.Trace = null;
                replayedTrace = Lines(traceWriter);
            }
            finally
            {
                EngineFixture.Engine.Hooks.SuppressAI = previousSuppress;
            }

            Assert.NotEmpty(recordedRandom);
            Assert.Equal(recordedTrace, replayedTrace);
            Assert.Equal(recordedRandom, replayedRandom);
        }
        finally
        {
            EngineFixture.Engine.Random.Trace = previousTrace;
            if (File.Exists(tempEvents))
            {
                File.Delete(tempEvents);
            }
        }
    }

    [Fact]
    public void InjectedReplayReproducesClearedQueueDroppedInputAndMatchesTrace()
    {
        // Input A is queued at addIndex 0, the seat's token control is cleared before A executes
        // (matching TacticalBattle.cs:84), and input B is added at addIndex 1 and executes.
        string recordedEvents;
        List<string> recordedTrace;
        using (ReplayMap recorded = new())
        {
            recorded.InstallField();
            recorded.Map.Day = 2;
            recorded.Map.CurrentPlayer = PlayerId.Player1;
            using StringWriter events = new() { NewLine = "\n" };
            using StringWriter trace = new() { NewLine = "\n" };
            using (TokenRecorder recorder = new(recorded.Map, events: events, trace: trace))
            {
                recorded.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 11 });
                recorded.Map.TokenManager.GetTokenControl(PlayerId.Player1).ClearEvents();
                recorded.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 22 });
                recorded.Map.TokenManager.Process();
            }

            recordedEvents = events.ToString();
            recordedTrace = Lines(trace);
        }

        string replayedEvents;
        List<string> replayedTrace;
        using (ReplayMap replay = new())
        {
            replay.InstallField();
            replay.Map.Day = 2;
            replay.Map.CurrentPlayer = PlayerId.Player1;
            using StringWriter events = new() { NewLine = "\n" };
            using StringWriter trace = new() { NewLine = "\n" };
            using TokenRecorder recorder = new(replay.Map, events: events, trace: trace);
            RecordedStream stream = RecordedStream.Parse(new StringReader(recordedEvents));
            Assert.Equal(2, stream.Inputs.Count);
            Assert.Contains(stream.Inputs, static item => !item.Executed && item.AddIndex == 0);

            // Clear seat 1's queue right after addIndex 0 enters it, mirroring a battle start
            // clearing the local control before the queued input executes.
            TokenExecutor executor = replay.Map.TokenManager.TokenExecutor;
            int addsSeen = 0;
            void ClearFirstAdd(object? sender, TokenEventAddedEventArgs e)
            {
                if (ReferenceEquals(sender, executor) && ++addsSeen == 1)
                {
                    replay.Map.TokenManager.GetTokenControl(PlayerId.Player1).ClearEvents();
                }
            }

            EngineFixture.Engine.Hooks.TokenEventAdded += ClearFirstAdd;
            try
            {
                using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 10);
                injector.Step();
                replay.Map.TokenManager.Process();
                injector.VerifyComplete();

                Assert.False(injector.IsStalled, userMessage: injector.StallReason ?? "");
                Assert.True(injector.IsExhausted);
                Assert.Equal(2, injector.InjectedCount);
            }
            finally
            {
                EngineFixture.Engine.Hooks.TokenEventAdded -= ClearFirstAdd;
            }

            recorder.Dispose();
            replayedEvents = events.ToString();
            replayedTrace = Lines(trace);
        }

        Assert.Equal(recordedTrace, replayedTrace);
        Assert.Equal(recordedEvents, replayedEvents);
    }

    [Fact]
    public void WaitsRecordedAddFramesBeforeInjectingAndStallsIfFramesPass()
    {
        using ReplayMap replay = new();
        replay.InstallField();
        replay.Map.Day = 2;
        replay.Map.CurrentPlayer = PlayerId.Player1;

        // addFrames 8 exceeds stallFrames 3: counting up addFrames must not trigger an idle stall.
        string eventsText = "{\"seat\":1,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"addFrames\":8,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":808}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 3);

        for (int frame = 0; frame < 8; frame++)
        {
            injector.Step();
            Assert.False(injector.IsStalled, userMessage: injector.StallReason ?? "");
            Assert.Equal(0, injector.InjectedCount);
            replay.Map.TokenManager.Process();
        }

        injector.Step();
        Assert.False(injector.IsStalled, userMessage: injector.StallReason ?? "");
        Assert.True(injector.IsExhausted);
        Assert.Equal(1, injector.InjectedCount);

        // Passing addFrames at the matching place stalls immediately.
        using ReplayMap late = new();
        late.InstallField();
        late.Map.Day = 2;
        late.Map.CurrentPlayer = PlayerId.Player1;
        string lateText = "{\"seat\":1,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"addFrames\":1,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":809}}\n";
        using TokenInjector lateInjector = new(late.Map, stream: RecordedStream.Parse(new StringReader(lateText)), stallFrames: 10);
        late.Map.TokenManager.Process();
        late.Map.TokenManager.Process();
        lateInjector.Step();

        Assert.True(lateInjector.IsStalled);
        Assert.Contains("passed recorded addFrames 1", actualString: lateInjector.StallReason ?? "", comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void LiveAIReplayStallsOnUnobservedKeptAIInputsAtVerifyComplete()
    {
        using ReplayMap replay = new();
        replay.InstallField();
        replay.Map.Day = 2;
        replay.Map.CurrentPlayer = PlayerId.Player1;

        string eventsText =
            "{\"seat\":1,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"addFrames\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":1}}\n" +
            "{\"seat\":2,\"queue\":\"player\",\"origin\":\"ai\",\"counter\":1,\"round\":0,\"addCounter\":1,\"addRound\":0,\"addDay\":2,\"addIndex\":1,\"addFrames\":0,\"day\":2,\"class\":\"NegotiateTokenEvent\",\"event\":{\"TokenCounter\":-1}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 10, mode: TokenReplayMode.LiveAI);

        injector.Step();
        replay.Map.TokenManager.Process();

        Assert.Equal(1, injector.InjectedCount);
        Assert.Equal(1, injector.KeptAICount);
        Assert.Equal(0, injector.SeenAICount);
        Assert.False(injector.IsExhausted);
        Assert.False(injector.IsStalled);

        injector.VerifyComplete();

        Assert.True(injector.IsStalled);
        Assert.Contains("1 unobserved ai-origin input", actualString: injector.StallReason ?? "", comparisonType: StringComparison.Ordinal);
        Assert.Contains("NegotiateTokenEvent", actualString: injector.StallReason ?? "", comparisonType: StringComparison.Ordinal);
        Assert.Contains("addIndex 1", actualString: injector.StallReason ?? "", comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void LiveAIReplayCountsSeenKeptAIInputsAndPassesVerifyComplete()
    {
        using ReplayMap replay = new();
        replay.InstallField();
        replay.Map.Day = 2;
        replay.Map.CurrentPlayer = PlayerId.Player1;

        string eventsText =
            "{\"seat\":1,\"queue\":\"player\",\"origin\":\"human\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"addFrames\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":1}}\n" +
            "{\"seat\":2,\"queue\":\"player\",\"origin\":\"ai\",\"counter\":1,\"round\":0,\"addCounter\":1,\"addRound\":0,\"addDay\":2,\"addIndex\":1,\"addFrames\":0,\"day\":2,\"class\":\"NegotiateTokenEvent\",\"event\":{\"TokenCounter\":-1}}\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 10, mode: TokenReplayMode.LiveAI);

        injector.Step();
        replay.Map.TokenManager.Process();
        replay.Add(PlayerId.Player2, tokenEvent: new NegotiateTokenEvent(null) { Holder = EngineFixture.Engine, Location = new MapCoordinate(X: -1, Y: 0, MapLevel: 0) });
        replay.Map.TokenManager.Process();
        injector.VerifyComplete();

        Assert.False(injector.IsStalled, userMessage: injector.StallReason ?? "");
        Assert.True(injector.IsExhausted);
        Assert.Equal(1, injector.KeptAICount);
        Assert.Equal(1, injector.SeenAICount);
    }

    [Fact]
    public void StalePrefetchUnexecutedInputExecutesLoudlyOnReplay()
    {
        // Known limit of dropped-input replay: a stale prefetch drop has no matching drop on
        // replay because the injector materializes a fresh event with TokenCounter -1, so replay
        // executes it and flips executed/trace loudly.
        string recordedEvents;
        using (ReplayMap recorded = new())
        {
            recorded.InstallField();
            recorded.Map.Day = 2;
            recorded.Map.TokenManager.TokenExecutor.RestoreCounters(tokenCounter: 5, round: 0, executeCount: 0);
            using StringWriter events = new() { NewLine = "\n" };
            using StringWriter trace = new() { NewLine = "\n" };
            using (TokenRecorder recorder = new(recorded.Map, events: events, trace: trace))
            {
                recorded.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null) { Holder = EngineFixture.Engine, TokenCounter = 1, SyncValue = 55 });
                recorded.Map.TokenManager.Process();
            }

            recordedEvents = events.ToString();
            Assert.Empty(Lines(trace));
        }

        using ReplayMap replay = new();
        replay.InstallField();
        replay.Map.Day = 2;
        replay.Map.TokenManager.TokenExecutor.RestoreCounters(tokenCounter: 5, round: 0, executeCount: 0);
        using StringWriter replayEvents = new() { NewLine = "\n" };
        using StringWriter replayTrace = new() { NewLine = "\n" };
        using TokenRecorder replayRecorder = new(replay.Map, events: replayEvents, trace: replayTrace);
        RecordedStream stream = RecordedStream.Parse(new StringReader(recordedEvents));
        using TokenInjector injector = new(replay.Map, stream: stream, stallFrames: 10);
        injector.Step();
        replay.Map.TokenManager.Process();
        injector.VerifyComplete();
        replayRecorder.Dispose();

        // Loud divergence: trace gained an execution and replayed events omits "executed":false.
        _ = Assert.Single(Lines(replayTrace));
        Assert.DoesNotContain("\"executed\":false", actualString: replayEvents.ToString(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void SegmentEndKeptAILineOnLastFramePassesWhenSeenAndStallsIfHostStopsEarly()
    {
        string eventsText = string.Join('\n', values:
        [
            "{\"seat\":1,\"queue\":\"player\",\"origin\":\"ai\",\"counter\":0,\"round\":0,\"addCounter\":0,\"addRound\":0,\"addDay\":2,\"addIndex\":0,\"addFrames\":0,\"day\":2,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":1}}",
            "{\"seat\":1,\"queue\":\"player\",\"origin\":\"ai\",\"counter\":1,\"round\":0,\"addCounter\":1,\"addRound\":0,\"addDay\":2,\"addIndex\":1,\"addFrames\":2,\"day\":2,\"class\":\"EndTurnTokenEvent\",\"event\":{\"TokenCounter\":-1,\"Day\":2,\"Player\":1,\"Mode\":\"EndTurn\"}}",
            "{\"seat\":1,\"queue\":\"player\",\"origin\":\"ai\",\"counter\":2,\"round\":0,\"addCounter\":2,\"addRound\":0,\"addDay\":3,\"addIndex\":2,\"addFrames\":0,\"day\":3,\"class\":\"SyncTokenEvent\",\"event\":{\"TokenCounter\":-1,\"SyncValue\":2}}",
        ]) + "\n";

        // Case 1: segment slice [0, 2) sees its final kept AI line at addIndex 1 before VerifyComplete.
        using (ReplayMap full = new())
        {
            full.InstallField();
            full.Map.Day = 2;
            RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
            using TokenInjector injector = new(full.Map, stream: stream, stallFrames: 10, mode: TokenReplayMode.LiveAI, initialAddCount: 0, endAddIndexExclusive: 2);
            injector.Step();
            full.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 1 });
            full.Map.TokenManager.Process();
            full.Map.TokenManager.Process();
            full.Map.TokenManager.Process();
            full.Add(PlayerId.Player1, tokenEvent: new EndTurnTokenEvent(null) { Holder = EngineFixture.Engine, Day = 2, Player = PlayerId.Player1, Mode = EndTurnTokenEventMode.EndTurn });
            injector.VerifyComplete();

            Assert.False(injector.IsStalled, userMessage: injector.StallReason ?? "");
            Assert.True(injector.IsExhausted);
            Assert.Equal(2, injector.KeptAICount);
            Assert.Equal(2, injector.SeenAICount);
        }

        // Case 2: host stops before addIndex 1 fires, so VerifyComplete stalls naming the missing line.
        using (ReplayMap earlyStop = new())
        {
            earlyStop.InstallField();
            earlyStop.Map.Day = 2;
            RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
            using TokenInjector injector = new(earlyStop.Map, stream: stream, stallFrames: 10, mode: TokenReplayMode.LiveAI, initialAddCount: 0, endAddIndexExclusive: 2);
            injector.Step();
            earlyStop.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 1 });
            earlyStop.Map.TokenManager.Process();
            injector.VerifyComplete();

            Assert.True(injector.IsStalled);
            Assert.False(injector.IsExhausted);
            Assert.Equal(2, injector.KeptAICount);
            Assert.Equal(1, injector.SeenAICount);
            Assert.Contains("EndTurnTokenEvent", actualString: injector.StallReason ?? "", comparisonType: StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ResumeAfterNewDayGuardsEmptyTurnOrderNoPlayingPlayerAndNoLocalHuman()
    {
        // Empty TurnOrder on both day 1 and later days stalls cleanly without throwing or modifying SeatedPlayer.
        using (ReplayMap emptyOrder = new())
        {
            emptyOrder.InstallField();
            emptyOrder.Map.Day = 2;
            emptyOrder.Map.SeatedPlayer = PlayerId.Player1;
            emptyOrder.Map.TurnOrder.Clear();
            emptyOrder.Map.SetupPlayerControl(PlayMode.Turn, connection: PlayerConnectionType.Local);
            TurnPlayerControl control = Assert.IsType<TurnPlayerControl>(emptyOrder.Map.PlayerControl);

            (bool day1Resumed, string? day1Stall) = control.ResumeAfterNewDay(isInitialDay: true);
            Assert.False(day1Resumed);
            Assert.Contains("TurnOrder is empty", actualString: day1Stall ?? "", comparisonType: StringComparison.Ordinal);
            Assert.Equal(PlayerId.Player1, emptyOrder.Map.SeatedPlayer);

            (bool laterResumed, string? laterStall) = control.ResumeAfterNewDay(isInitialDay: false);
            Assert.False(laterResumed);
            Assert.Contains("TurnOrder is empty", actualString: laterStall ?? "", comparisonType: StringComparison.Ordinal);
            Assert.Equal(PlayerId.Player1, emptyOrder.Map.SeatedPlayer);
        }

        // No Playing player in TurnOrder stalls cleanly without modifying SeatedPlayer or looping past the end.
        using (ReplayMap nonePlaying = new())
        {
            nonePlaying.InstallField();
            nonePlaying.Map.Day = 2;
            nonePlaying.Map.SeatedPlayer = PlayerId.Player1;
            nonePlaying.Map.TurnOrder.Clear();
            nonePlaying.Map.TurnOrder.Add(0);
            nonePlaying.Map.TurnOrder.Add(1);
            nonePlaying.Map.Players.GetPlayers(0).Status = PlayerStatus.Terminated;
            nonePlaying.Map.Players.GetPlayers(1).Status = PlayerStatus.Terminated;
            nonePlaying.Map.SetupPlayerControl(PlayMode.Turn, connection: PlayerConnectionType.Local);
            TurnPlayerControl control = Assert.IsType<TurnPlayerControl>(nonePlaying.Map.PlayerControl);

            (bool resumed, string? stall) = control.ResumeAfterNewDay(isInitialDay: false);
            Assert.False(resumed);
            Assert.Contains("no Playing player", actualString: stall ?? "", comparisonType: StringComparison.Ordinal);
            Assert.Equal(PlayerId.Player1, nonePlaying.Map.SeatedPlayer);
        }

        // All-CPU map (no local human). The switch is off, so an empty list leaves the constructor seat.
        using (ReplayMap allCpu = new())
        {
            allCpu.InstallField();
            allCpu.Map.Day = 1;
            allCpu.Map.Players.GetPlayers(0).PlayerType = PlayerType.Independent;
            allCpu.Map.Players.GetPlayers(0).Status = PlayerStatus.Playing;
            allCpu.Map.Players.GetPlayers(1).PlayerType = PlayerType.Cpu1;
            allCpu.Map.Players.GetPlayers(1).Status = PlayerStatus.Playing;
            allCpu.Map.Players.Update();
            Assert.Empty(allCpu.Map.Players.LocalHumanPlayers);
            allCpu.Map.TurnOrder.Clear();
            allCpu.Map.TurnOrder.Add(0);
            allCpu.Map.TurnOrder.Add(1);
            allCpu.Map.SetupPlayerControl(PlayMode.Turn, connection: PlayerConnectionType.Local);
            TurnPlayerControl control = Assert.IsType<TurnPlayerControl>(allCpu.Map.PlayerControl);

            (bool day1Resumed, string? day1Stall) = control.ResumeAfterNewDay(isInitialDay: true);
            Assert.True(day1Resumed);
            Assert.Null(day1Stall);
            Assert.Equal(PlayerId.Player1, allCpu.Map.SeatedPlayer);

            allCpu.Map.Day = 2;
            (bool laterResumed, string? laterStall) = control.ResumeAfterNewDay(isInitialDay: false);
            Assert.True(laterResumed);
            Assert.Null(laterStall);
            Assert.Equal(PlayerId.Player1, allCpu.Map.SeatedPlayer);
        }
    }

    [Fact]
    public void MoveSfxDrawTrackerPopsOnlyActiveEventOnSeedAssigned()
    {
        MoveSfxDrawTracker tracker = new();

        // Earlier trace line draws survive a later event's mid-event reseed.
        tracker.RecordOpportunity(traceLine: 1, counter: 10, executeCount: 1, seatedPlayerNumber: 0, viewHexX: 2, viewHexY: 3, viewWidthHex: 12, viewHeightHex: 10, viewMapLevel: 0);
        tracker.RecordPlay(traceLine: 1, counter: 10, executeCount: 1, sfxIndex: 4, childCount: 2);
        // Zero child count does not draw Random and is ignored.
        tracker.RecordPlay(traceLine: 1, counter: 10, executeCount: 2, sfxIndex: 5, childCount: 0);

        // Active event draws before and after a mid-event reseed.
        tracker.RecordOpportunity(traceLine: 2, counter: 11, executeCount: 1, seatedPlayerNumber: 0, viewHexX: 2, viewHexY: 3, viewWidthHex: 12, viewHeightHex: 10, viewMapLevel: 0);
        tracker.RecordPlay(traceLine: 2, counter: 11, executeCount: 1, sfxIndex: 3, childCount: 2);
        tracker.RecordPlay(traceLine: 2, counter: 11, executeCount: 3, sfxIndex: 6, childCount: 4);
        tracker.OnSeedAssigned(traceLine: 2, counter: 11);
        tracker.RecordPlay(traceLine: 2, counter: 11, executeCount: 7, sfxIndex: 7, childCount: 2);

        // Derived events share counter -1 and stay separated by traceLine.
        tracker.RecordPlay(traceLine: 3, counter: -1, executeCount: 2, sfxIndex: 8, childCount: 3);
        tracker.RecordPlay(traceLine: 4, counter: -1, executeCount: 1, sfxIndex: 9, childCount: 2);
        tracker.OnSeedAssigned(traceLine: 4, counter: -1);

        int[][] draws = tracker.ExportPostReseedDraws();
        Assert.Equal(3, draws.Length);
        Assert.Equal([1, 10, 1, 4, 2], draws[0]);
        Assert.Equal([2, 11, 7, 7, 2], draws[1]);
        Assert.Equal([3, -1, 2, 8, 3], draws[2]);

        // Opportunities are never dropped by a mid-event reseed.
        int[][] opportunities = tracker.ExportOpportunities();
        Assert.Equal(2, opportunities.Length);
        Assert.Equal([1, 10, 1, 0, 2, 3, 12, 10, 0], opportunities[0]);
        Assert.Equal([2, 11, 1, 0, 2, 3, 12, 10, 0], opportunities[1]);
    }

    [Fact]
    public void TokenInjectorExposesStartHostActionIndexAndAddCount()
    {
        using ReplayMap replay = new();
        replay.InstallField();
        replay.Map.Day = 2;
        string eventsText = """{"seat":1,"queue":"player","origin":"human","counter":5,"round":0,"addCounter":5,"addRound":0,"addDay":2,"addIndex":12,"addFrames":0,"day":2,"class":"SyncTokenEvent","event":{"TokenCounter":-1}}""" + "\n";
        RecordedStream stream = RecordedStream.Parse(new StringReader(eventsText));
        using TokenInjector injector = new(
            replay.Map,
            stream: stream,
            initialAddCount: 12,
            startHostActionIndex: 7);

        Assert.Equal(7, injector.StartHostActionIndex);
        Assert.Equal(12, injector.AddCount);
    }

    [Fact]
    public void MoveSfxOpportunityHookReceivesSeatedPlayerAndViewRect()
    {
        MoveSfxOpportunityHandler? previousOpportunity = EngineFixture.Engine.Hooks.MoveSfxOpportunity;
        try
        {
            List<int[]> seen = [];
            EngineFixture.Engine.Hooks.MoveSfxOpportunity = (seatedPlayer, viewHexX, viewHexY, viewWidthHex, viewHeightHex, viewMapLevel) =>
                seen.Add([seatedPlayer, viewHexX, viewHexY, viewWidthHex, viewHeightHex, viewMapLevel]);
            EngineFixture.Engine.Hooks.MoveSfxOpportunity(1, viewHexX: 4, viewHexY: 5, viewWidthHex: 20, viewHeightHex: 15, viewMapLevel: 0);
            _ = Assert.Single(seen);
            Assert.Equal([1, 4, 5, 20, 15, 0], seen[0]);
        }
        finally
        {
            EngineFixture.Engine.Hooks.MoveSfxOpportunity = previousOpportunity;
        }
    }

    [Fact]
    public void ResumeAfterNewDayPreservesSavedViewportOnTurnBoundary()
    {
        using ReplayMap resumeMap = new();
        MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = resumeMap.Map };
        MapLevel level = new(container);
        level.CreateMapFieldList(40, 40);
        container.Width = 40;
        container.Height = 40;
        container.LevelCount = 1;
        resumeMap.Map.MapContainer = container;
        IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);

        resumeMap.Map.Day = 2;
        Player independent = resumeMap.Map.Players.GetPlayers(0);
        independent.PlayerType = PlayerType.Independent;
        independent.Status = PlayerStatus.Playing;
        independent.View = new MapCoordinate(X: 5, Y: 5, MapLevel: 0);
        Player playerOne = resumeMap.Map.Players.GetPlayers(1);
        playerOne.PlayerType = PlayerType.Cpu1;
        playerOne.Status = PlayerStatus.Playing;
        resumeMap.Map.Players.Update();
        resumeMap.Map.TurnOrder.Clear();
        resumeMap.Map.TurnOrder.Add(0);
        resumeMap.Map.TurnOrder.Add(1);
        resumeMap.Map.SetupPlayerControl(PlayMode.Turn, connection: PlayerConnectionType.Local);

        HexSpriteMapViewer viewer = new(null)
        {
            HexSpriteMap = resumeMap.Map,
            SceneWidth = 640,
            SceneHeight = 480,
        };
        viewer.ChangeScene(400, 320, mapLevel: 0);
        int expectedPixelX = resumeMap.Map.ViewPixelX;
        int expectedPixelY = resumeMap.Map.ViewPixelY;
        int expectedHexX = resumeMap.Map.ViewHexX;
        int expectedHexY = resumeMap.Map.ViewHexY;

        TurnPlayerControl control = Assert.IsType<TurnPlayerControl>(resumeMap.Map.PlayerControl);
        (bool resumed, string? stall) = control.ResumeAfterNewDay(isInitialDay: false);

        Assert.True(resumed, userMessage: stall ?? "");
        // The switch is off and this map has no local human, so the constructor seat stays.
        Assert.Equal(PlayerId.Player1, resumeMap.Map.SeatedPlayer);
        Assert.Equal(expectedPixelX, resumeMap.Map.ViewPixelX);
        Assert.Equal(expectedPixelY, resumeMap.Map.ViewPixelY);
        Assert.Equal(expectedHexX, resumeMap.Map.ViewHexX);
        Assert.Equal(expectedHexY, resumeMap.Map.ViewHexY);
    }

    [Fact]
    public void SegmentStateSnapshotCapturesTwoSidedMechanismState()
    {
        using ReplayMap map = new();
        map.InstallField();
        map.Map.Day = 2;
        map.Map.SeatedPlayer = PlayerId.Player1;
        _ = map.Map.SetViewPort(0, 0, mapLevel: 0, 320, 240);

        FortifyAIGroup emptyGroup = new(map.Map.AIGroupManager!) { Holder = EngineFixture.Engine, GroupId = 17, Player = PlayerId.Player1, Status = AIGroupStatuses.Done, LeaderId = 41 };
        Hero hero = new(null!) { Holder = EngineFixture.Engine, UnitId = 99 };
        _ = map.Map.Players.GetPlayers(PlayerId.Player1)!.Heroes.AddChild(hero);
        _ = map.Map.HeroControl!.RegisterHero(hero);

        SegmentStateSnapshot snapshot = SegmentStateSnapshot.Capture(map.Map);
        Assert.Equal(1, snapshot.SeatedPlayer);
        Assert.Equal(5, snapshot.ViewRect.Length);
        _ = Assert.Single(snapshot.Groups);
        Assert.Equal(17, snapshot.Groups[0].GroupId);
        Assert.Equal(1, snapshot.Groups[0].Seat);
        Assert.Equal(NameTable.Stored(typeof(FortifyAIGroup)), snapshot.Groups[0].ClassName);
        Assert.Empty(snapshot.Groups[0].UnitIds);
        Assert.Equal(41, snapshot.Groups[0].LeaderId);
        Assert.Equal([99], snapshot.HeroesBySeat[1]);
        Assert.Contains(snapshot.HeroControlSlots, static slot => slot[1] == 99);

        FormatJson.JsonObject json = snapshot.ToJson();
        Assert.Equal(1, Assert.IsType<FormatJson.JsonInteger>(json["seatedPlayer"]).Value);
        FormatJson.JsonArray groupsJson = Assert.IsType<FormatJson.JsonArray>(json["groups"]);
        FormatJson.JsonArray groupJson = Assert.IsType<FormatJson.JsonArray>(Assert.Single(groupsJson.Items));
        Assert.Equal(41, Assert.IsType<FormatJson.JsonInteger>(groupJson.Items[5]).Value);
        object diagnostics = snapshot.ToDiagnosticsObject();
        object[] diagnosticGroup = ((object[][])diagnostics.GetType().GetProperty("groups")!.GetValue(diagnostics)!)[0];
        Assert.Equal(41, diagnosticGroup[5]);
        Assert.NotNull(json["enchantmentsBySeat"]);
        Assert.NotNull(json["seatControls"]);
    }

    [Fact]
    public void SegmentStateSnapshotCapturesUnitControlOrder()
    {
        using ReplayMap map = new();
        Hero later = new(null) { Holder = EngineFixture.Engine, UnitId = 22 };
        Hero earlier = new(null) { Holder = EngineFixture.Engine, UnitId = 11 };
        map.Map.UnitControl.RegisterUnit(later);
        map.Map.UnitControl.RegisterUnit(earlier);

        SegmentStateSnapshot snapshot = SegmentStateSnapshot.Capture(map.Map);
        Assert.Equal([22, 11], snapshot.UnitControlOrder);

        FormatJson.JsonObject json = snapshot.ToJson();
        FormatJson.JsonArray order = Assert.IsType<FormatJson.JsonArray>(json["unitControlOrder"]);
        Assert.Equal(2, order.Items.Count);
        Assert.Equal(22, Assert.IsType<FormatJson.JsonInteger>(order.Items[0]).Value);
        Assert.Equal(11, Assert.IsType<FormatJson.JsonInteger>(order.Items[1]).Value);
        Assert.Null(json["powerSources"]);
        Assert.Null(json["powerSourceOrder"]);
    }

    [Fact]
    public void SegmentStateSnapshotCapturesFogPowerSeatZeroAndMembership()
    {
        using ReplayMap map = new();
        map.InstallField();
        map.Map.MapContainer!.GetMapLevel(0).GetField(0, 0).SetFogCount(3);
        Player independent = map.Map.Players.GetPlayers(0)!;
        Hero hero = new(null!) { Holder = EngineFixture.Engine, UnitId = 126 };
        _ = independent.Heroes.AddChild(hero);
        Hero carried = new(null!) { Holder = EngineFixture.Engine, UnitId = 70 };
        Army army = new(null) { Holder = EngineFixture.Engine };
        _ = army.AddChild(carried);
        _ = independent.Armies.Holder.AddChild(army);
        FortifyAIGroup group = new(map.Map.AIGroupManager!) { Holder = EngineFixture.Engine, GroupId = 8, Player = PlayerId.Independent };
        _ = independent.AIGroups.AddChild(group);

        SegmentStateSnapshot snapshot = SegmentStateSnapshot.Capture(map.Map);
        Assert.Equal([1], snapshot.FogNonZeroByLevel);
        Assert.Equal(independent.MagicControl.PowerSources.GetCount(), snapshot.PowerSourceCountsBySeat[0]);
        Assert.Equal([126], snapshot.HeroesBySeat[0]);
        Assert.Contains(0, collection: snapshot.StructuresBySeat.Keys);
        Assert.Contains(0, collection: snapshot.EnchantmentsBySeat.Keys);
        Assert.Equal([70], snapshot.ArmiesBySeat[0]);
        Assert.Equal([8], snapshot.AIGroupsBySeat[0]);

        FormatJson.JsonObject json = snapshot.ToJson();
        FormatJson.JsonArray fog = Assert.IsType<FormatJson.JsonArray>(json["fogNonZeroByLevel"]);
        Assert.Equal(1, Assert.IsType<FormatJson.JsonInteger>(fog.Items[0]).Value);
        FormatJson.JsonObject heroes = Assert.IsType<FormatJson.JsonObject>(json["heroesBySeat"]);
        FormatJson.JsonArray seatZeroHeroes = Assert.IsType<FormatJson.JsonArray>(heroes["0"]);
        Assert.Equal(126, Assert.IsType<FormatJson.JsonInteger>(seatZeroHeroes.Items[0]).Value);
        object diagnostics = snapshot.ToDiagnosticsObject();
        Assert.Equal([1], (int[])diagnostics.GetType().GetProperty("fogNonZeroByLevel")!.GetValue(diagnostics)!);
        Assert.Equal([70], ((Dictionary<int, int[]>)diagnostics.GetType().GetProperty("armiesBySeat")!.GetValue(diagnostics)!)[0]);
    }

    [Fact]
    public void SegmentStateSnapshotReadsRawTroopCachesAndBudgetInputs()
    {
        using ReplayMap map = new();
        Unit unit = new(null!) { Holder = EngineFixture.Engine, UnitId = 70 };
        unit.OffensiveStrengths[0] = 7;
        unit.DefensiveStrength = 11;
        unit.MoraleValue = 40;
        map.Map.UnitControl!.RegisterUnit(unit);
        Player independent = map.Map.Players.GetPlayers(0)!;
        independent.SetArmyUpkeep(5);
        independent.SetMagicUpkeep(7);
        independent.AIBudget.ProductionGoldUpkeep = 13;

        SegmentStateSnapshot snapshot = SegmentStateSnapshot.Capture(map.Map);

        int[] troopState = Assert.Single(snapshot.TroopStates);
        Assert.Equal([70, 0, 0, 0, 11, 7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 40], troopState);
        Assert.Equal(7, unit.OffensiveStrengths[0]);
        Assert.Equal(11, unit.DefensiveStrength);
        Assert.Equal([0, 12, 13, 0, 4], snapshot.BudgetInputsBySeat[0]);
        Assert.Empty(snapshot.ProductionStatesBySeat[0]);
        Assert.Empty(snapshot.ArmyRelationsBySeat[0]);
        FormatJson.JsonObject json = snapshot.ToJson();
        Assert.NotNull(json["troopStates"]);
        Assert.NotNull(json["budgetInputsBySeat"]);
        object diagnostics = snapshot.ToDiagnosticsObject();
        Assert.Equal(snapshot.BudgetInputsBySeat, (Dictionary<int, int[]>)diagnostics.GetType().GetProperty("budgetInputsBySeat")!.GetValue(diagnostics)!);
    }

    [Fact]
    public void NewDayRefreshesStaleStrengthCaches()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using ReplayMap map = new();
        Troop troop = new(null) { Holder = EngineFixture.Engine, UnitId = 70, UnitStatus = UnitStatuses.Activated };
        troop.OffensiveStrengths[0] = 7;
        troop.DefensiveStrength = 11;
        map.Map.UnitControl.RegisterUnit(troop);
        map.Map.SynchronizeBegin();
        TurnPlayerControl control = new(map.Map);

        control.NewDay();

        Assert.Equal(0, troop.OffensiveStrengths[0]);
        Assert.Equal(100, troop.DefensiveStrength);
    }

    [Fact]
    public void LoadedMapRefreshesStaleStrengthCachesBeforeTheResumeHook()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using ReplayMap map = new();
        Troop troop = new(null) { Holder = EngineFixture.Engine, UnitId = 70, UnitStatus = UnitStatuses.Activated };
        troop.OffensiveStrengths[0] = 7;
        troop.DefensiveStrength = 11;
        map.Map.UnitControl.RegisterUnit(troop);
        int offensiveInHook = -1;
        int defensiveInHook = -1;
        Func<StrategicMap, bool>? previous = EngineFixture.Engine.Hooks.TryResumeLoadedMap;
        EngineFixture.Engine.Hooks.TryResumeLoadedMap = _ =>
        {
            offensiveInHook = troop.OffensiveStrengths[0];
            defensiveInHook = troop.DefensiveStrength;
            return true;
        };
        try
        {
            map.Map.StartLoadedMap();
        }
        finally
        {
            EngineFixture.Engine.Hooks.TryResumeLoadedMap = previous;
        }

        Assert.Equal(0, offensiveInHook);
        Assert.Equal(100, defensiveInHook);
    }

    [Fact]
    public void EmulatingNewDayKeepsStaleStrengthCaches()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        using ReplayMap map = new();
        Troop troop = new(null) { Holder = EngineFixture.Engine, UnitId = 70, UnitStatus = UnitStatuses.Activated };
        troop.OffensiveStrengths[0] = 7;
        troop.DefensiveStrength = 11;
        map.Map.UnitControl.RegisterUnit(troop);
        map.Map.SynchronizeBegin();
        TurnPlayerControl control = new(map.Map);

        control.NewDay();

        Assert.Equal(7, troop.OffensiveStrengths[0]);
        Assert.Equal(11, troop.DefensiveStrength);
    }

    [Fact]
    public void ResumeAfterNewDayRestoresExplicitViewPixelOnInitialDay()
    {
        using ReplayMap resumeMap = new();
        MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = resumeMap.Map };
        MapLevel level = new(container);
        level.CreateMapFieldList(48, 48);
        container.Width = 48;
        container.Height = 48;
        container.LevelCount = 1;
        resumeMap.Map.MapContainer = container;
        IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);

        resumeMap.Map.Day = 1;
        Player independent = resumeMap.Map.Players.GetPlayers(0);
        independent.PlayerType = PlayerType.Independent;
        independent.Status = PlayerStatus.Playing;
        // A saved Player.View at (26, 15) causes ResetSeatedPlayerView to compute pixel Y = 28 (height 31).
        independent.View = new MapCoordinate(X: 26, Y: 15, MapLevel: 0);
        Player playerOne = resumeMap.Map.Players.GetPlayers(1);
        playerOne.PlayerType = PlayerType.Cpu1;
        playerOne.Status = PlayerStatus.Playing;
        resumeMap.Map.Players.Update();
        resumeMap.Map.TurnOrder.Clear();
        resumeMap.Map.TurnOrder.Add(0);
        resumeMap.Map.TurnOrder.Add(1);
        resumeMap.Map.SetupPlayerControl(PlayMode.Turn, connection: PlayerConnectionType.Local);

        HexSpriteMapViewer viewer = new(null)
        {
            HexSpriteMap = resumeMap.Map,
            SceneWidth = 1_600,
            SceneHeight = 937,
        };
        viewer.ChangeScene(-64, 16, mapLevel: 0);
        int expectedHeightHex = resumeMap.Map.ViewHeightHex;
        Assert.Equal(30, expectedHeightHex);

        TurnPlayerControl control = Assert.IsType<TurnPlayerControl>(resumeMap.Map.PlayerControl);
        (bool resumed, string? stall) = control.ResumeAfterNewDay(isInitialDay: true, viewPixel: (-64, 16, 0));

        Assert.True(resumed, userMessage: stall ?? "");
        Assert.Equal(-64, resumeMap.Map.ViewPixelX);
        Assert.Equal(16, resumeMap.Map.ViewPixelY);
        Assert.Equal(30, resumeMap.Map.ViewHeightHex);
    }

    [Fact]
    public void AIPlayerControlCountsExactDefendersSeedSteps()
    {
        int startSeed = 1_148_074_146;
        uint current = unchecked((uint)startSeed);
        for (int i = 0; i < 6; i++)
        {
            current = unchecked((current * 0x0808_8405u) + 1u);
        }

        int afterSixDraws = unchecked((int)current);
        Assert.Equal(0, AIPlayerControl.CountDefendersSeedSteps(startSeed, afterSeed: startSeed));
        Assert.Equal(6, AIPlayerControl.CountDefendersSeedSteps(startSeed, afterSeed: afterSixDraws));
    }

    private static (string EventsText, List<string> TraceLines) RecordLiveAISequence()
    {
        using ReplayMap recorded = new();
        recorded.InstallField();
        recorded.Map.Day = 2;
        recorded.Map.CurrentPlayer = PlayerId.Player1;
        recorded.Map.Players.GetPlayers(PlayerId.Player1).PlayerType = PlayerType.Cpu3;
        EngineFixture.Engine.Random.Seed = 123_456_789;
        recorded.Map.DefendersSeed = 123_456_789;
        using StringWriter events = new() { NewLine = "\n" };
        using StringWriter trace = new() { NewLine = "\n" };
        using (TokenRecorder recorder = new(recorded.Map, events: events, trace: trace))
        {
            using (recorder.HostInput("capture-locations", alwaysMarks: true, outsideStream: true))
            {
                recorded.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 7 });
            }

            recorded.Map.TokenManager.Process();
            using (recorder.HostInput("leader-attack", alwaysMarks: true, outsideStream: false))
            {
                recorded.Add(PlayerId.Player1, tokenEvent: new StructureTokenEvent(null) { Holder = EngineFixture.Engine });
            }

            recorded.Map.TokenManager.Process();
            recorded.Add(PlayerId.Player1, tokenEvent: new NegotiateTokenEvent(null) { Holder = EngineFixture.Engine, Location = new MapCoordinate(X: -1, Y: 0, MapLevel: 0) });
            recorded.Map.TokenManager.Process();
            recorded.Map.Day = 3;
            recorded.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 42 });
            recorded.Map.TokenManager.Process();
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
        replay.Map.Players.GetPlayers(PlayerId.Player1).PlayerType = PlayerType.Cpu3;
        EngineFixture.Engine.Random.Seed = 123_456_789;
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
                replay.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 7 });
            }

            return true;
        }, stallFrames: 10, mode: TokenReplayMode.LiveAI);

        bool aiActed = false;
        for (int i = 0; i < 30 && !injector.IsStalled && !injector.IsExhausted; i++)
        {
            injector.Step();
            // After day-2 host actions finish, the live AI acts on day 2 and advances to day 3.
            if (!aiActed && replay.Map.Day == 2 && replay.Map.TokenManager.PlayerReady(PlayerId.Player1))
            {
                aiActed = true;
                replay.Add(PlayerId.Player1, tokenEvent: new NegotiateTokenEvent(null) { Holder = EngineFixture.Engine, Location = new MapCoordinate(X: -1, Y: 0, MapLevel: 0) });
                replay.Drain();
                replay.Map.Day = 3;
                continue;
            }

            replay.Map.TokenManager.Process();
        }

        replay.Drain();
        injector.VerifyComplete();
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
        EngineFixture.Engine.Random.Seed = 123_456_789;
        recorded.Map.DefendersSeed = 123_456_789;
        using StringWriter events = new() { NewLine = "\n" };
        using StringWriter trace = new() { NewLine = "\n" };
        using (TokenRecorder recorder = new(recorded.Map, events: events, trace: trace))
        {
            using (recorder.HostInput("capture-locations", alwaysMarks: true, outsideStream: true))
            {
                recorded.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 7 });
            }

            recorded.Drain();
            recorded.Add(PlayerId.Player1, tokenEvent: new StructureTokenEvent(null) { Holder = EngineFixture.Engine });
            recorded.Drain();
            recorded.Add(PlayerId.Player1, tokenEvent: new NegotiateTokenEvent(null) { Holder = EngineFixture.Engine, Location = new MapCoordinate(X: -1, Y: 0, MapLevel: 0) });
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
        EngineFixture.Engine.Random.Seed = 123_456_789;
        replay.Map.DefendersSeed = 123_456_789;
        bool previousSuppress = EngineFixture.Engine.Hooks.SuppressAI;
        EngineFixture.Engine.Hooks.SuppressAI = true;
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
                    replay.Add(PlayerId.Player1, tokenEvent: new SyncTokenEvent(null) { Holder = EngineFixture.Engine, SyncValue = 7 });
                }

                return true;
            }, stallFrames: 10);

            for (int i = 0; i < 30 && !injector.IsStalled && !injector.IsExhausted; i++)
            {
                injector.Step();
                replay.Map.TokenManager.Process();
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
            EngineFixture.Engine.Hooks.SuppressAI = previousSuppress;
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

        public override ExecuteResult Execute(TokenExecutor? executor)
        {
            Attempts += 1;
            return ExecuteResult.Retry;
        }
    }

    private sealed class DerivingProbeTokenEvent(Action onExecute) : TokenEvent(null!)
    {
        public override ExecuteResult Execute(TokenExecutor? executor)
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
            Map.TokenManager.Initialize(Map.PlayerCommunicator);
            Map.TokenManager.TokenExecutor.HoldTokenControl = true;
            Map.TokenManager.TokenExecutor.ActivateTokenControl(PlayerId.Player1.Value);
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
            IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);
        }

        internal void Add(PlayerId player, TokenEvent tokenEvent)
        {
            Map.TokenManager.GetTokenControl(player).AddEvent(tokenEvent);
            _ = tokenEvent.Release();
        }

        internal void Drain()
        {
            for (int i = 0; i < 8; i++)
            {
                Map.TokenManager.Process();
            }
        }

        public void Dispose()
        {
            _restore.Dispose();
            Map.Dispose();
        }
    }
}
