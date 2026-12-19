using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Layout;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.UI.Dialogs;
using Aow.Game.World;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using Aow.Game.World.Terrain;

namespace Aow.Game.Tests;

[Collection("Engine")]
[EngineState]
public sealed class GlobalEnchantmentLifetimeTests
{
    private sealed class MapScope : IDisposable
    {
        private readonly IDisposable _previousScope = EngineFixture.UseMap(StrategicMap.Current);

        public MapScope()
        {
            Map = new StrategicMap(null, holder: EngineFixture.Engine);
            EngineFixture.SetMap(Map);
            Map.SynchronizeBegin();
        }

        public StrategicMap Map { get; }

        public bool IsDisposed { get; private set; }

        public MapLevel AddGrid(int width, int height)
        {
            MapContainer container = new(Map) { Holder = EngineFixture.Engine, Map = Map };
            Map.MapContainer = container;
            EngineFixture.Engine.ActivateEngineObject(container);
            MapLevel level = new(container) { Holder = EngineFixture.Engine, HexLevel = 0 };
            level.CreateMapFieldList(width, height);
            container.Width = width;
            container.Height = height;
            container.LevelCount = 1;
            EngineFixture.Engine.ActivateEngineObject(level);
            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    level.GetField(x, y).SetTerrain(TerrainType.Grass);
                }
            }

