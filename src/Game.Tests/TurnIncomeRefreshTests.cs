using System.Reflection;
using Aow.Engine.Nodes;
using Aow.Game.Audio;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

// Issue 343 ruling 7. NewTurn credits gold from Player.Income. A city that has started an
// upgrade still holds the merchandise bonus from the idle action. Port mode refreshes that
// cache before the credit. The emulation switch credits the stale bonus.
[Collection("Engine")]
[EngineState]
public sealed class TurnIncomeRefreshTests
{
    [Fact]
    public void AProducingUpgradeCreditsTheFreshCityIncome()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();

        board.NewTurn();

        Assert.Equal(board.GemsBefore + board.FreshIncome, actual: board.Player.Gems);
    }

    [Fact]
    public void NewDayRefreshesCropIncomeBeforeTheNextTurn()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();

        board.NewDay();

        Assert.Equal(board.FreshIncome, board.Player.Income);
    }

    [Fact]
    public void NewDayAppliesTheCurrentPlayerTypeToRefreshedIncome()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        board.Player.PlayerType = PlayerType.Cpu5;

        board.NewDay();

        Assert.Equal((board.FreshIncome * 3) + 100, board.Player.Income);
    }

    [Fact]
    public void EmulatingCreditsTheStaleMerchandiseBonus()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        using Board board = Board.Open();

        board.NewTurn();

        Assert.Equal(board.GemsBefore + board.StaleIncome, actual: board.Player.Gems);
    }

    private sealed class Board : IDisposable
    {
        private readonly IDisposable _mapScope;
        private readonly bool _previousAutoSave;
        private readonly SoundSystem? _previousSound;

        internal Player Player { get; }

        internal int FreshIncome { get; }

        internal int StaleIncome { get; }

        internal int GemsBefore { get; }

        private readonly StrategicMap _map;
        private readonly PlayerControl _control;

        private Board(StrategicMap map, IDisposable mapScope, Player player, City city, PlayerControl control)
        {
            _map = map;
            _mapScope = mapScope;
            _previousAutoSave = EngineFixture.Engine.Registry.GetAutoSave();
            _previousSound = AudioHost.SoundSystem;
            AudioHost.SoundSystem = null;
            EngineFixture.Engine.Registry.SetAutoSave(false);
            Player = player;
            FreshIncome = (city.GetCropCount() * 2) + (city.Size * 5);
            StaleIncome = FreshIncome + DelphiRounding.Round(FreshIncome * 0.25);
            GemsBefore = player.Gems;
            _control = control;
        }

        internal static Board Open()
        {
            StrategicMap map = new(null, holder: EngineFixture.Engine);
            IDisposable mapScope = EngineFixture.UseMap(map);
            try
            {
                LocalPlayerCommunicationControl communication = new(EngineFixture.Engine);
                communication.Setup(map.Players.Count);
                for (int i = 0; i < map.Players.Count; i++)
                {
                    Player? seated = map.Players.GetPlayers(i);
                    communication.SetConnectionMode(
                        mode: seated?.PlayerType == PlayerType.Human ? ConnectionMode.Local : ConnectionMode.Global,
                        index: PlayerId.FromInt32(i));
                }

                _ = map.PlayerCommunicator.ActivatePlayerCommunicationControl(communication);
                communication.Release();

                MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = map };
                MapLevel level = new(container);
                level.CreateMapFieldList(3, 3);
                container.Width = 3;
                container.Height = 3;
                container.LevelCount = 1;
                map.MapContainer = container;
                IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);
                for (int x = 0; x < 3; x++)
                {
                    for (int y = 0; y < 3; y++)
                    {
                        container.GetField(x, y, level: 0).SetTerrain(TerrainType.Grass);
                    }
                }

                Resource resource = new(null!) { Holder = EngineFixture.Engine };
                for (int index = 0; index < 4; index++)
                {
                    resource.TerrainList.SetTerrain(index, value: (int)TerrainType.Grass);
                }

                IEngineAttachment.WalkAttachToEngine(resource, engine: EngineFixture.Engine);
                City city = new(null!, holder: EngineFixture.Engine);
                city.SetResource(resource);
                MapField field = container.GetField(1, 1, level: 0);
                city.SetOwnerWithoutNotify(field);
                _ = field.AddHexSprite(city, hexNumber: 0);
                field.UpdateMapField();

                map.Day = 2;
                map.DayLimit = 0;
                map.RequestCombatType = false;
                Player player = map.Players.GetPlayers(PlayerId.Player1) ?? throw new InvalidOperationException("Player 1 is missing.");
                player.PlayerType = PlayerType.Human;
                player.Status = PlayerStatus.Playing;
                map.Players.Update();

                // City.Activate loads wall images. SetIncome writes only while the activated bit is set.
                FieldInfo status = MemberNames.Field(typeof(MapObject), name: "Status")
                    ?? throw new InvalidOperationException("Status is missing.");
                status.SetValue(city, value: (MapObjectStatuses)status.GetValue(city)! | MapObjectStatuses.Activated);
                city.SetPlayer(PlayerId.Player1);
                city.Production.Status = ProductionControlStatus.Producing;
                _ = new ProductionItem(city.Production.Queue) { Order = new Upgrade() };
                player.SetGems(40);

                int fresh = (city.GetCropCount() * 2) + (city.Size * 5);
                int stale = fresh + DelphiRounding.Round(fresh * 0.25);
                Assert.Equal(4, actual: city.Size);
                Assert.Equal(0, actual: city.GetCropCount());
                Assert.Equal(CityAction.Upgrade, actual: city.ActiveAction);
                Assert.Equal(stale, actual: city.Income);
                Assert.Equal(stale, actual: player.Income);
                Assert.Equal(0, actual: player.GetUpkeep());

                TokenManager tokens = map.TokenManager ?? throw new InvalidOperationException("The token manager is missing.");
                tokens.Initialize(map.PlayerCommunicator);
                map.TurnOrder.Add(1);
                map.CurrentPlayer = PlayerId.Player1;
                map.SynchronizeBegin();
                map.SetupPlayerControl(PlayMode.Turn, connection: PlayerConnectionType.Local);
                return new Board(map, mapScope, player, city, control: map.PlayerControl);
            }
            catch
            {
                mapScope.Dispose();
                map.Dispose();
                throw;
            }
        }

        internal void NewTurn() => _control.NewTurn(PlayerId.Player1);

        internal void NewDay() => _control.NewDay();

        public void Dispose()
        {
            try
            {
                _map.Dispose();
            }
            finally
            {
                _mapScope.Dispose();
                AudioHost.SoundSystem = _previousSound;
                EngineFixture.Engine.Registry.SetAutoSave(_previousAutoSave);
            }
        }
    }
}
