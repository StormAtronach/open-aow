using System.Globalization;
using System.Reflection;
using Aow.Engine.Nodes;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.UI.Windows;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using static Aow.Rtl.IntegerObjects;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 666. The disjunction window casts the highlighted enchantment after a sort and after an
/// enchantment ends. The production and city walks end when the shown place is missing
/// (deviations.md section 160).
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class Issue666WindowTests
{
    [Fact]
    public void ASortKeepsTheEnchantmentThatCastTakes()
    {
        using DisjunctionHost host = DisjunctionHost.Open();
        host.Dialog.SortEnchantmentClick();

        Assert.Equal("Sanctuary", host.Dialog.EnchantmentList.Items[0]);
        Assert.Equal("Anarchy", host.Dialog.EnchantmentList.Items[1]);
        AssertHeld(host, name: "Anarchy", id: host.Anarchy.EnchantmentId);
    }

    [Fact]
    public void AnOwnerSortKeepsTheEnchantmentThatCastTakes()
    {
        using DisjunctionHost host = DisjunctionHost.Open(owners: true);
        host.Dialog.SortClick();

        Assert.Equal("Sanctuary", host.Dialog.EnchantmentList.Items[0]);
        Assert.Equal("Anarchy", host.Dialog.EnchantmentList.Items[1]);
        AssertHeld(host, name: "Anarchy", id: host.Anarchy.EnchantmentId);
    }

    [Fact]
    public void EmulationKeepsTheHighlightOnTheIndex()
    {
        using EmulatedOriginalBugs emulation = new(true);
        using DisjunctionHost host = DisjunctionHost.Open();
        host.Dialog.SortEnchantmentClick();

        Assert.Equal("Sanctuary", host.Dialog.EnchantmentList.Items[host.Dialog.EnchantmentList.Selected]);
        Assert.Equal(host.Anarchy.EnchantmentId, host.Caster.EnchantmentId);
    }

    [Fact]
    public void AnotherEnchantmentEndingKeepsTheHeldRow()
    {
        using DisjunctionHost host = DisjunctionHost.Open();
        _ = host.Scope.Map.GlobalMagicControl.Enchantments.RemoveChild(host.Sanctuary);
        host.Scope.Map.GlobalMagicControl.Update();

        host.Dialog.RefreshWhileOpen();

        Assert.Equal(1, host.Dialog.EnchantmentList.Items.Count);
        AssertHeld(host, name: "Anarchy", id: host.Anarchy.EnchantmentId);
    }

    [Fact]
    public void TheHeldEnchantmentEndingClearsTheCast()
    {
        using DisjunctionHost host = DisjunctionHost.Open(casterInPlay: true);
        _ = host.Scope.Map.GlobalMagicControl.Enchantments.RemoveChild(host.Anarchy);
        host.Scope.Map.GlobalMagicControl.Update();

        host.Dialog.RefreshWhileOpen();

        Assert.Equal(-1, host.Dialog.EnchantmentList.Selected);
        Assert.Equal(-1, host.Dialog.OwnerList.Selected);
        Assert.Equal(-1, host.Caster.EnchantmentId);
        Assert.Null(host.Caster.SelectedEnchantment());
        if (host.Spells[SpellId.Disjunction] is not Spell spell)
        {
            throw new InvalidOperationException("Disjunction is missing.");
        }

        Assert.Equal(spell.GetCastingManaWithOriginalSlip().ToString(CultureInfo.InvariantCulture), host.Dialog.DisjunctionManaLabel.Text);
        Assert.DoesNotContain("-", host.Dialog.DisjunctionManaLabel.Text);
        string reason = "";
        Assert.False(host.Caster.CanCast(ref reason));
        Assert.Equal(DisjunctionSpellCaster.EnchantmentNoLongerActiveText, reason);
    }

    [Fact]
    public void EmulationKeepsTheMissingEnchantmentFormula()
    {
        using EmulatedOriginalBugs emulation = new(true);
        using DisjunctionHost host = DisjunctionHost.Open(casterInPlay: true);
        _ = host.Scope.Map.GlobalMagicControl.Enchantments.RemoveChild(host.Anarchy);
        host.Scope.Map.GlobalMagicControl.Update();

        host.Dialog.RefreshWhileOpen();
        host.Dialog.UpdateChance();

        Assert.Equal(0, host.Dialog.EnchantmentList.Selected);
        Assert.Contains("-", host.Dialog.DisjunctionManaLabel.Text);
        string reason = "kept";
        Assert.False(host.Caster.CanCast(ref reason));
        Assert.Equal("kept", reason);
    }

    [Fact]
    public void AGlobalMagicChangeRefreshesAnOpenDisjunctionWindow()
    {
        using DisjunctionHost host = DisjunctionHost.Open();
        MagicWindow magic = host.Ui.Add(new MagicWindow(host.Ui));
        typeof(MagicWindow).GetProperty(nameof(MagicWindow.Window))!.SetValue(magic, value: new Window(host.Owner) { Visible = false });
        MapEvents events = host.Ui.Add(new MapEvents(host.Ui));
        _ = host.Scope.Map.GlobalMagicControl.Enchantments.RemoveChild(host.Sanctuary);

        events.TheMapGlobalMagicChanged();

        Assert.Equal(1, host.Dialog.EnchantmentList.Items.Count);
        AssertHeld(host, name: "Anarchy", id: host.Anarchy.EnchantmentId);
    }

    [Fact]
    public void ProductionPreviousEndsWhenThePlaceIsMissing()
    {
        using PlaceHost host = PlaceHost.Open();
        ProductionPlace shown = host.Place(listed: false);
        ProductionPlace other = host.Place(listed: true);
        ProductionScreen screen = host.Production(shown);

        screen.PPrevClick();

        Assert.False(screen.Window.Visible);
        other.Dispose();
        shown.Dispose();
    }

    [Fact]
    public void ProductionNextEndsWhenTheListIsEmpty()
    {
        using PlaceHost host = PlaceHost.Open();
        ProductionPlace shown = host.Place(listed: false);
        ProductionScreen screen = host.Production(shown);

        screen.PNextClick();

        Assert.False(screen.Window.Visible);
        shown.Dispose();
    }

    [Fact]
    public void ProductionWalkStaysOnAListedPlace()
    {
        using PlaceHost host = PlaceHost.Open();
        ProductionPlace shown = host.Place(listed: true);
        ProductionScreen screen = host.Production(shown);

        screen.PPrevClick();
        screen.PNextClick();

        Assert.True(screen.Window.Visible);
        shown.Dispose();
    }

    [Fact]
    public void ACaptureClosesTheProductionWindow()
    {
        using PlaceHost host = PlaceHost.Open();
        host.AddGrid();
        ProductionPlace place = host.Place(listed: false);
        Resource resource = new(null) { Holder = EngineFixture.Engine };
        resource.TerrainList.SetTerrain(0, value: 1);
        IEngineAttachment.WalkAttachToEngine(resource, engine: EngineFixture.Engine);
        place.SetResource(resource);
        place.SetOwnerWithoutNotify(host.Scope.Map.MapContainer.GetMapLevel(0).GetField(0, 0));
        place.SetPlayer(PlayerId.Player1);
        ProductionScreen screen = host.Production(place);
        host.Scope.Map.StructureChanged += (_, args) =>
        {
            if (args.Structure is not null)
            {
                screen.PlaceChanged(args.Structure);
            }
        };

        place.SetPlayer(PlayerId.Player2);

        Assert.False(screen.Window.Visible);
        place.Dispose();
    }

    [Fact]
    public void AClickClosesAProductionWindowOfAnotherPlayer()
    {
        using PlaceHost host = PlaceHost.Open();
        ProductionPlace shown = host.Place(listed: true);
        ProductionScreen screen = host.Production(shown);
        shown.Player = PlayerId.Player2;

        screen.PPrevClick();

        Assert.False(screen.Window.Visible);
        shown.Dispose();
    }

    [Fact]
    public void AnUpdateClosesAProductionWindowOfAnotherPlayer()
    {
        using PlaceHost host = PlaceHost.Open();
        ProductionPlace shown = host.Place(listed: true);
        ProductionScreen screen = host.Production(shown);
        screen.PPrevClick();
        Assert.True(screen.Window.Visible);
        shown.Player = PlayerId.Player2;

        UpdateWindow(screen.Window);

        Assert.False(screen.Window.Visible);
        shown.Dispose();
    }

    [Fact]
    public void CityPreviousEndsWhenTheCityIsMissing()
    {
        using PlaceHost host = PlaceHost.Open();
        City shown = host.City(listed: false);
        ProductionPlace other = host.Place(listed: true);
        CityScreen screen = host.Cities(shown);

        screen.PPrevClick();

        Assert.False(screen.Window.Visible);
        other.Dispose();
        shown.Dispose();
    }

    [Fact]
    public void CityNextEndsWhenTheListIsEmpty()
    {
        using PlaceHost host = PlaceHost.Open();
        City shown = host.City(listed: false);
        CityScreen screen = host.Cities(shown);

        screen.PNextClick();

        Assert.False(screen.Window.Visible);
        shown.Dispose();
    }

    [Fact]
    public void CityWalkStaysOnAListedCity()
    {
        using PlaceHost host = PlaceHost.Open();
        City shown = host.City(listed: true);
        CityScreen screen = host.Cities(shown);

        screen.PPrevClick();
        screen.PNextClick();

        Assert.True(screen.Window.Visible);
        shown.Dispose();
    }

    private static void AssertHeld(DisjunctionHost host, string name, int id)
    {
        int selected = host.Dialog.EnchantmentList.Selected;
        Assert.Equal(name, host.Dialog.EnchantmentList.Items[selected]);
        Assert.Equal(id, ObjectToInt(host.Dialog.EnchantmentList.Items.Objects[selected]));
        Assert.Equal(id, host.Caster.EnchantmentId);
    }

    private static void UpdateWindow(BaseWindow window)
    {
        window.Valid = true;
        window.Sized = true;
        window.Aligned = true;
        window.Update();
    }

    private static void SetField(object target, string name, object? value)
    {
        FieldInfo field = target.GetType().GetField(name, bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"The field {name} is missing.");
        field.SetValue(target, value);
    }

    private sealed class DisjunctionHost : IDisposable
    {
        private readonly Disjunction? _added;
        private bool _disposed;

        private DisjunctionHost(bool owners, bool casterInPlay)
        {
            Scope = new UnitMapScope();
            AddPlayers(Scope.Map);
            Scope.Map.SeatedPlayer = PlayerId.Player1;
            if (owners)
            {
                Scope.Map.Players.GetPlayers(PlayerId.Independent).Leader = new Leader(null) { Holder = EngineFixture.Engine, HeroName = "Amy" };
                Scope.Map.Players.GetPlayers(PlayerId.Player2).Leader = new Leader(null) { Holder = EngineFixture.Engine, HeroName = "Zara" };
            }

            Anarchy = AddEnchantment(Scope.Map, name: "Anarchy", id: 1, player: PlayerId.Player2);
            Sanctuary = AddEnchantment(Scope.Map, name: "Sanctuary", id: 2, player: owners ? PlayerId.Independent : PlayerId.Player2);
            int source = 42;
            if (casterInPlay)
            {
                _ = Scope.Register(new Hero(null)
                {
                    Holder = EngineFixture.Engine,
                    UnitId = source,
                    Player = PlayerId.Player1,
                    HeroName = "caster",
                    HeroResource = new HeroResource(null) { Holder = EngineFixture.Engine },
                });
            }

            Caster = new DisjunctionSpellCaster(null) { Holder = EngineFixture.Engine, CasterSourceId = source };
            Ui = new UIContext(EngineFixture.Engine);
            Owner = new Component();
            General general = Ui.Add(new General(Ui));
            general.Manager = new WindowManager(Owner);
            Dialog = Ui.Add(new DisjunctionDialog(Ui));
            DialogControls.Fill(Dialog, Owner);
            Spells = EngineFixture.Engine.GamePack.SpellControl;
            if (Spells[SpellId.Disjunction] is null)
            {
                _added = new Disjunction(null, holder: EngineFixture.Engine);
                Spells.RegisterSpell(_added);
            }

            Dialog.Execute(Caster);
        }

        internal UnitMapScope Scope { get; }
        internal UIContext Ui { get; }
        internal Component Owner { get; }
        internal DisjunctionDialog Dialog { get; }
        internal DisjunctionSpellCaster Caster { get; }
        internal SpellControl Spells { get; }
        internal GlobalEnchantment Anarchy { get; }
        internal GlobalEnchantment Sanctuary { get; }

        internal static DisjunctionHost Open(bool owners = false, bool casterInPlay = false) => new(owners, casterInPlay: casterInPlay);

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_added is not null)
            {
                Spells.UnregisterSpell(_added);
            }

            Ui.Dispose();
            Owner.Dispose();
            Scope.Dispose();
        }
    }

    private sealed class PlaceHost : IDisposable
    {
        private bool _disposed;

        private PlaceHost()
        {
            Scope = new UnitMapScope();
            AddPlayers(Scope.Map);
            Scope.Map.SeatedPlayer = PlayerId.Player1;
            Scope.Map.Day = 0;
            Ui = new UIContext(EngineFixture.Engine);
            Owner = new Component();
        }

        internal UnitMapScope Scope { get; }
        internal UIContext Ui { get; }
        internal Component Owner { get; }

        internal static PlaceHost Open() => new();

        internal ProductionPlace Place(bool listed)
        {
            ProductionPlace place = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
            if (listed)
            {
                _ = Scope.Map.Players.GetPlayers(PlayerId.Player1).Structures.AddChild(place);
            }

            return place;
        }

        internal City City(bool listed)
        {
            City city = new(null, holder: EngineFixture.Engine) { Player = PlayerId.Player1 };
            if (listed)
            {
                _ = Scope.Map.Players.GetPlayers(PlayerId.Player1).Structures.AddChild(city);
            }

            return city;
        }

        internal ProductionScreen Production(ProductionPlace place)
        {
            ProductionScreen screen = Ui.Add(new ProductionScreen(Ui));
            DialogControls.Fill(screen, Owner);
            SetField(screen, name: "_place", value: place);
            screen.Window.Visible = true;
            return screen;
        }

        internal CityScreen Cities(City city)
        {
            CityScreen screen = Ui.Add(new CityScreen(Ui));
            DialogControls.Fill(screen, Owner);
            SetField(screen, name: "_city", value: city);
            screen.Window.Visible = true;
            return screen;
        }

        internal void AddGrid()
        {
            StrategicMap map = Scope.Map;
            MapContainer container = new(map) { Holder = EngineFixture.Engine, Map = map };
            map.MapContainer = container;
            EngineFixture.Engine.ActivateEngineObject(container);
            MapLevel level = new(container) { Holder = EngineFixture.Engine, HexLevel = 0 };
            level.CreateMapFieldList(2, 2);
            container.Width = 2;
            container.Height = 2;
            container.LevelCount = 1;
            EngineFixture.Engine.ActivateEngineObject(level);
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
        }
    }

    private static void AddPlayers(StrategicMap map)
    {
        _ = new Player(map.Players) { PlayerIndex = PlayerId.Independent };
        _ = new Player(map.Players) { PlayerIndex = PlayerId.Player1, PlayerType = PlayerType.Human };
        _ = new Player(map.Players) { PlayerIndex = PlayerId.Player2, PlayerType = PlayerType.Cpu1 };
    }

    private static GlobalEnchantment AddEnchantment(StrategicMap map, string name, int id, PlayerId player)
    {
        GlobalEnchantment enchantment = new(null)
        {
            Holder = EngineFixture.Engine,
            Name = name,
            EnchantmentId = id,
            PlayerIndex = player,
            DispelMana = 100,
        };
        _ = map.GlobalMagicControl.Enchantments.AddChild(enchantment);
        return enchantment;
    }
}
