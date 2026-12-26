using System.Text;
using Aow.Game.AI;
using Aow.Game.Audio;
using Aow.Game.Events;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Issue 510. The seat fix and the wrap edges, through the public start, password, token log and executor paths.
[Collection("Engine")]
[EngineState]
public sealed class Issue510PathTests
{
    [Theory]
    [InlineData(false, PlayMode.Turn)]
    [InlineData(true, PlayMode.Turn)]
    [InlineData(false, PlayMode.Simultaneous)]
    [InlineData(true, PlayMode.Simultaneous)]
    public void AnAllCpuSingleComputerStartLeavesTheConstructorSeat(bool emulateOriginalBugs, PlayMode playMode)
    {
        // One computer, every playing player a CPU, so the local human list is empty. The constructor
        // seats player 1. The unchanged start reads past that list and seats the independent player.
        // The simultaneous start then asserts.
        using EmulatedOriginalBugs emulation = new(emulateOriginalBugs);
        using QuietStart quiet = new();
        using SeatScope scope = new(playMode);
        scope.MakeEveryPlayerCpu();
        Assert.Equal(PlayerConnectionType.Local, scope.Map.ConnectionType);
        Assert.Empty(scope.Map.Players.LocalHumanPlayers);
        Assert.Equal(PlayerId.Player1, scope.Map.SeatedPlayer);

        // A real map start runs while the map is synchronized. NewDay records the day on that condition.
        scope.Map.SynchronizeBegin();
        try
        {
            if (playMode == PlayMode.Simultaneous && emulateOriginalBugs)
            {
                AssertionFailedException error = Assert.Throws<AssertionFailedException>(scope.Map.StartNewMap);
                Assert.Contains("PlayerC.PAS", error.Message, comparisonType: StringComparison.Ordinal);
                Assert.Equal(PlayerId.Independent, scope.Map.SeatedPlayer);
                return;
            }

            scope.Map.StartNewMap();
        }
        finally
        {
            scope.Map.SynchronizeEnd();
        }

        PlayerId expected = emulateOriginalBugs ? PlayerId.Independent : PlayerId.Player1;
        Assert.True(scope.Map.SeatedPlayer == expected, userMessage: "An empty local human list on a map start used to seat the independent player.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThePasswordCheckSkipsAnEmptyLocalHumanList(bool emulateOriginalBugs)
    {
        // The independent player holds a password and no local human exists. The unchanged loaded-map
        // start reads that password. The fixed start continues and leaves the constructor seat.
        using EmulatedOriginalBugs emulation = new(emulateOriginalBugs);
        using QuietStart quiet = new();
        using SeatScope scope = new(PlayMode.Simultaneous);
        scope.MakeEveryPlayerCpu();
        scope.PlayerAt(0).Settings = "secret";
        Assert.Empty(scope.Map.Players.LocalHumanPlayers);
        List<EventLog> logs = [];
        scope.Map.ExecutingEventLog += (_, args) => logs.Add(args.Info.Log);

        scope.Map.StartLoadedMap();

        if (emulateOriginalBugs)
        {
            Assert.Null(scope.Map.SeatedPlayer);
            _ = Assert.IsType<PasswordEventLog>(Assert.Single(logs));
        }
        else
        {
            Assert.True(scope.Map.SeatedPlayer == PlayerId.Player1, userMessage: "An empty local human list used to read the independent player's password.");
            _ = Assert.IsType<NewTurnEventLog>(Assert.Single(logs));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheTokenLogNamesPlayerZeroOnlyOnTheLocalPlayerLine(bool emulateOriginalBugs)
    {
        // Player 0 has race -1. Under the switch the local player line names that player and the race
        // line faults into the catch. With the switch off both lines are absent.
        using EmulatedOriginalBugs emulation = new(emulateOriginalBugs);
        using SeatScope scope = new(PlayMode.Turn);
        scope.MakeEveryPlayerCpu();
        Assert.Equal(-1, scope.PlayerAt(0).PlayerRace);
        IFileSystem previous = RtlHost.Files;
        TokenLogFiles files = new(previous);
        try
        {
            RtlHost.Files = files;
            scope.Map.StartTokenEventLogging();
        }
        finally
        {
            RtlHost.Files = previous;
        }

        MemoryStream written = files.Written ?? throw new InvalidOperationException("The token log was not opened.");
        string text = Encoding.ASCII.GetString(written.ToArray());
        Assert.Contains("Map Session:", text, comparisonType: StringComparison.Ordinal);
        if (emulateOriginalBugs)
        {
            Assert.Contains("Local Player: 0", text, comparisonType: StringComparison.Ordinal);
            Assert.DoesNotContain("Local Race:", text, comparisonType: StringComparison.Ordinal);
            Assert.False(scope.Map.TokenEventLogging);
        }
        else
        {
            Assert.DoesNotContain("Local Player:", text, comparisonType: StringComparison.Ordinal);
            Assert.DoesNotContain("Local Race:", text, comparisonType: StringComparison.Ordinal);
            Assert.True(scope.Map.TokenEventLogging, userMessage: "An empty local human list used to log player 0, and the race line then faulted.");
        }
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void OneDrivenPlayerWrapsToItself(bool emulateOriginalBugs, int expectedPlayer)
    {
        // The only driven player steps once. The unchanged port reads past the list and takes player 0.
        using EmulatedOriginalBugs emulation = new(emulateOriginalBugs);
        using DriveScope scope = new();
        Assert.True(scope.Map.AIExecutor.ActivatePlayer(PlayerId.Player1));
        scope.MarkRemote();
        Assert.True(scope.Map.Players.GetPlayers(PlayerId.Player1).GetBusy());

        scope.Cycle();

        Assert.True(PlayerIdExtensions.ToOriginal(scope.Map.AIExecutor.Player) == expectedPlayer, userMessage: "One driven player used to step onto player 0.");
        Assert.True(scope.Map.AIExecutor.Drives(PlayerId.Player1));
        Assert.False(scope.Map.AIExecutor.Drives(PlayerId.Independent));
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void TheCycleAfterPlayerZeroEndsOnTheLastDrivenPlayer(bool emulateOriginalBugs, int expectedPlayer)
    {
        // Players 1 and 2 are driven. With the switch on the first cycle ends on player 0, who is not
        // in the list. The next cycle spends its first step returning to player 1 and ends on player 2.
        // With the switch off both cycles end on player 1.
        using EmulatedOriginalBugs emulation = new(emulateOriginalBugs);
        using DriveScope scope = new();
        Assert.True(scope.Map.AIExecutor.ActivatePlayer(PlayerId.Player1));
        Assert.True(scope.Map.AIExecutor.ActivatePlayer(PlayerId.Player2));
        scope.MarkRemote();
        Assert.True(scope.Map.Players.GetPlayers(PlayerId.Independent).GetBusy());

        scope.Cycle();
        scope.Cycle();

        Assert.True(PlayerIdExtensions.ToOriginal(scope.Map.AIExecutor.Player) == expectedPlayer, userMessage: "The cycle after the past-end read used to end on the last driven player.");
        Assert.True(scope.Map.AIExecutor.Drives(PlayerId.Player1));
        Assert.True(scope.Map.AIExecutor.Drives(PlayerId.Player2));
        Assert.False(scope.Map.AIExecutor.Drives(PlayerId.Independent));
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 0)]
    public void APlayerRemovedDuringTheCycleWrapsInsideTheRemainingList(bool emulateOriginalBugs, int expectedPlayer)
    {
        // Players 1 and 2 are driven. While player 2 runs, player 1 leaves the list. The step from
        // player 2 is past the only remaining entry. The port wraps to player 2. The unchanged port reads player 0.
        using EmulatedOriginalBugs emulation = new(emulateOriginalBugs);
        using DriveScope scope = new();
        Assert.True(scope.Map.AIExecutor.ActivatePlayer(PlayerId.Player1));
        Assert.True(scope.Map.AIExecutor.ActivatePlayer(PlayerId.Player2));
        scope.MarkRemote();
        Action? previous = EngineFixture.Engine.Hooks.BeforeAIPlayerProcess;
        EngineFixture.Engine.Hooks.BeforeAIPlayerProcess = () =>
        {
            if (scope.Map.AIExecutor.Player == PlayerId.Player2)
            {
                scope.Map.AIExecutor.DeactivatePlayer(PlayerId.Player1);
            }
        };
        try
        {
            scope.Cycle();
        }
        finally
        {
            EngineFixture.Engine.Hooks.BeforeAIPlayerProcess = previous;
        }

        Assert.True(PlayerIdExtensions.ToOriginal(scope.Map.AIExecutor.Player) == expectedPlayer, userMessage: "Removing a player during the cycle used to make the next step read player 0.");
        Assert.False(scope.Map.AIExecutor.Drives(PlayerId.Player1));
        Assert.True(scope.Map.AIExecutor.Drives(PlayerId.Player2));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APlayerAddedDuringTheCycleIsTheNextDrivenPlayer(bool emulateOriginalBugs)
    {
        // One driven player. During its step another player is appended and the cycle stops. The step
        // lands on the new player. The code before this change does the same, because the new entry
        // keeps the index inside the list.
        using EmulatedOriginalBugs emulation = new(emulateOriginalBugs);
        using DriveScope scope = new();
        Assert.True(scope.Map.AIExecutor.ActivatePlayer(PlayerId.Player1));
        scope.MarkRemote();
        bool added = false;
        Action? previous = EngineFixture.Engine.Hooks.BeforeAIPlayerProcess;
        EngineFixture.Engine.Hooks.BeforeAIPlayerProcess = () =>
        {
            if (added)
            {
                return;
            }

            added = true;
            Assert.True(scope.Map.AIExecutor.ActivatePlayer(PlayerId.Player2));
            scope.Map.AIExecutor.UseProcessTime(5_000);
        };
        try
        {
            scope.Cycle();
        }
        finally
        {
            EngineFixture.Engine.Hooks.BeforeAIPlayerProcess = previous;
        }

        Assert.Equal(PlayerId.Player2, scope.Map.AIExecutor.Player);
        Assert.True(added);
        Assert.True(scope.Map.AIExecutor.Drives(PlayerId.Player1));
        Assert.True(scope.Map.AIExecutor.Drives(PlayerId.Player2));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnEmptiedDrivenListKeepsTheClearedPlayer(bool emulateOriginalBugs)
    {
        // The only driven player leaves during its own step, so the list is empty at the advance.
        // DeactivatePlayer has already cleared the current player. The unchanged port then reads player 0.
        using EmulatedOriginalBugs emulation = new(emulateOriginalBugs);
        using DriveScope scope = new();
        Assert.True(scope.Map.AIExecutor.ActivatePlayer(PlayerId.Player1));
        scope.MarkRemote();
        Action? previous = EngineFixture.Engine.Hooks.BeforeAIPlayerProcess;
        EngineFixture.Engine.Hooks.BeforeAIPlayerProcess = () => scope.Map.AIExecutor.DeactivatePlayer(PlayerId.Player1);
        try
        {
            scope.Cycle();
        }
        finally
        {
            EngineFixture.Engine.Hooks.BeforeAIPlayerProcess = previous;
        }

        Assert.False(scope.Map.AIExecutor.Status.Contains(AIExecutorStatuses.Enabled));
        Assert.False(scope.Map.AIExecutor.Drives(PlayerId.Player1));
        if (emulateOriginalBugs)
        {
            Assert.Equal(PlayerId.Independent, scope.Map.AIExecutor.Player);
        }
        else
        {
            Assert.True(scope.Map.AIExecutor.Player is null, userMessage: "An emptied driven list used to read player 0.");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APlayerThatRemovesItselfRestartsAtTheFirstDrivenPlayer(bool emulateOriginalBugs)
    {
        // Driven players 1, 2 and 3. Player 2 leaves during its own step, and the executor's current
        // player stays 2. The next step starts again at player 1. The original does the same, and both
        // switch states keep that step.
        using EmulatedOriginalBugs emulation = new(emulateOriginalBugs);
        using DriveScope scope = new(playerCount: 3);
        Assert.True(scope.Map.AIExecutor.ActivatePlayer(PlayerId.Player1));
        Assert.True(scope.Map.AIExecutor.ActivatePlayer(PlayerId.Player2));
        Assert.True(scope.Map.AIExecutor.ActivatePlayer(PlayerId.Player3));
        scope.MarkRemote();
        Action? previous = EngineFixture.Engine.Hooks.BeforeAIPlayerProcess;
        EngineFixture.Engine.Hooks.BeforeAIPlayerProcess = () =>
        {
            if (scope.Map.AIExecutor.Player == PlayerId.Player2)
            {
                scope.Map.AIExecutor.DeactivatePlayer(PlayerId.Player2);
            }
        };
        try
        {
            scope.Cycle();
        }
        finally
        {
            EngineFixture.Engine.Hooks.BeforeAIPlayerProcess = previous;
        }

        Assert.Equal(PlayerId.Player1, scope.Map.AIExecutor.Player);
        Assert.True(scope.Map.AIExecutor.Drives(PlayerId.Player1));
        Assert.False(scope.Map.AIExecutor.Drives(PlayerId.Player2));
        Assert.True(scope.Map.AIExecutor.Drives(PlayerId.Player3));
    }

    private sealed class QuietStart : IDisposable
    {
        private readonly bool _previousAutoSave = EngineFixture.Engine.Registry.GetAutoSave();
        private readonly SoundSystem? _previousSound = AudioHost.SoundSystem;

        private readonly ConstructionUndo _undo = new();

        public QuietStart()
        {
            try
            {
                AudioHost.SoundSystem = null;
                _undo.Keep(() => AudioHost.SoundSystem = _previousSound);
                EngineFixture.Engine.Registry.SetAutoSave(false);
                _undo.Keep(() => EngineFixture.Engine.Registry.SetAutoSave(_previousAutoSave));
            }
            catch
            {
                _undo.Dispose();
                throw;
            }
        }

        public void Dispose() => _undo.Dispose();
    }

    private sealed class SeatScope : IDisposable
    {
        private readonly IDisposable _restore;
        private readonly LocalPlayerCommunicationControl _communication;
        private readonly ConstructionUndo _undo = new();

        public SeatScope(PlayMode playMode)
        {
            try
            {
                Map = new StrategicMap(null, holder: EngineFixture.Engine);
                _restore = EngineFixture.UseMap(Map);
                _undo.Keep(() => _restore.Dispose());
                Map.MapContainer = new MapContainer(null) { Holder = EngineFixture.Engine };
                _communication = new LocalPlayerCommunicationControl(EngineFixture.Engine);
                _communication.Setup(Map.Players.Count);
                for (int i = 0; i < Map.Players.Count; i++)
                {
                    _communication.SetConnectionMode(mode: ConnectionMode.Global, index: PlayerId.FromInt32(i));
                }

                _ = Map.PlayerCommunicator.ActivatePlayerCommunicationControl(_communication);
                _undo.Keep(() => _communication.Release());
                Map.TokenManager.Initialize(Map.PlayerCommunicator);
                Map.SetupPlayerControl(playMode, connection: PlayerConnectionType.Local);
            }
            catch
            {
                _undo.Dispose();
                throw;
            }
        }

        public StrategicMap Map { get; }

        public Player PlayerAt(int index) => Map.Players.GetPlayers(index) ?? throw new InvalidOperationException("The player is missing.");

        public void MakeEveryPlayerCpu()
        {
            for (int i = 1; i < Map.Players.Count; i++)
            {
                Player player = PlayerAt(i);
                player.PlayerType = PlayerType.Cpu1;
                player.Status = PlayerStatus.Playing;
            }

            Map.Players.Update();
        }

        public void Dispose()
        {
            _undo.Dispose();
            Map.Dispose();
        }
    }

    private sealed class DriveScope : IDisposable
    {
        private readonly IDisposable _restore;
        private readonly LocalPlayerCommunicationControl _communication;
        private readonly ConstructionUndo _undo = new();

        public DriveScope(byte playerCount = 2)
        {
            try
            {
                Map = new StrategicMap(null, holder: EngineFixture.Engine);
                _restore = EngineFixture.UseMap(Map);
                _undo.Keep(() => _restore.Dispose());
                if (playerCount != 2)
                {
                    Map.Players.SetNumberOfPlayers(playerCount);
                }

                _communication = new LocalPlayerCommunicationControl(EngineFixture.Engine);
                _communication.Setup(Map.Players.Count);
                for (int i = 0; i < Map.Players.Count; i++)
                {
                    _communication.SetConnectionMode(mode: ConnectionMode.Global, index: PlayerId.FromInt32(i));
                }

                _ = Map.PlayerCommunicator.ActivatePlayerCommunicationControl(_communication);
                Map.TokenManager.Initialize(Map.PlayerCommunicator);
                Map.SetupPlayerControl(PlayMode.Simultaneous, connection: PlayerConnectionType.Local);
            }
            catch
            {
                _undo.Dispose();
                throw;
            }
        }

        public StrategicMap Map { get; }

        public void MarkRemote()
        {
            for (int i = 0; i < Map.Players.Count; i++)
            {
                _communication.SetConnectionMode(mode: ConnectionMode.Remote, index: PlayerId.FromInt32(i));
            }

            _communication.Release();
        }

        public void Cycle()
        {
            Map.AIExecutor.CaptureTokenCycles(5);
            Map.AIExecutor.Process();
        }

        public void Dispose()
        {
            _undo.Dispose();
            Map.Dispose();
        }
    }

    // Forwards every file member. A member left on the interface default answers the host
    // instead of the recording store, and DelegatingWrapperImplementsEveryFileMember rejects that.
    private sealed class TokenLogFiles(IFileSystem inner) : DelegatingFileSystem(inner)
    {
        public MemoryStream? Written { get; private set; }

        public override Stream Open(string path, FileOpenMode mode)
        {
            if (path.Contains("SYNC_LOG", comparisonType: StringComparison.Ordinal))
            {
                Written = new MemoryStream();
                return Written;
            }

            return base.Open(path, mode: mode);
        }
    }
}
