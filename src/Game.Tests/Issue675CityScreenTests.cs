using System.Globalization;
using System.Reflection;
using Aow.Engine.Nodes;
using Aow.Game.Session;
using Aow.Game.UI.Dialogs;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

// Issue 675. A click on a Migrate order chooses the race of that order. UpdateInfo runs on a
// city that has a race, a map and a second city, and the rebuild keeps the held race.
[Collection("Engine")]
[EngineState]
public sealed class Issue675CityScreenTests
{
    [Fact]
    public void AClickOnAMigrateOrderChoosesThatRace()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using PlaceHost host = PlaceHost.Open();
        City city = host.City();
        SetRace(city, race: 0);
        CityScreen screen = host.Screen(city);
        AddMigration(screen, race: 1, time: 1);
        AddMigration(screen, race: 2, time: 9);
        screen.SelectAction(CityAction.Migrate);
        _ = new ProductionItem(city.Production.Queue) { Order = new Migrate(2) };
        _ = screen.QueueList.Items.Add("1. Migrate");
        screen.QueueList.Selected = 0;

        screen.QueueLBChange(screen.QueueList);

        Assert.Equal(expected: "9", actual: screen.MigrateTurnsLabel.Text);
        Assert.True(screen.CityButton1.Visible);
        Assert.Equal(expected: "Delete", actual: screen.CityButton1.Text);
        city.Dispose();
    }

    [Fact]
    public void EmulatingAClickOnAMigrateOrderChoosesTheFirstRace()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        using PlaceHost host = PlaceHost.Open();
        City city = host.City();
        SetRace(city, race: 0);
        CityScreen screen = host.Screen(city);
        AddMigration(screen, race: 1, time: 1);
        AddMigration(screen, race: 2, time: 9);
        screen.SelectAction(CityAction.Migrate);
        _ = new ProductionItem(city.Production.Queue) { Order = new Migrate(2) };
        _ = screen.QueueList.Items.Add("1. Migrate");
        screen.QueueList.Selected = 0;

        screen.QueueLBChange(screen.QueueList);

        Assert.Equal(expected: "1", actual: screen.MigrateTurnsLabel.Text);
        Assert.Equal(expected: "Delete", actual: screen.CityButton1.Text);
        city.Dispose();
    }

    [Fact]
    public void UpdateInfoKeepsTheHeldMigrationRace()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using PlaceHost host = PlaceHost.Open();
        host.AddGrid();
        City city = host.CityOnGrid(x: 1, y: 1, race: 0);
        _ = host.CityOnGrid(x: 2, y: 1, race: 1);
        _ = host.CityOnGrid(x: 1, y: 2, race: 2);
        CityScreen screen = host.Screen(city);
        screen.SelectAction(CityAction.Migrate);

        screen.UpdateInfo();

        int held = IndexOfRace(screen, race: 2);
        Assert.True(held >= 0);
        screen.SelectMigration(held);
        string turns = screen.MigrateTurnsLabel.Text;
        string info = screen.MigrateInfoLabel.Text;

        screen.UpdateInfo();

        MigrationItem selected = screen.MigrationRaceList.Items.Objects[screen.MigrationRaceList.Selected]!;
        Assert.Equal(expected: 2, actual: selected.Race);
        Assert.Equal(expected: turns, actual: screen.MigrateTurnsLabel.Text);
        Assert.Equal(expected: info, actual: screen.MigrateInfoLabel.Text);
        Assert.True(screen.CityButton1.Visible);
        Assert.Equal(expected: "Migrate", actual: screen.CityButton1.Text);
        city.Dispose();
    }

    private static int IndexOfRace(CityScreen screen, int race)
    {
        for (int i = 0; i < screen.MigrationRaceList.Items.Count; i++)
        {
            if (screen.MigrationRaceList.Items.Objects[i] is MigrationItem item && item.Race == race)
            {
                return i;
            }
        }

        return -1;
    }

    private static void SetRace(City city, int race)
    {
        FieldInfo field = typeof(City).GetField("<Race>k__BackingField", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The race field is missing.");
        field.SetValue(city, value: race);
    }

    private static void AddMigration(CityScreen screen, int race, int time)
    {
        MigrationItem item = new(null) { Holder = EngineFixture.Engine, Race = race, Time = time, Relation = Status.Neutral };
        _ = screen.MigrationRaceList.Items.AddObject(race.ToString(CultureInfo.InvariantCulture), item: item);
        _ = screen.MigrationTurnsList.Items.Add(time.ToString(CultureInfo.InvariantCulture));
        _ = screen.MigrationRelationList.Items.Add("Neutral");
    }

    private sealed class PlaceHost : IDisposable
    {
        private readonly List<(int Index, RaceResource Resource)> _addedRaces = [];
        private bool _disposed;

        private PlaceHost()
        {
            Map = new StrategicMap(null, holder: EngineFixture.Engine);
            Scope = EngineFixture.UseMap(Map);
            Player = Map.Players.GetPlayers(PlayerId.Player1);
            Player.PlayerType = PlayerType.Human;
            Map.Players.GetPlayers(PlayerId.Player2).PlayerType = PlayerType.Human;
            for (int i = 0; i < 3; i++)
            {
                Race race = new(Map.Races) { Enabled = true };
                race.SetPlayerRelationValue(PlayerId.Player1, value: 50);
                if (EngineFixture.Engine.GamePack.RaceResources.FindRaceResource(i) is null)
                {
                    RaceResource raceResource = new(null) { Holder = EngineFixture.Engine };
                    EngineFixture.Engine.GamePack.RaceResources.SetChild(i, child: raceResource);
                    _addedRaces.Add((i, raceResource));
                }
            }

            Map.SeatedPlayer = PlayerId.Player1;
            Map.Day = 0;
            Ui = new UIContext(EngineFixture.Engine);
            Owner = new Component();
        }

        internal StrategicMap Map { get; }

        internal IDisposable Scope { get; }

        internal Player Player { get; }

        internal UIContext Ui { get; }

        internal Component Owner { get; }

        internal static PlaceHost Open() => new();

        internal City City() => new(null, holder: EngineFixture.Engine) { Player = PlayerId.Player1 };

        internal CityScreen Screen(City city)
        {
            CityScreen screen = Ui.Add(new CityScreen(Ui));
            DialogControls.Fill(screen, Owner);
            PropertyInfo property = typeof(CityScreen).GetProperty("City", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("The property City is missing.");
            property.SetValue(screen, value: city);
            screen.Window.Visible = true;
            return screen;
        }

        internal void AddGrid()
        {
            MapContainer container = new(Map) { Holder = EngineFixture.Engine, Map = Map };
            Map.MapContainer = container;
            EngineFixture.Engine.ActivateEngineObject(container);
            MapLevel level = new(container) { Holder = EngineFixture.Engine, HexLevel = 0 };
            level.CreateMapFieldList(4, 4);
            container.Width = 4;
            container.Height = 4;
            container.LevelCount = 1;
            EngineFixture.Engine.ActivateEngineObject(level);
            for (int x = 0; x < 4; x++)
            {
                for (int y = 0; y < 4; y++)
                {
                    container.GetField(x, y, level: 0).SetTerrain(TerrainType.Grass);
                }
            }
        }

        internal City CityOnGrid(int x, int y, int race)
        {
            Resource resource = new(null) { Holder = EngineFixture.Engine };
            resource.TerrainList.SetTerrain(0, value: (int)TerrainType.Grass);
            resource.TerrainList.SetTerrain(1, value: (int)TerrainType.Grass);
            IEngineAttachment.WalkAttachToEngine(resource, engine: EngineFixture.Engine);
            City city = new(null, holder: EngineFixture.Engine);
            city.SetResource(resource);
            MapField field = Map.MapContainer.GetField(x, y, level: 0);
            city.SetOwnerWithoutNotify(field);
            _ = field.AddHexSprite(city, hexNumber: 0);
            field.UpdateMapField();
            SetRace(city, race);
            city.SetPlayer(PlayerId.Player1);
            _ = Player.Structures.AddChild(city);
            return city;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Ui.Dispose();
            Owner.Dispose();
            Scope.Dispose();
            Map.Dispose();
            for (int i = _addedRaces.Count - 1; i >= 0; i--)
            {
                (int index, RaceResource raceResource) = _addedRaces[i];
                EngineFixture.Engine.GamePack.RaceResources.SetChild(index, child: null);
                raceResource.Dispose();
            }
        }
    }
}
