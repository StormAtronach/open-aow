using Aow.Game.Audio;
using Aow.Game.Draw.Animations;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Abilities.Passive;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.UI.Windows;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Hexes;
using Aow.Game.World.Map;
using Aow.Game.World.Terrain;
using HolySummonings = Aow.Game.Magic.Spells.HolySummonings;
using UnholySummonings = Aow.Game.Magic.Spells.UnholySummonings;

namespace Aow.Game.Tests;

// Object casts that throw where the original unchecked cast kept running.
[Collection("Engine")]
[EngineState]
public sealed class ObjectCastCrashTests
{
    private sealed class MapScope : IDisposable
    {
        private readonly IDisposable _previousScope = EngineFixture.UseMap(EngineFixture.Engine.StrategicMapOrNull);

        public MapScope()
        {
            Map = new StrategicMap(null, holder: EngineFixture.Engine);
            MapContainer container = new(null) { Holder = EngineFixture.Engine };
            MapLevel level = new(container);
            level.CreateMapFieldList(1, 1);
            container.Map = Map;
            Map.MapContainer = container;
            Field = container.GetField(0, 0, 0);
            EngineFixture.SetMap(Map);
        }

        public StrategicMap Map { get; }

        public MapField Field { get; }

        public void Dispose() => _previousScope.Dispose();
    }

    private sealed class MasteryUnit : Troop
    {
        public MasteryUnit() : base(null) => Holder = EngineFixture.Engine;

        public override bool ExpandAbility(AbilityId abilityId)
        {
            UnitEnchantmentAbilityData data = new(null)
            {
                Holder = EngineFixture.Engine,
                EnchantmentAbilityId = (ushort)abilityId.Value,
                Enchantment = new UnitEnchantment(null)
                {
                    Holder = EngineFixture.Engine,
                    Upkeep = 5,
                    Source = -3
                }
            };
            AddAbilityData(data);
            return true;
        }
    }

    private sealed class RecordingRelationWindow(UIContext ui) : RelationWindow(ui)
    {
        public int ShownPlayer { get; private set; } = -2;

        public int ShowCount { get; private set; }

        public override void ShowPlayerActions(PlayerId? player)
        {
            ShowCount += 1;
            ShownPlayer = PlayerIdExtensions.ToOriginal(player);
        }
    }

    private sealed class ListedTerrain(MapObjectResourceList list) : TerrainMapObject(null)
    {
        public MapObjectResourceList Resources { get; } = list;

        public bool Destroyed { get; private set; }

        public override MapObjectResourceList GetResourceList(GameEngine engine) => Resources;

        public override void Dispose() => Destroyed = true;
    }

    private static void Own(MapObject sprite, MapField field)
    {
        sprite.SetResourceWithoutOverrides(new MapObjectResource(null) { Holder = EngineFixture.Engine });
        sprite.Owner = field;
    }

    private static Animation AnimationAtOrigin()
    {
        Animation animation = new(null)
        {
            Holder = EngineFixture.Engine,
            Location = new MapCoordinate(0, 0, 0)
        };
        return animation;
    }

