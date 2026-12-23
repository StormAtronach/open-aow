using System.Reflection;
using Aow.Engine;
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Game.Audio;
using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Platform;

namespace Aow.Game.Tests;

[Collection("Engine")]
[EngineState]
public sealed class WorldMapLoadFailureTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"open-aow-world-map-{Guid.NewGuid():N}");
    private bool _registeredCampaign;
    private SoundSystem? _sound;
    private SongPlayer? _songs;

    public WorldMapLoadFailureTests()
    {
        _ = Directory.CreateDirectory(Path.Combine(_directory, "root", "Scenario", "Campaign"));
        _ = Directory.CreateDirectory(Path.Combine(_directory, "user"));
    }

    public void Dispose()
    {
        AudioHost.SoundSystem = _sound;
        AudioHost.SongPlayer = _songs;
        if (_registeredCampaign)
        {
            EngineFixture.Engine.UnregisterEngineClasses([EngineClass.Of<WorldMapCampaign>()]);
        }

        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(4)]
    [InlineData(7)]
    public void AFailedScenarioLoadRestoresTheWorldControls(int state)
    {
        WorldMap world = Prepare(state, out WorldMapCampaign campaign, out Component owner, out UIContext ui);
        using (owner)
        using (ui)
        {
            world.UpdateCampaignState();

            Assert.Equal(1, campaign.State);
            Assert.Equal(0, campaign.CurrentScenarioId);
            Assert.Equal(-1, campaign.NextScenarioId);
            Assert.True(world.SetButton.Visible);
            Assert.True(world.ShowButton.Visible);
            Assert.True(world.QuitButton.Visible);
            Assert.True(world.Path1Image.Visible);
        }
    }

    [Fact]
    public void AFailedTransferLeavesTheWorldControlsAndTheSelection()
    {
        WorldMap world = Prepare(state: 3, out WorldMapCampaign campaign, out Component owner, out UIContext ui);
        using (owner)
        using (ui)
        {
            _ = ui.Add(new CampaignTransferDialog(ui));
            campaign.TransferSettings.SelectedHeroes.Add(7);
            world.SetButton.Visible = false;
            world.ShowButton.Visible = false;
            world.QuitButton.Visible = false;

            world.UpdateCampaignState();

            Assert.Equal(1, campaign.State);
            Assert.Equal(-1, campaign.NextScenarioId);
            Assert.True(world.SetButton.Visible);
            Assert.True(world.ShowButton.Visible);
            Assert.True(world.QuitButton.Visible);
            Assert.Contains(7, collection: campaign.TransferSettings.SelectedHeroes);
        }
    }

    [Theory]
    [InlineData(4)]
    [InlineData(7)]
    public void FailedLoadsKeepTheCampaignMapAndRestartMusic(int state)
    {
        WorldMap world = Prepare(state, out WorldMapCampaign campaign, out Component owner, out UIContext ui);
        using (owner)
        using (ui)
        {
            RecordingSoundSystem sound = (RecordingSoundSystem)AudioHost.SoundSystem!;
            byte[] mapBytes = GameFiles.Write(MapDocument());
            campaign.Stream.Write(mapBytes);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                campaign.SelectNextScenario(1);
                campaign.State = state;
                world.UpdateCampaignState();
                Assert.Equal(mapBytes, campaign.Stream.ToArray());
                Assert.Equal(0, campaign.CurrentScenarioId);
                Assert.Equal(-1, campaign.NextScenarioId);
            }

            Assert.Equal([@"Songs\Title.IT", @"Songs\Title.IT"], sound.SongRequests);
            string saved = Path.Combine(_directory, "user", "after-failure.oacg");
            FileBoundary.Save(saved, profile: GameProfile.Campaign, root: campaign, progress: null);
            GameFileTree tree = FileBoundary.OpenOrRaise(saved, profile: GameProfile.Campaign);
            Assert.True(EngineFixture.Engine.TryReadCampaign(saved, tree, dropped: null, campaign: out WorldMapCampaign? loaded));
            Assert.NotNull(loaded);
            try
            {
                JsonObject document = GameFiles.Import(loaded!.Stream.ToArray(), GameProfile.WorldMap.Profile, kind: "save").Document;
                JsonObject root = (JsonObject)document["root"]!;
                JsonObject mapContainer = (JsonObject)((JsonArray)root["Children"]!).Items[0]!;
                Assert.Equal(1, ((JsonInteger)mapContainer["LevelCount"]!).Value);
                _ = Assert.Single(((JsonArray)mapContainer["Children"]!).Items);
            }
            finally
            {
                loaded.Dispose();
            }
        }
    }

    private static JsonObject MapDocument()
    {
        JsonObject level = new JsonObject()
            .Add("$class", new JsonString("MapLevel"))
            .Add("$slot", new JsonInteger(0))
            .Add("Width", new JsonInteger(1))
            .Add("Height", new JsonInteger(1))
            .Add("Fields", new JsonArray().Add(new JsonArray().Add(new JsonObject().Add("HexSpriteList", new JsonArray()))));
        JsonObject container = new JsonObject()
            .Add("$class", new JsonString("MapContainer"))
            .Add("$slot", new JsonInteger(6))
            .Add("Width", new JsonInteger(48))
            .Add("Height", new JsonInteger(1))
            .Add("LevelCount", new JsonInteger(1))
            .Add("Children", new JsonArray().Add(level));
        JsonObject players = new JsonObject().Add("Children", new JsonArray()
            .Add(new JsonObject().Add("$class", new JsonString("Player")).Add("$slot", new JsonInteger(0)).Add("PlayerIndex", new JsonInteger(0)))
            .Add(new JsonObject().Add("$class", new JsonString("Player")).Add("$slot", new JsonInteger(1)).Add("PlayerIndex", new JsonInteger(1))));
        JsonObject root = new JsonObject()
            .Add("$class", new JsonString("StrategicMap"))
            .Add("Day", new JsonInteger(4))
            .Add("Players", players)
            .Add("StructureControl", new JsonObject().Add("CityCount", new JsonInteger(2)))
            .Add("Children", new JsonArray().Add(container));
        return new JsonObject()
            .Add("$format", new JsonString(OwnFormat.FormatName))
            .Add("$version", new JsonInteger(OwnFormat.CurrentVersion))
            .Add("$kind", new JsonString("save"))
            .Add("$container", new JsonObject().Add("profile", new JsonString("world-hsm")).Add("compression", new JsonString("cfs")).Add("level", new JsonInteger(2)))
            .Add("root", root);
    }

    private WorldMap Prepare(int state, out WorldMapCampaign campaign, out Component owner, out UIContext ui)
    {
        _sound = AudioHost.SoundSystem;
        _songs = AudioHost.SongPlayer;
        AudioHost.SoundSystem = new RecordingSoundSystem();
        AudioHost.SongPlayer = new SongPlayer();
        RtlHost.Files = new LayeredFileSystem(Path.Combine(_directory, "root"), userDirectory: Path.Combine(_directory, "user"));
        EngineFixture.Engine.StartupDirectory = Path.Combine(_directory, "root") + Path.DirectorySeparatorChar;
        EngineFixture.SetMap(null);
        EngineFixture.Engine.CloseCampaign();
        EngineClass campaignClass = EngineClass.Of<WorldMapCampaign>();
        if (!EngineFixture.Engine.ClassTable.ContainsKey(campaignClass.ClassId))
        {
            EngineFixture.Engine.RegisterEngineClasses([campaignClass]);
            _registeredCampaign = true;
        }

        EngineFixture.Engine.NewCampaign(WorldMapCampaign.ClassId);
        campaign = EngineFixture.Engine.Campaign!;
        WorldMapCampaignScenario current = Scenario(campaign, id: 10);
        WorldMapCampaignScenario next = Scenario(campaign, id: 11);
        current.SetPath(0, value: next.Id);
        typeof(CampaignScenario).GetField("<FileName>k__BackingField", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(next, value: "missing.hsm");
        campaign.CurrentScenarioId = 0;
        campaign.SelectNextScenario(1);
        campaign.State = state;
        owner = new Component();
        ui = new UIContext(EngineFixture.Engine);
        General general = ui.Add(new General(ui));
        general.Manager = new WindowManager(owner);
        _ = ui.Add(new FileDialogWindow(ui));
        WorldMap world = ui.Add(new WorldMap(ui));
        Fill(world, owner);
        ProgressDialog progress = ui.Add(new ProgressDialog(ui));
        Fill(progress, owner);
        TitleScene title = ui.Add(new TitleScene(ui));
        Fill(title, owner);
        title.Window.Visible = true;
        LegacyApplication.MessageHandler = _ => { };
        return world;
    }

    private static WorldMapCampaignScenario Scenario(WorldMapCampaign campaign, int id)
    {
        WorldMapCampaignScenario scenario = new(null) { Holder = EngineFixture.Engine, Id = id };
        scenario.SetOwner(campaign.Scenarios);
        return scenario;
    }

    private static void Fill(object module, Component owner)
    {
        foreach (PropertyInfo property in module.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (property.GetSetMethod(nonPublic: true) is null || !typeof(Component).IsAssignableFrom(property.PropertyType) || property.GetValue(module) is not null)
            {
                continue;
            }

            ConstructorInfo constructor = property.PropertyType.GetConstructor([typeof(Component)])
                ?? throw new InvalidOperationException($"{module.GetType().Name}.{property.Name} has no component constructor.");
            _ = property.GetSetMethod(nonPublic: true)!.Invoke(module, parameters: [constructor.Invoke([owner])]);
        }
    }

    private sealed class RecordingSoundSystem : SoundSystem
    {
        internal List<string> SongRequests { get; } = [];

        public override bool PlaySong(string fileName, int fadeOut, int fadeIn, bool loop)
        {
            SongRequests.Add(fileName);
            return true;
        }

        public override bool StopSong() => true;

        public override bool FadeMusicVolume(int volume, int speed) => true;
    }
}
