using Aow.Game.AI.Groups;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Events;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Microsoft.Extensions.Logging;
using NetworkWorld = Aow.Game.Tests.NetworkTroopHoldTests.NetworkWorld;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 624, docs/specs/deviations.md section 210: an attack of a network game that asks for the kind of the
/// battle stops the computer players and the turn timer. Every way out of the question starts both again, once.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class NetworkCombatRequest624Tests
{
    private const PlayMode Turn = PlayMode.Turn;
    private const PlayMode Simultaneous = PlayMode.Simultaneous;

    [Theory]
    [InlineData(Turn, CombatType.Fast)]
    [InlineData(Turn, CombatType.Tactical)]
    [InlineData(Turn, CombatType.None)]
    [InlineData(Simultaneous, CombatType.Fast)]
    [InlineData(Simultaneous, CombatType.None)]
    public void AnAnswerStartsTheComputerPlayersAndTheTimerAgain(PlayMode playMode, CombatType answer)
    {
        using RequestScene scene = new(playMode);
        scene.Attack();
        scene.AssertWaiting();

        scene.Answer(scene.Requests[0], answer: answer);
        // The battle itself is not the subject. The event before it carries the answer.
        scene.KeepOnlyTheFlowEvent();
        scene.Process();

        scene.AssertGoesOn();
        scene.AssertTheComputerPlayerActs();
    }

    [Theory]
    [InlineData(Turn)]
    [InlineData(Simultaneous)]
    public void AnAnswerThatComesTwiceStartsThemOnce(PlayMode playMode)
    {
        using RequestScene scene = new(playMode);
        scene.Attack();
        scene.Map.AIExecutor.Lock();

        scene.CancelTwice(scene.Requests[0]);
        scene.Process();

        Assert.Equal(1, scene.Map.AIExecutor.LockCount);
        scene.Map.AIExecutor.Unlock();
        scene.AssertGoesOn();
        scene.AssertTheComputerPlayerActs();
    }

    [Theory]
    [InlineData(Turn)]
    [InlineData(Simultaneous)]
    public void AWindowThatFailsToOpenCountsAsCancel(PlayMode playMode)
    {
        using RequestScene scene = new(playMode) { IsWindowFailing = true };
        scene.Attack();
        scene.Process();

        _ = Assert.Single(scene.Requests);
        scene.AssertGoesOn();
        scene.AssertTheComputerPlayerActs();
    }

    // The Cancel of a window that failed cannot be sent. The log names the failure of the window.
    [Fact]
    public void TheFailureOfTheWindowReachesTheLogWhenTheCancelFailsToo()
    {
        using RequestScene scene = new(Turn) { IsWindowFailing = true, IsAnswerFailing = true };
        TokenEventFailureTests.ErrorList errors = new(minimum: LogLevel.Debug);
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(errors));
        using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);

        scene.Attack();

        Assert.Equal("The window does not open.", actual: FailedBattle624Tests.ReportedFailure(errors));
    }

    // The player who decides sits at another PC and leaves the game while the window is open there.
    [Theory]
    [InlineData(Turn, true)]
    [InlineData(Turn, false)]
    [InlineData(Simultaneous, true)]
    [InlineData(Simultaneous, false)]
    public void ThePlayerWhoDecidesLeavesTheGame(PlayMode playMode, bool isAttacker)
    {
        PlayerId deciding = PlayerId.Player2;
        using RequestScene scene = new(playMode, computer: PlayerId.Player1, current: isAttacker ? deciding : PlayerId.Player1);
        scene.Attack(isAttacker ? deciding : PlayerId.Player1);
        Assert.Empty(scene.Requests);
        scene.AssertWaiting();
        Assert.Equal(deciding, scene.Map.TokenManager.TokenExecutor.ActiveTokenControl!.Player);

        TerminatePlayerTokenEvent leave = new(null) { Holder = EngineFixture.Engine, Player = deciding, ExitMode = ExitGameMode.Exit };
        scene.Execute(leave);

        scene.AssertGoesOn();
        if (playMode == Turn)
        {
            Assert.NotEqual(deciding, scene.Map.CurrentPlayer);
            Assert.Equal(scene.Map.CurrentPlayer, scene.Map.TokenManager.TokenExecutor.ActiveTokenControl!.Player);
        }

        scene.AssertTheComputerPlayerActs();
    }

    [Fact]
    public void ATurnThatEndsWithTheQuestionOpenCountsAsCancel()
    {
        using RequestScene scene = new(Turn);
        scene.Attack();

        scene.Execute(new EndTurnTokenEvent(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1, Day = scene.Map.Day });

        Assert.Equal(PlayerId.Player2, scene.Map.CurrentPlayer);
        Assert.Equal(0, scene.Map.AIExecutor.LockCount);
        scene.AssertTheComputerPlayerActs();
        scene.RunUntilTheTurnOf(PlayerId.Player1);
        // The end of the turn dropped the window, so the late answer sends nothing. It gives back no lock of another owner.
        scene.Map.AIExecutor.Lock();
        scene.Answer(scene.Requests[0], answer: CombatType.None);
        Assert.Equal(0, scene.Map.TokenManager.GetTokenControl(PlayerId.Player1).Count);
        scene.Process();
        Assert.Equal(1, scene.Map.AIExecutor.LockCount);
        scene.Map.AIExecutor.Unlock();
        Assert.Equal(PlayerId.Player1, scene.Map.CurrentPlayer);
    }

    // Two attacks that one batch of events holds. The second one drops the orders that still wait, and the answer
    // of the first is one of them when the player always has the same kind of battle.
    [Theory]
    [InlineData(Turn)]
    [InlineData(Simultaneous)]
    public void ASecondAttackBeforeTheFirstAnswerArrived(PlayMode playMode)
    {
        using RequestScene scene = new(playMode);
        scene.World.SetCombatResolveMode(GameSettings.CombatResolveMode.AlwaysFastBattle);
        int left = scene.Map.TurnTimeLeft;
        ArmyCombatMoveTokenEvent first = scene.NewAttack(PlayerId.Player1);
        ArmyCombatMoveTokenEvent second = scene.NewSecondAttack();
        scene.Execute(first);
        scene.Execute(second);
        scene.KeepOnlyTheFlowEvent();
        scene.Process();

        scene.AssertGoesOn();
        Assert.InRange(scene.Map.TurnTimeLeft, low: left - 30_000, high: left);
        scene.AssertTheComputerPlayerActs();
    }

    [Theory]
    [InlineData(Turn)]
    [InlineData(Simultaneous)]
    public void TwoWindowsThatAreAnsweredOneAfterTheOther(PlayMode playMode)
    {
        using RequestScene scene = new(playMode);
        scene.Execute(scene.NewAttack(PlayerId.Player1));
        scene.Execute(scene.NewSecondAttack());
        scene.Answer(scene.Requests[0], answer: CombatType.None);
        scene.Map.UnlockExecuteEventLog();
        scene.Process();
        Assert.Equal(2, scene.Requests.Count);
        foreach (CombatTypeRequestEventLog request in scene.Requests.Skip(1).ToArray())
        {
            scene.Answer(request, answer: CombatType.None);
        }

        scene.Process();
        Assert.Equal(2, scene.Requests.Count);
        scene.AssertGoesOn();
        scene.AssertTheComputerPlayerActs();
    }

    // A save writes the game while the question is open. The timer stands still and loses no time.
    [Fact]
    public void ASaveWithTheQuestionOpenLeavesTheTimerStopped()
    {
        using RequestScene scene = new(Turn);
        scene.Attack();
        int left = scene.Map.TurnTimeLeft;

        scene.Map.DisableTurnTimer();
        scene.Map.EnableTurnTimer();

        Assert.False(scene.Map.TurnTimerEnabled);
        Assert.Equal(left, scene.Map.TurnTimeLeft);
        scene.Answer(scene.Requests[0], answer: CombatType.None);
        scene.Process();
        scene.AssertGoesOn();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATimerThatIsStoppedTwiceLosesNoTime(bool emulatesOriginalBugs)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using RequestScene scene = new(Turn);
        scene.Map.DisableTurnTimer();
        int left = scene.Map.TurnTimeLeft;
        scene.Map.DisableTurnTimer();
        Assert.Equal(!emulatesOriginalBugs, actual: scene.Map.TurnTimeLeft == left);
    }

    // The next map is the one that a load installs. It has its own locks.
    [Fact]
    public void AMapAfterOneWithAnOpenQuestionStartsFree()
    {
        using (RequestScene scene = new(Turn))
        {
            scene.Attack();
            scene.AssertWaiting();
        }

        using RequestScene loaded = new(Turn);
        loaded.AssertGoesOn();
        loaded.AssertTheComputerPlayerActs();
    }

    /// <summary>A network game of the seated Player1 against Player2. One of the two is a computer player.</summary>
    private sealed class RequestScene : IDisposable
    {
        private readonly PlayerId _computer;

        internal NetworkWorld World { get; }

        internal StrategicMap Map => World.Map;

        internal List<CombatTypeRequestEventLog> Requests { get; } = [];

        private readonly List<ExecuteDoneEvent?> _doneEvents = [];

        internal bool IsWindowFailing { get; init; }

        internal bool IsAnswerFailing { get; init; }

        internal RequestScene(PlayMode playMode) : this(playMode, computer: PlayerId.Player2, current: PlayerId.Player1)
        {
        }

        internal RequestScene(PlayMode playMode, PlayerId computer, PlayerId current)
        {
            _computer = computer;
            World = new NetworkWorld(playMode: playMode, seatedPlayer: PlayerId.Player1, currentPlayer: playMode == Turn ? current : null);
            Map.VictoryMode = 2;
            Map.AIGroupManager.RegisterAIGroupClasses(
            [
                AIGroupClass.Of<DefenderAIGroup>(),
                AIGroupClass.Of<AggressorAIGroup>(),
                AIGroupClass.Of<ExpanderAIGroup>(),
                AIGroupClass.Of<ScorcherAIGroup>(),
                AIGroupClass.Of<NormalAIGroup>(),
                AIGroupClass.Of<SkirmishAIGroup>(),
                AIGroupClass.Of<PassiveAIGroup>(),
                AIGroupClass.Of<SuicidalAIGroup>(),
                AIGroupClass.Of<FortifyAIGroup>(),
                AIGroupClass.Of<TransportAIGroup>(),
                AIGroupClass.Of<HuntAIGroup>(),
            ]);
            Map.Players[computer].PlayerType = PlayerType.Cpu3;
            World.Remote.SetConnectionMode(PlayerIdExtensions.ToOriginal(computer), mode: ConnectionMode.Global);
            World.Remote.SetSystemId(PlayerIdExtensions.ToOriginal(computer), systemId: 0);
            Map.Players.Update();
            SetRelation(DiplomaticRelation.War);
            Map.TurnTime = 10;
            Map.ResetTurnTimer();
            Map.EnableTurnTimer();
            Map.ExecutingEventLog += OpenWindow;
            (Army army, _) = World.PlaceArmy(x: 2, y: 2, player: PlayerId.Player1);
            World.Join(army, troop: World.NewWalkingUnit(PlayerId.Player1));
            _ = World.PlaceArmy(x: 3, y: 2, player: PlayerId.Player2);
            _ = World.PlaceArmy(x: 1, y: 3, player: PlayerId.Player1);
            if (playMode == Simultaneous || current == computer)
            {
                _ = Map.AIExecutor.ActivatePlayer(computer);
            }
        }

        private void SetRelation(DiplomaticRelation relation)
        {
            Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: relation);
            Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: relation);
        }

        private void OpenWindow(object? sender, ExecuteEventLogEventArgs e)
        {
            if (e.Info.Log is CombatTypeRequestEventLog request)
            {
                Requests.Add(request);
                _doneEvents.Add(e.Info.Done);
                if (IsAnswerFailing)
                {
                    // A player of another PC takes no order here.
                    World.Remote.SetConnectionMode(PlayerIdExtensions.ToOriginal(PlayerId.Player1), mode: ConnectionMode.Remote);
                }

                if (IsWindowFailing)
                {
                    throw new InvalidOperationException("The window does not open.");
                }
            }
        }

        internal void Attack() => Attack(PlayerId.Player1);

        internal void Attack(PlayerId attacker) => Execute(NewAttack(attacker));

        internal ArmyCombatMoveTokenEvent NewAttack(PlayerId attacker)
            => attacker == PlayerId.Player1 ? NewMove(fromX: 2, fromY: 2, toX: 3, toY: 2) : NewMove(fromX: 3, fromY: 2, toX: 2, toY: 2);

        internal ArmyCombatMoveTokenEvent NewSecondAttack()
        {
            _ = World.PlaceArmy(x: 1, y: 2, player: PlayerId.Player2);
            return NewMove(fromX: 1, fromY: 3, toX: 1, toY: 2);
        }

        private ArmyCombatMoveTokenEvent NewMove(int fromX, int fromY, int toX, int toY)
        {
            MovePath path = [];
            _ = path.AddMapCoordinate(toX, toY, mapLevel: 0);
            _ = path.AddMapCoordinate(fromX, fromY, mapLevel: 0);
            ArmyCombatMoveTokenEvent move = new(null) { Holder = EngineFixture.Engine };
            Assert.True(move.Setup(World.Field(fromX, fromY).GetArmyHexSprite()!, selection: 0xFF, path: path, mode: ArmyMoveModes.None));
            return move;
        }

        internal void Execute(TokenEvent tokenEvent)
        {
            ExecuteResult result = ExecuteResult.Retry;
            for (int step = 0; step < 8 && result == ExecuteResult.Retry; step++)
            {
                result = Map.TokenManager.TokenExecutor.ExecuteTokenEvent(tokenEvent);
            }

            Assert.Equal(ExecuteResult.Done, result);
            _ = tokenEvent.Release();
        }

        internal void Answer(CombatTypeRequestEventLog request, CombatType answer)
        {
            request.Select(answer);
            ExecuteDoneEvent? done = _doneEvents[Requests.IndexOf(request)];
            Assert.NotNull(done);
            done(request);
        }

        /// <summary>
        /// Answers with Cancel two times. The queue of the windows drops the second one, so the test gives both to
        /// the attack itself.
        /// </summary>
        internal void CancelTwice(CombatTypeRequestEventLog request)
        {
            ArmyCombatMoveTokenEvent move = (ArmyCombatMoveTokenEvent)MemberNames.Field(typeof(CombatTypeRequestEventLog), name: "_tokenEvent")!.GetValue(request)!;
            request.Select(CombatType.None);
            move.RequestCombatTypeCallback(request);
            move.RequestCombatTypeCallback(request);
        }

        internal void KeepOnlyTheFlowEvent()
        {
            TokenEventList events = Map.TokenManager.GetTokenControl(PlayerId.Player1).Events;
            for (int i = events.Count - 1; i >= 0; i--)
            {
                if (events[i] is not CombatFlowControlTokenEvent)
                {
                    events.Delete(i);
                }
            }
        }

        internal void Process()
        {
            for (int i = 0; i < 10; i++)
            {
                Map.TokenManager.Process();
            }
        }

        internal void AssertWaiting()
        {
            Assert.Equal(1, Map.AIExecutor.LockCount);
            Assert.False(Map.TurnTimerEnabled);
            Assert.True(Map.TokenManager.TokenExecutor.HoldTokenControl);
        }

        internal void AssertGoesOn()
        {
            Assert.Equal(0, Map.AIExecutor.LockCount);
            Assert.True(Map.TurnTimerEnabled);
            Assert.Equal(Map.PlayMode == Turn, actual: Map.TokenManager.TokenExecutor.HoldTokenControl);
        }

        /// <summary>Runs the game until the computer player has acted: a whole turn, or one cycle of simultaneous turns.</summary>
        internal void AssertTheComputerPlayerActs()
        {
            // The turn of the computer player is about the lock. A new attack asks its own question.
            SetRelation(DiplomaticRelation.Peace);
            int cyclesBefore = Map.AIExecutor.ProcessCycles;
            if (Map.PlayMode == Turn)
            {
                RunUntilTheTurnOf(_computer);
                RunComputerTurn();
            }
            else
            {
                if (!Map.AIExecutor.Status.Contains(AI.AIExecutorStatuses.TokenLocked))
                {
                    Map.AIExecutor.CaptureTokenCycles(1);
                }

                Map.AIExecutor.Process();
            }

            Assert.True(Map.AIExecutor.ProcessCycles > cyclesBefore);
        }

        /// <summary>Humans end their turns at once, computer players act and end theirs.</summary>
        internal void RunUntilTheTurnOf(PlayerId player)
        {
            for (int turn = 0; turn < 4 && Map.CurrentPlayer != player; turn++)
            {
                if (Map.Players.GetPlayers(Map.CurrentPlayer).PlayerType == PlayerType.Human)
                {
                    Execute(new EndTurnTokenEvent(null) { Holder = EngineFixture.Engine, Player = Map.CurrentPlayer, Day = Map.Day });
                }
                else
                {
                    RunComputerTurn();
                }
            }

            Assert.Equal(player, Map.CurrentPlayer);
        }

        private void RunComputerTurn()
        {
            PlayerId? player = Map.CurrentPlayer;
            for (int step = 0; step < 200 && Map.CurrentPlayer == player; step++)
            {
                Map.AIExecutor.Process();
                Map.TokenManager.Process();
            }

            Assert.NotEqual(player, Map.CurrentPlayer);
        }

        public void Dispose()
        {
            Map.ExecutingEventLog -= OpenWindow;
            World.Dispose();
        }
    }
}