    [Fact]
    public void SummonFrameClearsTheModeFromTheField()
    {
        using MapScope scope = new();
        Animation animation = AnimationAtOrigin();

        HolyGround holy = new(null) { Holder = EngineFixture.Engine };
        Own(holy, scope.Field);
        holy.Mode = HolySummonings.Summoning;
        holy.NewFrameSummonAnimation(animation, frameCounter: 8);
        Assert.True(holy.Mode.Contains(HolySummonings.Summoning));
        holy.NewFrameSummonAnimation(animation, frameCounter: 9);
        Assert.False(holy.Mode.Contains(HolySummonings.Summoning));

        UnholyGround unholy = new(null) { Holder = EngineFixture.Engine };
        Own(unholy, scope.Field);
        unholy.Mode = UnholySummonings.Summoning;
        unholy.NewFrameSummonAnimation(animation, frameCounter: 8);
        Assert.True(unholy.Mode.Contains(UnholySummonings.Summoning));
        unholy.NewFrameSummonAnimation(animation, frameCounter: 9);
        Assert.False(unholy.Mode.Contains(UnholySummonings.Summoning));

        PoisonPlant plant = new(null) { Holder = EngineFixture.Engine };
        Own(plant, scope.Field);
        plant.PlantStatus = PoisonPlantStatuses.Summoning;
        plant.NewFrameSummonAnimation(animation, frameCounter: 8);
        Assert.True(plant.PlantStatus.Contains(PoisonPlantStatuses.Summoning));
        plant.NewFrameSummonAnimation(animation, frameCounter: 9);
        Assert.False(plant.PlantStatus.Contains(PoisonPlantStatuses.Summoning));

        RaisedMountain mountain = new(null) { Holder = EngineFixture.Engine };
        Own(mountain, scope.Field);
        mountain.Mode = RaisedMountainModes.Raising;
        mountain.NewFrameRaiseTerrainAnimation(animation, frameCounter: 8);
        Assert.True(mountain.Mode.Contains(RaisedMountainModes.Raising));
        mountain.NewFrameRaiseTerrainAnimation(animation, frameCounter: 9);
        Assert.False(mountain.Mode.Contains(RaisedMountainModes.Raising));
    }

    [Fact]
    public void MasterySettersWriteUpkeepSourceAndResistance()
    {
        SpellControl control = EngineFixture.Engine.GamePack.SpellControl;
        bool addedStoneSkin = control.FindSpell(SpellId.StoneSkin) is null;
        bool addedBless = control.FindSpell(SpellId.Bless) is null;
        if (addedStoneSkin)
        {
            control.RegisterSpell(new StoneSkin(null, holder: EngineFixture.Engine));
        }

        if (addedBless)
        {
            control.RegisterSpell(new Bless(null, holder: EngineFixture.Engine));
        }

        try
        {
            MasteryUnit unit = new();
            unit.SetEarthMasteryStoneSkin();
            unit.SetFireMasteryProtection();
            unit.SetLifeMasteryBlessing();

            UnitEnchantment? earth = ((UnitEnchantmentAbilityData)unit.GetAbilityData(AbilityId.StoneSkin)!).Enchantment;
            UnitEnchantment? fire = ((UnitEnchantmentAbilityData)unit.GetAbilityData(AbilityId.FireProtectionEnchantment)!).Enchantment;
            UnitEnchantment? life = ((UnitEnchantmentAbilityData)unit.GetAbilityData(AbilityId.Blessed)!).Enchantment;
            Assert.Equal(0, earth.Upkeep);
            Assert.Equal(-2, earth.Source);
            Assert.Equal(3, earth.DispelResistance);
            Assert.Equal(0, fire.Upkeep);
            Assert.Equal(-2, fire.Source);
            Assert.Equal(7, fire.DispelResistance);
            Assert.Equal(0, life.Upkeep);
            Assert.Equal(-2, life.Source);
            Assert.Equal(3, life.DispelResistance);
        }
        finally
        {
            if (addedStoneSkin && control.FindSpell(SpellId.StoneSkin) is not null)
            {
                control.UnregisterSpellId(SpellId.StoneSkin);
            }

            if (addedBless && control.FindSpell(SpellId.Bless) is not null)
            {
                control.UnregisterSpellId(SpellId.Bless);
            }
        }
    }

