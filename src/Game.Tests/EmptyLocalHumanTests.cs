using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Issue 510. An empty local human list used to seat the independent player.
[Collection("Engine")]
[EngineState]
public sealed class EmptyLocalHumanTests
{
    [Theory]
    [InlineData(false, PlayMode.Turn)]
    [InlineData(true, PlayMode.Turn)]
    [InlineData(false, PlayMode.Simultaneous)]
    [InlineData(true, PlayMode.Simultaneous)]
    public void AnEmptyLocalHumanListLeavesTheSeat(bool emulateOriginalBugs, PlayMode playMode)
    {
        // The unchanged port reads past the end and seats player 0. Under the switch that read stays.
        using EmulatedOriginalBugs emulation = new(emulateOriginalBugs);
        using MapScope scope = new(playMode);
        scope.MakeEveryPlayerCpu();
        scope.Map.SeatedPlayer = PlayerId.Player1;

        scope.Control.SeatFirstLocalHuman();

        PlayerId? expected = emulateOriginalBugs ? PlayerId.Independent : PlayerId.Player1;
        Assert.Equal(expected, scope.Map.SeatedPlayer);
        Assert.Equal(emulateOriginalBugs ? PlayerId.Independent : null, scope.Map.Players.FirstLocalHuman());
    }

    [Theory]
    [InlineData(PlayMode.Turn)]
    [InlineData(PlayMode.Simultaneous)]
    public void ALocalHumanIsSeated(PlayMode playMode)
    {
        using MapScope scope = new(playMode);
        scope.MakeEveryPlayerCpu();
        Player human = scope.Player(2);
        human.PlayerType = PlayerType.Human;
        human.Status = PlayerStatus.Playing;
        scope.Communication.SetConnectionMode(mode: ConnectionMode.Local, index: PlayerId.Player2);
        scope.Map.Players.Update();
        Assert.Equal((byte)2, Assert.Single(scope.Map.Players.LocalHumanPlayers));

        scope.Control.SeatFirstLocalHuman();

        Assert.Equal(PlayerId.Player2, scope.Map.SeatedPlayer);
        Assert.Equal(PlayerId.Player2, scope.Map.Players.FirstLocalHuman());
        if (scope.Control is SimultaneousPlayerControl simultaneous)
        {
            simultaneous.AssertSeatedLocalHuman();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheSimultaneousAssertRunsOnlyForASeatedLocalHuman(bool emulateOriginalBugs)
    {
        // PlayerC.PAS:1584 fires when the empty read seats the independent player.
        using EmulatedOriginalBugs emulation = new(emulateOriginalBugs);
        using MapScope scope = new(PlayMode.Simultaneous);
        scope.MakeEveryPlayerCpu();
        scope.Map.SeatedPlayer = PlayerId.Independent;
        SimultaneousPlayerControl simultaneous = Assert.IsType<SimultaneousPlayerControl>(scope.Control);

        if (emulateOriginalBugs)
        {
            AssertionFailedException error = Assert.Throws<AssertionFailedException>(simultaneous.AssertSeatedLocalHuman);
            Assert.Contains("PlayerC.PAS", error.Message, comparisonType: StringComparison.Ordinal);
        }
        else
        {
            simultaneous.AssertSeatedLocalHuman();
            Assert.Equal(PlayerId.Independent, scope.Map.SeatedPlayer);
        }
    }

    private sealed class MapScope : IDisposable
    {
        private readonly IDisposable _restore;

        public MapScope(PlayMode playMode)
        {
            Map = new StrategicMap(null, holder: EngineFixture.Engine);
            _restore = EngineFixture.UseMap(Map);
            Map.MapContainer = new MapContainer(null) { Holder = EngineFixture.Engine };
            Communication = new LocalPlayerCommunicationControl(EngineFixture.Engine);
            Communication.Setup(Map.Players.Count);
            for (int i = 0; i < Map.Players.Count; i++)
            {
                Communication.SetConnectionMode(mode: ConnectionMode.Global, index: PlayerId.FromInt32(i));
            }

            _ = Map.PlayerCommunicator.ActivatePlayerCommunicationControl(Communication);
            Map.SetupPlayerControl(playMode, connection: PlayerConnectionType.Local);
            Control = Map.PlayerControlOrNull ?? throw new InvalidOperationException("The player control is missing.");
        }

        public StrategicMap Map { get; }

        public LocalPlayerCommunicationControl Communication { get; }

        public PlayerControl Control { get; }

        public Player Player(int index) => Map.Players.GetPlayers(index) ?? throw new InvalidOperationException("The player is missing.");

        public void MakeEveryPlayerCpu()
        {
            for (int i = 1; i < Map.Players.Count; i++)
            {
                Player player = Player(i);
                player.PlayerType = PlayerType.Cpu1;
                player.Status = PlayerStatus.Playing;
            }

            Map.Players.Update();
            Assert.Empty(Map.Players.LocalHumanPlayers);
        }

        public void Dispose()
        {
            Communication.Release();
            _restore.Dispose();
            Map.Dispose();
        }
    }
}
