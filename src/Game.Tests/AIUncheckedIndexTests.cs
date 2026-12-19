using Aow.Game.AI;
using Aow.Game.AI.Groups;
using Aow.Game.Commands;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using Microsoft.Extensions.Logging;

namespace Aow.Game.Tests;

// Issue 516. Each case fails on the unchanged port for the reason named in the method.
[Collection("Engine")]
[EngineState]
public sealed class AIUncheckedIndexTests
{
    [Fact]
    public void ALevelZeroCityReturnsFalseAndStartsNoUpgrade()
    {
        // GetProduceUnitLevelMax is 0 when no production is researched. The 1-based count array
        // then reads the integer in front of it. The upgrade comparison fails, so the result is false.
        using StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable restore = EngineFixture.UseMap(map);
        Player player = map.Players[PlayerId.Player1];
        player.PlayerType = PlayerType.Cpu1;
        using Resource resource = new(null!) { Holder = EngineFixture.Engine };
        resource.TerrainList.SetTerrain(0, value: 1);
        resource.TerrainList.SetTerrain(1, value: 1);
        resource.ActivateMessage();
        using City city = new(null!, holder: EngineFixture.Engine);
        city.SetResource(resource);
        city.Player = player.PlayerIndex;
        _ = player.Structures.AddChild(city);
        using CityAIPlayerAction action = new(null!)
        {
            Holder = EngineFixture.Engine,
            Control = player.AIControl,
        };
        using AICityUpgradeBudget upgradeBudget = new(null!)
        {
            Holder = EngineFixture.Engine,
            Owner = player.AIBudget.Budgets,
            RequiredGold = 250,
            Gold = 250,
        };

        Assert.Equal(2, city.Size);
        Assert.Equal(1, city.UpgradeLevel);
        Assert.Equal(0, city.Production.GetProduceUnitLevelMax());
        Assert.False(action.ValidUpgradeCity(city));
        Assert.False(action.Process());
        Assert.Equal(0, city.Production.Queue.Count);
        Assert.Equal(CityAction.None, city.ActiveAction);
    }