    [Fact]
    public void TerrainScanSkipsANonTerrainResource()
    {
        int seed = EngineFixture.Engine.Random.Seed;
        try
        {
            MapObjectResourceList list = new(null) { Holder = EngineFixture.Engine };
            _ = list.AddChild(new MapObjectResource(null) { Holder = EngineFixture.Engine });
            TerrainMapObjectResource match = new(null)
            {
                Holder = EngineFixture.Engine,
                TerrainType = 4,
                DecorationType = 2
            };
            _ = list.AddChild(match);

            TerrainMapObjectResource resource = new(null)
            {
                Holder = EngineFixture.Engine,
                TerrainType = 4,
                DecorationType = 9
            };
            ListedTerrain finder = new(list);
            finder.SetResourceWithoutOverrides(resource);
            Assert.Same(match, finder.FindDecorationResource(2));

            MapObjectResourceList clearing = new(null) { Holder = EngineFixture.Engine };
            _ = clearing.AddChild(new MapObjectResource(null) { Holder = EngineFixture.Engine });
            TerrainMapObjectResource wide = new(null) { Holder = EngineFixture.Engine };
            wide.TerrainList.SetTerrain(0, value: 1);
            wide.TerrainList.SetTerrain(1, value: 1);
            ListedTerrain terrain = new(clearing);
            terrain.SetResourceWithoutOverrides(wide);
            terrain.ClearTerrain(null, hexNumber: 0);
            Assert.True(terrain.Destroyed);
        }
        finally
        {
            EngineFixture.Engine.Random.Seed = seed;
        }
    }

    [Fact]
    public void ShowRelationsSkipsAnImageAndChecksABox()
    {
        using MapScope scope = new();
        SoundSystem? previousSound = AudioHost.SoundSystem;
        try
        {
            AudioHost.SoundSystem = null;
            UIContext ui = new(EngineFixture.Engine);
            ui.Add(new General(ui)).Manager = new WindowManager(null);
            RecordingRelationWindow window = new(ui)
            {
                Player1Image = new Image(null),
                Player2Image = new Image(null),
                Player3Image = new Image(null),
                Player4Image = new Image(null),
                Player5Image = new Image(null),
                Player6Image = new Image(null),
                Player7Image = new Image(null),
                Player8Image = new Image(null),
                Player9Image = new Image(null),
                Player10Image = new Image(null),
                Player11Image = new Image(null),
                Player12Image = new Image(null),
                Race1Image = new Image(null),
                Race2Image = new Image(null),
                Race3Image = new Image(null),
                Race4Image = new Image(null),
                Race5Image = new Image(null),
                Race6Image = new Image(null),
                Race7Image = new Image(null),
                Race8Image = new Image(null),
                Race9Image = new Image(null),
                Race10Image = new Image(null),
                Race11Image = new Image(null),
                Race12Image = new Image(null),
                Player1CheckBox = new CheckBox(null),
                Player2CheckBox = new CheckBox(null),
                Player3CheckBox = new CheckBox(null),
                Player4CheckBox = new CheckBox(null),
                Player5CheckBox = new CheckBox(null),
                Player6CheckBox = new CheckBox(null),
                Player7CheckBox = new CheckBox(null),
                Player8CheckBox = new CheckBox(null),
                Player9CheckBox = new CheckBox(null),
                Player10CheckBox = new CheckBox(null),
                Player11CheckBox = new CheckBox(null),
                Player12CheckBox = new CheckBox(null),
                Race1CheckBox = new CheckBox(null),
                Race2CheckBox = new CheckBox(null),
                Race3CheckBox = new CheckBox(null),
                Race4CheckBox = new CheckBox(null),
                Race5CheckBox = new CheckBox(null),
                Race6CheckBox = new CheckBox(null),
                Race7CheckBox = new CheckBox(null),
                Race8CheckBox = new CheckBox(null),
                Race9CheckBox = new CheckBox(null),
                Race10CheckBox = new CheckBox(null),
                Race11CheckBox = new CheckBox(null),
                Race12CheckBox = new CheckBox(null),
                MainWindow = new Window(null),
                RelationPanel = new Panel(null),
                PlayerGlow = new Image(null),
                NewActionPanel = new Panel(null),
                IncomingPanel = new Panel(null),
                MessageEditPanel = new Panel(null),
                SendBribePanel = new Panel(null),
                ReceivedMessagePanel = new Panel(null),
                IncomingInfoPanel = new Panel(null),
                // The control stands alone, without an owner.
                ActionsList = new ListBox<DiplomaticAction>(null!),
                SendMessageMemo = new Memo(null),
                IncomingMemo = new Memo(null),
                SelectActionButton = new Button(null)
            };
            window.RelationWindowCreate();

            window.ShowRelations(PlayerId.Independent);
            Assert.False(window.Race12Image.Checked);
            Assert.False(window.Player1CheckBox.Checked);
            Assert.Equal(0, window.ShowCount);

            window.ShowRelations(PlayerId.Player1);
            Assert.False(window.Race12Image.Checked);
            Assert.True(window.Player1CheckBox.Checked);
            Assert.False(window.RelationPanel.Aligned);
            Assert.False(window.MainWindow.IsDrawn);
            Assert.Equal(0, window.ShowCount);

            Player? player = scope.Map.Players.GetPlayers(1);
            player.PlayerIndex = PlayerId.Player1;
            player.Status = PlayerStatus.Playing;
            scope.Map.SeatedPlayer = PlayerId.Player1;
            window.ShowRelations(PlayerId.Player1);
            Assert.Equal(1, window.ShowCount);
            Assert.Equal(1, window.ShownPlayer);
            Assert.True(window.Player1CheckBox.Checked);
            Assert.False(window.Race12Image.Checked);
        }
        finally
        {
            AudioHost.SoundSystem = previousSound;
        }
    }