            return level;
        }

        public City PlaceCity(MapLevel level, int x, int y, PlayerId player, string name)
        {
            Resource resource = new(null!) { Holder = EngineFixture.Engine };
            resource.TerrainList.SetTerrain(0, value: 1);
            IEngineAttachment.WalkAttachToEngine(resource, engine: EngineFixture.Engine);

            City city = new(null!, holder: EngineFixture.Engine);
            city.SetResource(resource);
            typeof(City).GetProperty(nameof(City.Race))!.SetValue(city, value: 0);
            typeof(ImageLibraryTerrainMapObject).GetProperty(nameof(ImageLibraryTerrainMapObject.TerrainType))!.SetValue(city, value: 1);
            MemberNames.Field(typeof(MultiHexMapObject), name: "StoredHexX")!.SetValue(city, value: x);
            MemberNames.Field(typeof(MultiHexMapObject), name: "StoredHexY")!.SetValue(city, value: y);
            MapField field = level.GetField(x, y);
            city.SetOwnerWithoutNotify(field);
            _ = field.AddHexSprite(city, hexNumber: 0);
            field.UpdateMapField();
            city.SetName(name);
            city.SetPlayer(player);
            return city;
        }

        public void Dispose()
        {
            if (IsDisposed)
            {
                return;
            }

            IsDisposed = true;
            Map.SynchronizeEnd();
            Map.Dispose();
            _previousScope.Dispose();
        }
    }

    private sealed class UiHost : IDisposable
    {
        private readonly Action<string> _previousMessage = LegacyApplication.MessageHandler;
        private readonly string _previousImagePath = ImageLibraries.BaseImageLibraryPath;

        public UiHost()
        {
            UI = new UIContext(EngineFixture.Engine);
            try
            {
                LegacyApplication.MessageHandler = _ => { };
                ImageLibraries.BaseImageLibraryPath = EngineFixture.Root + Path.DirectorySeparatorChar;
                LayoutSession session = new();
                _ = UI.Load(session, module: new UIGraphics());
                _ = UI.Load(session, module: new UIFonts());
                _ = UI.Load(session, module: new General(UI));
                _ = UI.Load(session, module: new TargetSelectionDialog(UI));
                _ = UI.Load(session, module: new MapEvents(UI));
                _ = UI.Load(session, module: new TitleWindow(UI));
                _ = UI.Load(session, module: new TaskBar(UI));
                _ = UI.Load(session, module: new ScannerWindow(UI));
                _ = UI.Load(session, module: new MapWindow(UI));
                _ = UI.Load(session, module: new InfoWindow(UI));
                _ = UI.Load(session, module: new ControlWindow(UI));
                _ = UI.Load(session, module: new UnitBanner(UI));
                _ = UI.Load(session, module: new UnitWindow(UI));
                _ = UI.Load(session, module: new ChatWindow(UI));
                _ = UI.Load(session, module: new PlayerInfoWindow(UI));
                _ = UI.Load(session, module: new MagicWindow(UI));
                _ = UI.Load(session, module: new RealmWindow(UI));
            }
            catch
            {
                Dispose();
                throw;
            }
            finally
            {
                ImageLibraries.BaseImageLibraryPath = _previousImagePath;
                LegacyApplication.MessageHandler = _previousMessage;
            }
        }

        public UIContext UI { get; }

        public bool IsDisposed { get; private set; }

        public void Dispose()
        {
            if (IsDisposed)
            {
                return;
            }

            IsDisposed = true;
            try
            {
                UI.Dispose();
            }
            finally
            {
                ImageLibraries.BaseImageLibraryPath = _previousImagePath;
                LegacyApplication.MessageHandler = _previousMessage;
            }
        }
    }

    private sealed class CountingCityEnchantment(CustomNode owner) : CityEnchantment(owner)
    {
        public int DisposeCount { get; private set; }

        public override void Dispose()
        {
            DisposeCount += 1;
            base.Dispose();
        }
    }

    private sealed class RecordingHatredSpell : GlobalEnchantmentSpell
    {
        public RecordingHatredSpell(CustomNode? owner, EngineObject holder, int upkeep) : base(owner, holder: holder, spellId: SpellId.Hatred) => ManaUpkeep = upkeep;

        public HatredEnchantment? LastCreated { get; private set; }

        public override GlobalEnchantment CreateEnchantment()
        {
            HatredEnchantment enchantment = new(null!, holder: CreationHolder());
            LastCreated = enchantment;
            return enchantment;
        }
    }

    private sealed class NonOwnedEnchantment : GlobalEnchantment
    {
        public NonOwnedEnchantment(CustomNode? owner) : base(owner)
            => EnchantmentMode &= ~(GlobalEnchantmentModes.TrueGlobal | GlobalEnchantmentModes.Owned);
    }

    [Fact]
    public void DispelDisposesOwnedEnchantmentAndRemovesItFromAllLists()
    {
        using MapScope scope = new();
        HatredEnchantment enchantment = new(null!, holder: EngineFixture.Engine)
        {
            EnchantmentManaUpkeep = 10
        };
        Assert.True(enchantment.Activate(PlayerId.Player1));
        Assert.False(enchantment.IsDisposed);
        Assert.Same(scope.Map.GlobalMagicControl!.Enchantments, enchantment.Owner);
        Assert.Equal(1, scope.Map.GlobalMagicControl.Enchantments.Count);
        Assert.True(scope.Map.GlobalMagicControl.ActiveEnchantments.Contains(GlobalEnchantmentTypes.Hatred));

        int id = enchantment.EnchantmentId;
        Assert.True(scope.Map.GlobalMagicControl.ExecuteDispelEnchantment(PlayerId.Player2, enchantmentId: id));

        Assert.True(enchantment.IsDisposed);
        Assert.Null(enchantment.Owner);
        Assert.False(enchantment.EnchantmentStatus.Contains(GlobalEnchantmentStatuses.Activated));
        Assert.Equal(0, scope.Map.GlobalMagicControl.Enchantments.Count);
        Assert.Equal(-1, scope.Map.GlobalMagicControl.IndexOfId(id));
        Assert.False(scope.Map.GlobalMagicControl.ActiveEnchantments.Contains(GlobalEnchantmentTypes.Hatred));
    }

    [Fact]
    public void UpkeepOverrideDisposesOwnedEnchantmentAndRemovesItFromAllLists()
    {
        using MapScope scope = new();
        HatredEnchantment enchantment = new(null!, holder: EngineFixture.Engine)
        {
            EnchantmentManaUpkeep = 10
        };
        Assert.True(enchantment.Activate(PlayerId.Player1));
        Assert.False(enchantment.IsDisposed);
        Assert.Equal(1, scope.Map.GlobalMagicControl!.Enchantments.Count);

        Player player = scope.Map.Players.GetPlayers(PlayerId.Player1)!;
        _ = player.MagicControl.AIOverrideUpkeep(1_000, amount: 10);

        Assert.True(enchantment.IsDisposed);
        Assert.Null(enchantment.Owner);
        Assert.False(enchantment.EnchantmentStatus.Contains(GlobalEnchantmentStatuses.Activated));
        Assert.Equal(0, scope.Map.GlobalMagicControl.Enchantments.Count);
        Assert.Equal(-1, scope.Map.GlobalMagicControl.IndexOfId(enchantment.EnchantmentId));
        Assert.False(scope.Map.GlobalMagicControl.ActiveEnchantments.Contains(GlobalEnchantmentTypes.Hatred));
    }

    [Fact]
    public void OutOfManaDisposesOwnedEnchantmentAndRemovesItFromAllLists()
    {
        using MapScope scope = new();
        HatredEnchantment enchantment = new(null!, holder: EngineFixture.Engine)
        {
            EnchantmentManaUpkeep = 10
        };
        Assert.True(enchantment.Activate(PlayerId.Player1));

        scope.Map.GlobalMagicControl!.OutOfMana(PlayerId.Player1, mana: 10);

        Assert.True(enchantment.IsDisposed);
        Assert.Null(enchantment.Owner);
        Assert.Equal(0, scope.Map.GlobalMagicControl.Enchantments.Count);
        Assert.False(scope.Map.GlobalMagicControl.ActiveEnchantments.Contains(GlobalEnchantmentTypes.Hatred));
    }

    [Fact]
    public void CanActivateTemporaryIsDisposedAndNeverEntersTheList()
    {
        using MapScope scope = new();
        RecordingHatredSpell spell = new(null, holder: EngineFixture.Engine, upkeep: 10);
        Troop caster = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        string reason = "";

        Assert.True(spell.CanActivate(caster, messageText: ref reason));
        HatredEnchantment? firstTemporary = spell.LastCreated;
        Assert.NotNull(firstTemporary);
        Assert.True(firstTemporary.IsDisposed);
        Assert.Null(firstTemporary.Owner);
        Assert.Equal(0, scope.Map.GlobalMagicControl!.Enchantments.Count);

        HatredEnchantment active = new(null!, holder: EngineFixture.Engine);
        Assert.True(active.Activate(PlayerId.Player1));

        Assert.False(spell.CanActivate(caster, messageText: ref reason));
        HatredEnchantment? secondTemporary = spell.LastCreated;
        Assert.NotNull(secondTemporary);
        Assert.NotSame(firstTemporary, secondTemporary);
        Assert.True(secondTemporary.IsDisposed);
        Assert.Null(secondTemporary.Owner);
        Assert.Equal(1, scope.Map.GlobalMagicControl.Enchantments.Count);
        Assert.Same(active, scope.Map.GlobalMagicControl.Enchantments.GetEnchantments(0));

        Assert.Equal(0, spell.AIUpkeepPriority());
        Assert.Equal(1, scope.Map.GlobalMagicControl.Enchantments.Count);

        spell.Dispose();
        caster.Dispose();
    }

    [Fact]
    public void SecondDisposeIsHarmless()
    {
        using MapScope scope = new();
        GlobalEnchantment plain = new(null) { Holder = EngineFixture.Engine };
        Assert.False(plain.IsDisposed);
        plain.Dispose();
        Assert.True(plain.IsDisposed);
        plain.Dispose();
        Assert.True(plain.IsDisposed);

        FloodEnchantment flood = new(null, holder: EngineFixture.Engine);
        Assert.False(flood.IsDisposed);
        flood.Dispose();
        Assert.True(flood.IsDisposed);
        flood.Dispose();
        Assert.True(flood.IsDisposed);
    }

    [Fact]
    public void NonOwnedDeactivateRemovesChildFromGlobalListWithoutClearingExternalOwner()
    {
        using MapScope scope = new();
        OwningNode externalOwner = new(null) { Holder = EngineFixture.Engine };
        NonOwnedEnchantment enchantment = new(externalOwner) { Holder = EngineFixture.Engine };

        Assert.True(enchantment.Activate(PlayerId.Player1));
        Assert.Same(externalOwner, enchantment.Owner);
        Assert.Equal(1, scope.Map.GlobalMagicControl!.Enchantments.Count);
        Assert.Same(enchantment, scope.Map.GlobalMagicControl.Enchantments.GetEnchantments(0));
        Assert.True(enchantment.EnchantmentStatus.Contains(GlobalEnchantmentStatuses.Activated));

        Assert.True(enchantment.Deactivate(PlayerId.Player1));
        Assert.Equal(0, scope.Map.GlobalMagicControl.Enchantments.Count);
        Assert.Same(externalOwner, enchantment.Owner);
        Assert.False(enchantment.EnchantmentStatus.Contains(GlobalEnchantmentStatuses.Activated));
        Assert.False(enchantment.IsDisposed);

        externalOwner.Dispose();
        Assert.True(enchantment.IsDisposed);
        Assert.Null(enchantment.Owner);
    }

    [Fact]
    public void SmokeCloudAndWatcherDisposeTheirNonOwnedEnchantments()
    {
        using MapScope scope = new();

        SmokeCloud cloud = new(null!) { Holder = EngineFixture.Engine };
        SmokeCloudEnchantment cloudEnchantment = cloud.Enchantment;
        Assert.True(cloudEnchantment.Activate(PlayerId.Player1));
        Assert.Equal(1, scope.Map.GlobalMagicControl!.Enchantments.Count);
        Assert.False(cloudEnchantment.IsDisposed);

        Assert.True(cloudEnchantment.Deactivate(PlayerId.Player1));
        Assert.Equal(0, scope.Map.GlobalMagicControl.Enchantments.Count);
        Assert.False(cloudEnchantment.IsDisposed);

        cloud.Dispose();
        Assert.True(cloudEnchantment.IsDisposed);

        MapLevel level = scope.AddGrid(3, 3);
        WatcherHexSprite watcher = new(level.GetField(1, 1)) { Holder = EngineFixture.Engine };
        WatcherEnchantment watcherEnchantment = watcher.Enchantment;
        Assert.True(watcherEnchantment.Activate(PlayerId.Player1));
        Assert.Equal(1, scope.Map.GlobalMagicControl.Enchantments.Count);
        Assert.False(watcherEnchantment.IsDisposed);

        Assert.True(watcherEnchantment.Deactivate(PlayerId.Player1));
        Assert.Equal(0, scope.Map.GlobalMagicControl.Enchantments.Count);
        Assert.False(watcherEnchantment.IsDisposed);

        watcher.Dispose();
        Assert.True(watcherEnchantment.IsDisposed);
    }

    [Fact]
    public void TokenEventDisposeKeepsCastEnchantmentAliveAndDisposesUncastEnchantment()
    {
        using MapScope scope = new();

        HatredEnchantment uncast = new(null!, holder: EngineFixture.Engine);
        GlobalEnchantmentSpellTokenEvent uncastEvent = new(null)
        {
            Holder = EngineFixture.Engine,
            Enchantment = uncast
        };
        uncastEvent.Dispose();
        Assert.True(uncast.IsDisposed);
        Assert.Equal(0, scope.Map.GlobalMagicControl!.Enchantments.Count);

        HatredEnchantment cast = new(null!, holder: EngineFixture.Engine);
        GlobalEnchantmentSpellTokenEvent castEvent = new(null)
        {
            Holder = EngineFixture.Engine,
            Enchantment = cast
        };
        Assert.True(cast.Cast(PlayerId.Player1));
        castEvent.Dispose();
        Assert.False(cast.IsDisposed);
        Assert.Same(scope.Map.GlobalMagicControl.Enchantments, cast.Owner);
        Assert.Equal(1, scope.Map.GlobalMagicControl.Enchantments.Count);
    }

    [Fact]
    public void FloodEnchantmentStaysAliveThroughRestoreDaysThenDisposes()
    {
        using MapScope scope = new();
        _ = scope.AddGrid(3, 3);

        FloodEnchantment flood = new(null, holder: EngineFixture.Engine) { EnchantmentManaUpkeep = 10 };
        Assert.True(flood.Activate(PlayerId.Player1));
        int id = flood.EnchantmentId;

        Assert.True(scope.Map.GlobalMagicControl!.ExecuteDispelEnchantment(PlayerId.Player2, enchantmentId: id));
        Assert.True(flood.Removed);
        Assert.Equal(1, flood.RestoreDays);
        Assert.False(flood.IsDisposed);
        Assert.Same(scope.Map.GlobalMagicControl.Enchantments, flood.Owner);
        Assert.Equal(1, scope.Map.GlobalMagicControl.Enchantments.Count);

        EngineWalk.Walk<ITurnCycle>(
            scope.Map.GlobalMagicControl,
            notice: ITurnCycle.CompleteTurnStartNotice,
            before: static receiver => receiver.CompleteTurnStartBeforeChildren(PlayerId.Player2),
            after: static receiver => receiver.CompleteTurnStartAfterChildren(PlayerId.Player2));

        Assert.True(flood.IsDisposed);
        Assert.Null(flood.Owner);
        Assert.Equal(0, scope.Map.GlobalMagicControl.Enchantments.Count);
    }

    [Fact]
    public void FloodEnchantmentSurvivesSaveAndReloadDuringRestoreDaysThenDisposes()
    {
        EngineClass floodClass = EngineClass.Of<FloodEnchantment>();
        bool registered = !EngineFixture.Engine.ClassTable.ContainsKey(FloodEnchantment.ClassId);
        if (registered)
        {
            EngineFixture.Engine.RegisterEngineClasses([floodClass]);
        }

        try
        {
            EnginePersistableFactory factory = new(EngineFixture.Engine);
            ObjectNode savedControl;
            using (MapScope scope = new())
            {
                _ = scope.AddGrid(3, 3);
                FloodEnchantment flood = new(null, holder: EngineFixture.Engine) { EnchantmentManaUpkeep = 10 };
                Assert.True(flood.Activate(PlayerId.Player1));
                Assert.True(scope.Map.GlobalMagicControl!.ExecuteDispelEnchantment(PlayerId.Player2, enchantmentId: flood.EnchantmentId));
                Assert.True(flood.Removed);
                Assert.Equal(1, flood.RestoreDays);
                Assert.False(flood.IsDisposed);

                savedControl = TreeWriter.Write(scope.Map.GlobalMagicControl, factory: factory);
            }

            using MapScope reloadedScope = new();
            _ = reloadedScope.AddGrid(3, 3);
            TreeReader.Read(
                savedControl,
                objectValue: reloadedScope.Map.GlobalMagicControl!,
                factory: factory,
                onError: static (_, out continueLoad) => continueLoad = false);

            Assert.Equal(1, reloadedScope.Map.GlobalMagicControl!.Enchantments.Count);
            FloodEnchantment reloaded = Assert.IsType<FloodEnchantment>(reloadedScope.Map.GlobalMagicControl.Enchantments.GetEnchantments(0));
            Assert.True(reloaded.Removed);
            Assert.Equal(1, reloaded.RestoreDays);
            Assert.Equal(PlayerId.Player2, reloaded.DispelPlayer);
            Assert.False(reloaded.IsDisposed);
            Assert.Same(reloadedScope.Map.GlobalMagicControl.Enchantments, reloaded.Owner);

            EngineWalk.Walk<ITurnCycle>(
                reloadedScope.Map.GlobalMagicControl,
                notice: ITurnCycle.CompleteTurnStartNotice,
                before: static receiver => receiver.CompleteTurnStartBeforeChildren(PlayerId.Player2),
                after: static receiver => receiver.CompleteTurnStartAfterChildren(PlayerId.Player2));

            Assert.True(reloaded.IsDisposed);
            Assert.Null(reloaded.Owner);
            Assert.Equal(0, reloadedScope.Map.GlobalMagicControl.Enchantments.Count);
        }
        finally
        {
            if (registered)
            {
                EngineFixture.Engine.UnregisterEngineClasses([floodClass]);
            }
        }
    }

    [Fact]
    public void FloodEnchantmentSecondDispelDuringRestoreDaysReturnsFalseAndLeavesItUndisposed()
    {
        using MapScope scope = new();
        _ = scope.AddGrid(3, 3);

        FloodEnchantment flood = new(null, holder: EngineFixture.Engine) { EnchantmentManaUpkeep = 10 };
        Assert.True(flood.Activate(PlayerId.Player1));
        int id = flood.EnchantmentId;

        Assert.True(scope.Map.GlobalMagicControl!.ExecuteDispelEnchantment(PlayerId.Player2, enchantmentId: id));
        Assert.True(flood.Removed);
        Assert.Equal(1, flood.RestoreDays);
        Assert.False(flood.IsDisposed);

        Assert.False(scope.Map.GlobalMagicControl.ExecuteDispelEnchantment(PlayerId.Player2, enchantmentId: id));
        Assert.False(flood.IsDisposed);
        Assert.True(flood.Removed);
        Assert.Equal(1, flood.RestoreDays);
        Assert.Same(scope.Map.GlobalMagicControl.Enchantments, flood.Owner);
        Assert.Equal(1, scope.Map.GlobalMagicControl.Enchantments.Count);
    }

    [Fact]
    public void CityEnchantmentDispelledThroughCityEndsDisposedOnceAndOffEveryList()
    {
        using MapScope scope = new();
        MapLevel level = scope.AddGrid(3, 3);
        City city = scope.PlaceCity(level, x: 1, y: 1, player: PlayerId.Player1, name: "Haven");

        CountingCityEnchantment enchantment = new(null!)
        {
            Holder = EngineFixture.Engine,
            PlayerIndex = PlayerId.Player1,
            CityEnchantmentId = CityEnchantmentId.GoldRush,
            EnchantmentLocation = new MapCoordinate(1, 1, MapLevel: 0),
            EnchantmentManaUpkeep = 10
        };
        city.ActivateEnchantment(enchantment);

        Assert.False(enchantment.IsDisposed);
        Assert.Equal(0, enchantment.DisposeCount);
        Assert.NotNull(enchantment.Owner);
        Assert.Equal(1, scope.Map.GlobalMagicControl!.Enchantments.Count);
        Assert.True(city.Enchantments.Contains(CityEnchantmentId.GoldRush.ToFlag()));

        int id = enchantment.EnchantmentId;
        Assert.True(scope.Map.GlobalMagicControl.ExecuteDispelEnchantment(PlayerId.Player2, enchantmentId: id));

        Assert.True(enchantment.IsDisposed);
        Assert.Equal(1, enchantment.DisposeCount);
        Assert.Null(enchantment.Owner);
        Assert.Equal(0, scope.Map.GlobalMagicControl.Enchantments.Count);
        Assert.Equal(-1, scope.Map.GlobalMagicControl.IndexOfId(id));
        Assert.False(city.Enchantments.Contains(CityEnchantmentId.GoldRush.ToFlag()));
    }

    [Fact]
    public void MagicWindowRestoreRefreshesStaleGlobalEnchantmentList()
    {
        using UiHost host = new();
        using MapScope scope = new();
        scope.Map.SeatedPlayer = PlayerId.Player1;
        Player player = scope.Map.Players.GetPlayers(PlayerId.Player1)!;
        player.SetLeader(player.LeaderSetup);

        HatredEnchantment first = new(null!, holder: EngineFixture.Engine) { EnchantmentManaUpkeep = 10 };
        GlobalEnchantment second = new(null) { Holder = EngineFixture.Engine, Name = "Second", EnchantmentManaUpkeep = 5 };
        Assert.True(first.Activate(PlayerId.Player1));
        Assert.True(second.Activate(PlayerId.Player1));

        TaskBar.ShowMagicWindow(host.UI.MagicWindow);
        Assert.True(host.UI.MagicWindow.Window.Visible);
        Assert.Equal(2, host.UI.MagicWindow.GlobalEnchantmentList.Items.Count);

        host.UI.General.HideWindows();
        Assert.False(host.UI.MagicWindow.Window.Visible);
        Assert.True(scope.Map.GlobalMagicControl!.ExecuteDispelEnchantment(PlayerId.Player2, enchantmentId: first.EnchantmentId));
        Assert.True(first.IsDisposed);

        host.UI.General.ShowWindows();
        Assert.True(host.UI.MagicWindow.Window.Visible);
        Assert.Equal(1, host.UI.MagicWindow.GlobalEnchantmentList.Items.Count);
        GlobalEnchantment restoredAfterShow = Assert.IsType<GlobalEnchantment>(host.UI.MagicWindow.GlobalEnchantmentList.Items.Objects[0], exactMatch: false);
        Assert.Same(second, restoredAfterShow);
        Assert.False(restoredAfterShow.IsDisposed);

        GlobalEnchantment third = new(null) { Holder = EngineFixture.Engine, Name = "Third", EnchantmentManaUpkeep = 5 };
        Assert.True(third.Activate(PlayerId.Player1));
        MagicWindow.RefreshGlobalMagic(host.UI.MagicWindow);
        Assert.Equal(2, host.UI.MagicWindow.GlobalEnchantmentList.Items.Count);

        host.UI.General.HideWindows();
        Assert.False(host.UI.MagicWindow.Window.Visible);
        Assert.True(scope.Map.GlobalMagicControl.ExecuteDispelEnchantment(PlayerId.Player2, enchantmentId: second.EnchantmentId));
        Assert.True(second.IsDisposed);

        host.UI.General.ShowWindows();
        Assert.True(host.UI.MagicWindow.Window.Visible);
        Assert.Equal(1, host.UI.MagicWindow.GlobalEnchantmentList.Items.Count);
        GlobalEnchantment restoredAfterRestore = Assert.IsType<GlobalEnchantment>(host.UI.MagicWindow.GlobalEnchantmentList.Items.Objects[0], exactMatch: false);
        Assert.Same(third, restoredAfterRestore);
        Assert.False(restoredAfterRestore.IsDisposed);
    }

    [Fact]
    public void RealmWindowRestoreRefreshesStaleCityList()
    {
        using UiHost host = new();
        using MapScope scope = new();
        MapLevel level = scope.AddGrid(3, 3);
        Race race = new(scope.Map.Races) { Holder = EngineFixture.Engine, RaceIndex = 0 };
        race.SetPlayerRelationValue(PlayerId.Player1, value: 50);
        scope.Map.SeatedPlayer = PlayerId.Player1;
        City first = scope.PlaceCity(level, x: 0, y: 0, player: PlayerId.Player1, name: "First");
        City second = scope.PlaceCity(level, x: 2, y: 2, player: PlayerId.Player1, name: "Second");

        host.UI.RealmWindow.HeaderTabs.Selected = 1;
        host.UI.RealmWindow.UpdateOverview();
        host.UI.RealmWindow.Window.Visible = true;
        Assert.Equal(2, host.UI.RealmWindow.CityNameList.Items.Count);

        host.UI.General.HideWindows();
        Assert.False(host.UI.RealmWindow.Window.Visible);
        first.SetPlayer(null);
        first.Dispose();

        host.UI.General.ShowWindows();
        Assert.True(host.UI.RealmWindow.Window.Visible);
        Assert.Equal(1, host.UI.RealmWindow.CityNameList.Items.Count);
        Assert.Same(second, host.UI.RealmWindow.CityNameList.Items.Objects[0]);

        host.UI.General.HideWindows();
        Assert.False(host.UI.RealmWindow.Window.Visible);
        second.SetPlayer(null);
        second.Dispose();

        host.UI.General.ShowWindows();
        Assert.True(host.UI.RealmWindow.Window.Visible);
        Assert.Equal(0, host.UI.RealmWindow.CityNameList.Items.Count);
    }

    // AoWWinMan.pas HideWindows at 00455A34. RealmVisible stores the control window, and MagicVisible stores the unit window.
    [Fact]
    public void HideWindowsRecordsTheOriginalWindowFlags()
    {
        using UiHost host = new();
        host.UI.General.WindowsHidden = false;
        host.UI.ControlWindow.MainWindow.Visible = false;
        host.UI.RealmWindow.Window.Visible = true;
        host.UI.UnitWindow.MainWindow.Visible = false;
        host.UI.MagicWindow.Window.Visible = true;
        host.UI.General.HideWindows();
        Assert.False(host.UI.General.RealmVisible);
        Assert.False(host.UI.General.MagicVisible);
        Assert.True(host.UI.General.UnitVisible);
        Assert.True(host.UI.General.TargetVisible);
    }

    [Fact]
    public void AddRefAndReleaseThrowNotSupported()
    {
        GlobalEnchantment enchantment = new(null) { Holder = EngineFixture.Engine };
        _ = Assert.Throws<NotSupportedException>(() => enchantment.AddRef());
        _ = Assert.Throws<NotSupportedException>(() => enchantment.Release());
        enchantment.Dispose();
    }
}