    [Fact]
    public void AThrowingActionLogsTheExceptionAndEndsTheTurn()
    {
        // A Main-phase throw is a false return. The action leaves the list, a later action still runs,
        // and EndTurn ends the turn. The same instance does not log a second error on the next cycle.
        using TurnHarness harness = new();
        ThrowingAIPlayerAction throwing = harness.Add(new ThrowingAIPlayerAction());
        RecordingAIPlayerAction later = harness.Add(new RecordingAIPlayerAction());
        RecordingEndTurn endTurnAction = harness.Add(new RecordingEndTurn());

        harness.Map.AIExecutor.Process();
        int errorsAfterFirst = harness.Errors.Count;
        int dialogsAfterFirst = harness.Dialogs;
        harness.Map.AIExecutor.Process();

        Assert.Equal(1, errorsAfterFirst);
        Assert.Equal(errorsAfterFirst, harness.Errors.Count);
        Assert.Equal(1, dialogsAfterFirst);
        Assert.Equal(dialogsAfterFirst, harness.Dialogs);
        harness.AssertOneEndTurnToken();
        Assert.Equal(-1, harness.Actions.IndexOf(throwing));
        Assert.Equal(1, throwing.Deactivations);
        Assert.Equal(1, later.Runs);
        Assert.Equal(1, endTurnAction.Runs);
        LogLine errorLine = Assert.Single(harness.Errors);
        InvalidOperationException error = Assert.IsType<InvalidOperationException>(errorLine.Error);
        Assert.Contains("ThrowingAIPlayerAction.Process", error.ToString(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void AThrowingEndTurnActionAloneEndsTheTurnThroughTheFallback()
    {
        // The dropped action was the end turn action, so no later action ends the turn. The fallback
        // queues the one end turn token. The unchanged port catches in the executor and queues none.
        using TurnHarness harness = new();
        ThrowingEndTurn throwing = harness.Add(new ThrowingEndTurn());

        harness.Map.AIExecutor.Process();

        harness.AssertOneEndTurnToken();
        Assert.Equal(-1, harness.Actions.IndexOf(throwing));
        _ = Assert.IsType<InvalidOperationException>(Assert.Single(harness.Errors).Error);
        Assert.Equal(1, harness.Dialogs);
    }

    [Fact]
    public void AThrowingActionAloneEndsTheTurnThroughTheFallback()
    {
        // The list is empty after the drop, so no later action ends the turn. The fallback queues the
        // one end turn token. The unchanged port catches in the executor and queues none.
        using TurnHarness harness = new();
        ThrowingAIPlayerAction throwing = harness.Add(new ThrowingAIPlayerAction());

        harness.Map.AIExecutor.Process();

        harness.AssertOneEndTurnToken();
        Assert.Equal(-1, harness.Actions.IndexOf(throwing));
        Assert.Equal(1, throwing.Deactivations);
        _ = Assert.IsType<InvalidOperationException>(Assert.Single(harness.Errors).Error);
        Assert.Equal(1, harness.Dialogs);
    }

    [Fact]
    public void ALoopActionThrowLogsOnceAndStaysInTheList()
    {
        // A Loop-phase throw is deactivated and left in the list. The next cycle of the same instance
        // logs at debug level and shows no second dialog, and the turn is not ended for it. This is
        // the pin of the once-per-instance report.
        using TurnHarness harness = new();
        harness.Control.SetupProcessPhase(AIPlayerProcessPhase.Loop);
        harness.Actions.Clear();
        ThrowingAIPlayerAction throwing = harness.Add(new ThrowingAIPlayerAction());

        harness.Map.AIExecutor.Process();
        harness.Map.AIExecutor.Process();

        Assert.Equal(0, harness.Tokens.GetCount());
        Assert.Equal(0, harness.Actions.IndexOf(throwing));
        Assert.Equal(2, throwing.Deactivations);
        _ = Assert.IsType<InvalidOperationException>(Assert.Single(harness.Errors).Error);
        LogLine debugLine = Assert.Single(harness.Lines, static line => line.Level == LogLevel.Debug && line.Error is InvalidOperationException);
        _ = Assert.IsType<InvalidOperationException>(debugLine.Error);
        Assert.Equal(1, harness.Dialogs);
    }

    [Fact]
    public void ALaterLoopActionRunsAfterAThrowingOne()
    {
        // A Loop-phase throw is a false return, so the loop goes on to the next action in the same
        // cycle. The unchanged port leaves the cycle at the throw, and the later action does not run.
        using TurnHarness harness = new();
        harness.Control.SetupProcessPhase(AIPlayerProcessPhase.Loop);
        harness.Actions.Clear();
        ThrowingAIPlayerAction throwing = harness.Add(new ThrowingAIPlayerAction());
        RecordingAIPlayerAction later = harness.Add(new RecordingAIPlayerAction());

        harness.Map.AIExecutor.Process();

        Assert.Equal(1, later.Runs);
        Assert.Equal(1, later.Deactivations);
        Assert.Equal(0, harness.Actions.IndexOf(throwing));
        Assert.Equal(1, throwing.Deactivations);
        Assert.Equal(0, harness.Tokens.GetCount());
        _ = Assert.IsType<InvalidOperationException>(Assert.Single(harness.Errors).Error);
        Assert.Equal(1, harness.Dialogs);
    }

    [Fact]
    public void AnActionWhoseActivateThrowsIsDroppedAndTheCycleCleansUp()
    {
        // A throw in Activate is a false return. The action leaves the list, the later actions run, and
        // EndTurn ends the turn. The executor ends its synchronize step and clears Executing. Before the
        // fix the throw left the cycle with all three undone.
        using TurnHarness harness = new();
        ActivateThrowingAIPlayerAction throwing = harness.Add(new ActivateThrowingAIPlayerAction());
        RecordingAIPlayerAction later = harness.Add(new RecordingAIPlayerAction());
        RecordingEndTurn endTurnAction = harness.Add(new RecordingEndTurn());
        Assert.False(harness.Map.Synchronized);

        harness.Map.AIExecutor.Process();

        harness.AssertCleanedUp();
        Assert.Equal(-1, harness.Actions.IndexOf(throwing));
        Assert.Equal(0, throwing.Runs);
        Assert.Equal(1, later.Runs);
        Assert.Equal(1, endTurnAction.Runs);
        harness.AssertOneEndTurnToken();
        LogLine errorLine = Assert.Single(harness.Errors);
        _ = Assert.IsType<InvalidOperationException>(errorLine.Error);
        Assert.Contains("ActivateThrowingAIPlayerAction.Activate", errorLine.Text, comparisonType: StringComparison.Ordinal);
        Assert.Equal(1, harness.Dialogs);
    }

    [Fact]
    public void AnActionWhoseDeactivateThrowsIsDroppedAndTheCycleCleansUp()
    {
        // A throw in Deactivate still clears the current action, and the action still leaves the list.
        // The later actions run, EndTurn ends the turn, and the executor cleans up. Before the fix the
        // throw left the cycle with the action current and in the list.
        using TurnHarness harness = new();
        DeactivateThrowingAIPlayerAction throwing = harness.Add(new DeactivateThrowingAIPlayerAction());
        RecordingAIPlayerAction later = harness.Add(new RecordingAIPlayerAction());
        RecordingEndTurn endTurnAction = harness.Add(new RecordingEndTurn());
        Assert.False(harness.Map.Synchronized);

        harness.Map.AIExecutor.Process();

        harness.AssertCleanedUp();
        Assert.Equal(-1, harness.Actions.IndexOf(throwing));
        Assert.Equal(1, throwing.Runs);
        Assert.Equal(1, later.Runs);
        Assert.Equal(1, endTurnAction.Runs);
        harness.AssertOneEndTurnToken();
        LogLine errorLine = Assert.Single(harness.Errors);
        _ = Assert.IsType<InvalidOperationException>(errorLine.Error);
        Assert.Contains("DeactivateThrowingAIPlayerAction.Deactivate", errorLine.Text, comparisonType: StringComparison.Ordinal);
        Assert.Equal(1, harness.Dialogs);
    }

    [Fact]
    public void AFaultingDialogStaysInTheCycle()
    {
        // The AI ERROR dialog throws. The fault is logged at error level with both exceptions, and the
        // cycle goes on to the end of the turn. Before the fix the dialog fault left the cycle.
        using TurnHarness harness = new(dialog: static _ => throw new NotSupportedException("No dialog."));
        ThrowingAIPlayerAction throwing = harness.Add(new ThrowingAIPlayerAction());
        RecordingEndTurn endTurnAction = harness.Add(new RecordingEndTurn());

        harness.Map.AIExecutor.Process();

        harness.AssertCleanedUp();
        Assert.Equal(-1, harness.Actions.IndexOf(throwing));
        Assert.Equal(1, endTurnAction.Runs);
        harness.AssertOneEndTurnToken();
        Assert.Equal(2, harness.Errors.Count);
        _ = Assert.IsType<InvalidOperationException>(harness.Errors[0].Error);
        AggregateException fault = Assert.IsType<AggregateException>(harness.Errors[1].Error);
        Assert.Collection(
            fault.InnerExceptions,
            static inner => Assert.IsType<InvalidOperationException>(inner),
            static inner => Assert.IsType<NotSupportedException>(inner));
    }

    [Fact]
    public void AMainActionWhoseDisposeThrowsAloneEndsTheTurnThroughTheFallback()
    {
        // The action returns false and its Dispose throws before the base Dispose. The action still
        // leaves the list, and the list is empty, so the fallback queues the one end turn token. The
        // executor ends its synchronize step and clears Executing.
        using TurnHarness harness = new();
        DisposeThrowingAIPlayerAction throwing = harness.Add(new DisposeThrowingAIPlayerAction());
        Assert.False(harness.Map.Synchronized);

        harness.Map.AIExecutor.Process();

        harness.AssertCleanedUp();
        Assert.Equal(1, throwing.Runs);
        Assert.Equal(-1, harness.Actions.IndexOf(throwing));
        Assert.Null(throwing.Owner);
        harness.AssertOneEndTurnToken();
        LogLine errorLine = Assert.Single(harness.Errors);
        _ = Assert.IsType<InvalidOperationException>(errorLine.Error);
        Assert.Contains("DisposeThrowingAIPlayerAction.Dispose", errorLine.Text, comparisonType: StringComparison.Ordinal);
        Assert.Equal(1, harness.Dialogs);
    }

    [Fact]
    public void ALoopActionWhoseActivateThrowsStaysAndALaterActionRuns()
    {
        // A Loop-phase throw in Activate is a false return. The action stays in the list, inactive, and
        // the next Loop action runs in the same cycle. No end turn token is queued.
        using TurnHarness harness = new();
        harness.Control.SetupProcessPhase(AIPlayerProcessPhase.Loop);
        harness.Actions.Clear();
        ActivateThrowingAIPlayerAction throwing = harness.Add(new ActivateThrowingAIPlayerAction());
        RecordingAIPlayerAction later = harness.Add(new RecordingAIPlayerAction());

        harness.Map.AIExecutor.Process();

        Assert.Equal(0, throwing.Runs);
        Assert.Equal(0, harness.Actions.IndexOf(throwing));
        Assert.Equal(1, later.Runs);
        Assert.Equal(1, later.Deactivations);
        Assert.Equal(0, harness.Tokens.GetCount());
        LogLine errorLine = Assert.Single(harness.Errors);
        _ = Assert.IsType<InvalidOperationException>(errorLine.Error);
        Assert.Contains("ActivateThrowingAIPlayerAction.Activate", errorLine.Text, comparisonType: StringComparison.Ordinal);
        Assert.Equal(1, harness.Dialogs);
    }

    [Fact]
    public void ALoopActionWhoseDeactivateThrowsStaysAndALaterActionRuns()
    {
        // A Loop-phase throw in Deactivate still clears the current action. The action stays in the
        // list, and the next Loop action runs in the same cycle. No end turn token is queued.
        using TurnHarness harness = new();
        harness.Control.SetupProcessPhase(AIPlayerProcessPhase.Loop);
        harness.Actions.Clear();
        DeactivateThrowingAIPlayerAction throwing = harness.Add(new DeactivateThrowingAIPlayerAction());
        RecordingAIPlayerAction later = harness.Add(new RecordingAIPlayerAction());

        harness.Map.AIExecutor.Process();

        Assert.Equal(1, throwing.Runs);
        Assert.Equal(0, harness.Actions.IndexOf(throwing));
        Assert.Equal(1, later.Runs);
        Assert.Equal(1, later.Deactivations);
        Assert.Equal(0, harness.Tokens.GetCount());
        LogLine errorLine = Assert.Single(harness.Errors);
        _ = Assert.IsType<InvalidOperationException>(errorLine.Error);
        Assert.Contains("DeactivateThrowingAIPlayerAction.Deactivate", errorLine.Text, comparisonType: StringComparison.Ordinal);
        Assert.Equal(1, harness.Dialogs);
    }

    [Fact]
    public void AnEmptyAdjacentListInvalidatesTheMoveExecutor()
    {
        // No unit is Ready, so state 0 leaves an empty adjacent list and state 1 asks for the slowest army.
        // Delphi raises on that index and the executor catch sets Invalidated.
        using StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable restore = EngineFixture.UseMap(map);
        using AIMoveExecutor executor = new(null) { Holder = EngineFixture.Engine };
        executor.Status = AIMoveExecutorStatus.Busy;
        executor.Mode = AIMoveExecutorModes.Adjacent;
        executor.ActivateMoveExecutorControl(() => new AdjacentMoveExecutorControl(null) { Holder = EngineFixture.Engine });
        Assert.NotNull(map.AIExecutor);
        Assert.True(map.AIExecutor.ProcessTimeLeft > 0);

        Assert.False(executor.Process());

        Assert.Equal(AIMoveExecutorStatus.Invalidated, executor.Status);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void TheSimultaneousLoopWrapsToTheFirstDrivenPlayer(bool emulateOriginalBugs, int expectedPlayer)
    {
        // Both driven players are busy, so each cycle advances once. The second advance is the step
        // after the last driven player. The unchanged port reads past the end and takes player 0.
        using EmulatedOriginalBugs emulation = new(emulateOriginalBugs);
        using StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable restore = EngineFixture.UseMap(map);
        LocalPlayerCommunicationControl communication = new(EngineFixture.Engine);
        communication.Setup(map.Players.Count);
        for (int i = 0; i < map.Players.Count; i++)
        {
            communication.SetConnectionMode(mode: ConnectionMode.Global, index: PlayerId.FromInt32(i));
        }

        _ = map.PlayerCommunicator.ActivatePlayerCommunicationControl(communication);
        map.TokenManager!.Initialize(map.PlayerCommunicator);
        map.SetupPlayerControl(PlayMode.Simultaneous, connection: PlayerConnectionType.Local);
        Assert.True(map.AIExecutor.ActivatePlayer(PlayerId.Player1));
        Assert.True(map.AIExecutor.ActivatePlayer(PlayerId.Player2));
        Assert.Equal(PlayerId.Player1, map.AIExecutor.Player);
        communication.SetConnectionMode(mode: ConnectionMode.Remote, index: PlayerId.Player1);
        communication.SetConnectionMode(mode: ConnectionMode.Remote, index: PlayerId.Player2);
        communication.Release();
        Assert.True(map.Players.GetPlayers(PlayerId.Player1)!.GetBusy());
        Assert.True(map.Players.GetPlayers(PlayerId.Player2)!.GetBusy());
        map.AIExecutor.CaptureTokenCycles(5);

        map.AIExecutor.Process();

        Assert.Equal(expectedPlayer, PlayerIdExtensions.ToOriginal(map.AIExecutor.Player));
        Assert.True(map.AIExecutor.Drives(PlayerId.Player1));
        Assert.True(map.AIExecutor.Drives(PlayerId.Player2));
        Assert.False(map.AIExecutor.Drives(PlayerId.Independent));
    }

    // A Main-phase player in turn play, with an empty action list, the log and the dialog recorded.
    private sealed class TurnHarness : IDisposable
    {
        private readonly IDisposable _restore;
        private readonly Action<string> _previousMessage;
        private readonly ILoggerFactory _factory;
        private readonly IDisposable _loggerScope;
        private readonly List<string> _shown = [];
        private readonly ConstructionUndo _undo = new();

        public TurnHarness(Action<string>? dialog = null)
        {
            try
            {
                Map = new StrategicMap(null, holder: EngineFixture.Engine);
                _restore = EngineFixture.UseMap(Map);
                _undo.Keep(() => _restore.Dispose());
                LocalPlayerCommunicationControl communication = new(EngineFixture.Engine);
                communication.Setup(Map.Players.Count);
                for (int i = 0; i < Map.Players.Count; i++)
                {
                    communication.SetConnectionMode(mode: ConnectionMode.Global, index: PlayerId.FromInt32(i));
                }

                _ = Map.PlayerCommunicator.ActivatePlayerCommunicationControl(communication);
                communication.Release();
                Map.TokenManager!.Initialize(Map.PlayerCommunicator);
                Map.SetupPlayerControl(PlayMode.Turn, connection: PlayerConnectionType.Local);
                Map.CurrentPlayer = PlayerId.Player1;
                Assert.True(Map.AIExecutor.ActivatePlayer(PlayerId.Player1));
                Control = Map.Players[PlayerId.Player1].AIControl;
                Control.Actions!.Clear();
                _undo.Keep(() => Map.AIExecutor.DeactivatePlayer(PlayerId.Player1));
                _previousMessage = LegacyApplication.MessageHandler;
                LegacyApplication.MessageHandler = message =>
                {
                    _shown.Add(message);
                    dialog?.Invoke(message);
                };
                _undo.Keep(() => LegacyApplication.MessageHandler = _previousMessage);
                _factory = LoggerFactory.Create(builder =>
                {
                    _ = builder.SetMinimumLevel(LogLevel.Debug);
                    _ = builder.AddProvider(new RecordedLog(Lines));
                });
                _loggerScope = RtlHost.IsolateLoggerFactory(_factory);
                _undo.Keep(() =>
                {
                    _loggerScope.Dispose();
                    _factory.Dispose();
                });
            }
            catch
            {
                _undo.Dispose();
                throw;
            }
        }

        public StrategicMap Map { get; }

        public AIPlayerControl Control { get; }

        public AIPlayerActionList Actions => Control.Actions!;

        public List<LogLine> Lines { get; } = [];

        public List<LogLine> Errors => [.. Lines.Where(static line => line.Level == LogLevel.Error)];

        public int Dialogs => _shown.Count(static message => message == "AI ERROR");

        public TokenControl Tokens => Map.TokenManager!.GetTokenControl(PlayerId.Player1)!;

        public T Add<T>(T action) where T : AIPlayerAction
        {
            action.Holder = EngineFixture.Engine;
            action.Control = Control;
            action.Owner = Actions;
            return action;
        }

        public void AssertOneEndTurnToken()
        {
            Assert.Equal(1, Tokens.GetCount());
            EndTurnTokenEvent endTurn = Assert.IsType<EndTurnTokenEvent>(Tokens[0]);
            Assert.Equal(PlayerId.Player1, endTurn.Player);
            Assert.Equal(EndTurnTokenEventMode.EndTurn, endTurn.Mode);
        }

        public void AssertCleanedUp()
        {
            Assert.False(Map.AIExecutor.Status.Contains(AIExecutorStatuses.Executing));
            Assert.False(Map.Synchronized);
        }

        public void Dispose()
        {
            _undo.Dispose();
            Map.Dispose();
        }
    }

    private sealed class ThrowingAIPlayerAction() : AIPlayerAction(null)
    {
        public int Deactivations { get; private set; }

        public override bool Process() => throw new InvalidOperationException("AI action failed.");

        public override void Deactivate()
        {
            Deactivations += 1;
            base.Deactivate();
        }
    }

    private sealed class ActivateThrowingAIPlayerAction() : AIPlayerAction(null)
    {
        public int Runs { get; private set; }

        public override bool Activate() => throw new InvalidOperationException("AI action failed to activate.");

        public override bool Process()
        {
            Runs += 1;
            return false;
        }
    }

    private sealed class DeactivateThrowingAIPlayerAction() : AIPlayerAction(null)
    {
        public int Runs { get; private set; }

        public override bool Process()
        {
            Runs += 1;
            return false;
        }

        public override void Deactivate() => throw new InvalidOperationException("AI action failed to deactivate.");
    }

    private sealed class DisposeThrowingAIPlayerAction() : AIPlayerAction(null)
    {
        public int Runs { get; private set; }

        public override bool Process()
        {
            Runs += 1;
            return false;
        }

        // Throws before the base Dispose, so the list still owns the action when the throw leaves.
        public override void Dispose() => throw new InvalidOperationException("AI action failed to dispose.");
    }

    private sealed class RecordingAIPlayerAction() : AIPlayerAction(null)
    {
        public int Runs { get; private set; }

        public int Deactivations { get; private set; }

        public override bool Process()
        {
            Runs += 1;
            return false;
        }

        public override void Deactivate()
        {
            Deactivations += 1;
            base.Deactivate();
        }
    }

    private sealed class RecordingEndTurn() : EndTurnAIPlayerAction(null)
    {
        public int Runs { get; private set; }

        public override bool Process()
        {
            Runs += 1;
            return base.Process();
        }
    }

    private sealed class ThrowingEndTurn() : EndTurnAIPlayerAction(null)
    {
        public override bool Process() => throw new InvalidOperationException("End turn action failed.");
    }

    private sealed record LogLine(LogLevel Level, string Text, Exception? Error);

    private sealed class RecordedLog(List<LogLine> lines) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new Logger(lines);

        public void Dispose()
        {
        }

        private sealed class Logger(List<LogLine> lines) : ILogger
        {
            public IDisposable BeginScope<TState>(TState state)
                where TState : notnull
                => Empty.Instance;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                => lines.Add(new LogLine(logLevel, Text: formatter(state, arg2: exception), Error: exception));

            private sealed class Empty : IDisposable
            {
                public static Empty Instance { get; } = new();

                public void Dispose()
                {
                }
            }
        }
    }
}