    // The original refreshes the overlay of the previous field's owner read as a field. A sprite's
    // owner is always a field and a field's owner a level, so nothing is refreshed (issue 158).
    [Fact]
    public void PlaceHexRefreshesNoFieldThroughThePreviousFieldsLevel()
    {
        using MapScope scope = new();
        MapLevel level = scope.Field.Owner;
        MapField marker = new(level)
        {
            HexX = 20,
            HexY = 20,
            OverlayType = OverlayType.Road
        };
        HexBridge bridge = new(marker);
        bridge.SetResourceWithoutOverrides(new MapObjectResource(null) { Holder = EngineFixture.Engine });
        Assert.False(bridge.PlaceHex(scope.Map.MapContainer, 0, 0, 0));
        Assert.Same(scope.Field, bridge.Owner);
        Assert.Equal(4, actual: marker.OverlayType.ToOriginal());
    }

    [Fact]
    public void MasteryGuardianDefaultsNeedNoSummonedSpell()
    {
        // MasterySpellCast and TSummonSpell read these through GetSpell(155), which has no spell.
        Assert.Null(EngineFixture.Engine.GamePack.SpellControl.FindSpell(SpellId.FromInt32(155)));
        Unit unit = new(null)
        {
            Holder = EngineFixture.Engine,
            UnitResource = new UnitResource(null) { Holder = EngineFixture.Engine, Level = 2 }
        };
        Assert.Equal(6, SummonedAbility.GetDefaultManaUpkeep(unit));
        Assert.Equal(5, SummonedAbility.GetDefaultDispelResistance(unit));
        Assert.Equal(5, new SummonSyron(null, holder: EngineFixture.Engine).GetDispelResistance(unit));
        Assert.Equal(0, SummonedAbility.GetDefaultManaUpkeep(new MasteryUnit()));
    }

    [Fact]
    public void MovingAPlacedBridgeSkipsTheLevelOverlay()
    {
        IDisposable previousScope = EngineFixture.UseMap(EngineFixture.Engine.StrategicMapOrNull);
        try
        {
            StrategicMap map = new(null, holder: EngineFixture.Engine);
            MapContainer container = new(null) { Holder = EngineFixture.Engine };
            MapLevel level = new(container);
            level.CreateMapFieldList(2, 1);
            container.Map = map;
            map.MapContainer = container;
            EngineFixture.SetMap(map);
            MapField first = container.GetField(0, 0, 0);
            MapField second = container.GetField(1, 0, 0);
            Bridge bridge = new(null) { Holder = EngineFixture.Engine };
            bridge.SetResourceWithoutOverrides(new Bridge.Resource(null) { Holder = EngineFixture.Engine });
            Assert.True(bridge.PlaceHex(container, 0, 0, 0));
            Assert.Same(first, bridge.Owner);
            Assert.True(bridge.PlaceHex(container, 1, 0, 0));
            Assert.Same(second, bridge.Owner);
            Assert.Same(level, first.Owner);
        }
        finally
        {
            previousScope.Dispose();
        }
    }
}
