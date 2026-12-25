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
using Aow.Game.World;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using static Aow.Rtl.IntegerObjects;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 666. A list action follows its row after a sort and after a rebuild. Debug Mode keeps
/// another player's production window and city window open. Previous and Next end, and with three
/// places they walk in list order (deviations.md section 160).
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

    [Fact]
    public void DebugModeKeepsAnotherPlayersProductionWindowOpen()
    {
        using PlaceHost host = PlaceHost.Open();
        ProductionPlace shown = host.Place(listed: true);
        ProductionScreen screen = host.Production(shown);
        screen.PPrevClick();
        Assert.True(screen.Window.Visible);
        bool previousDebug = EngineFixture.Engine.Debug;
        EngineFixture.Engine.Debug = true;
        try
        {
            shown.Player = PlayerId.Player2;
            _ = host.Scope.Map.Players.GetPlayers(PlayerId.Player1).Structures.RemoveChild(shown);

            UpdateWindow(screen.Window);

            Assert.True(screen.Window.Visible);
            screen.PPrevClick();
            Assert.False(screen.Window.Visible);
            screen.Window.Visible = true;
            screen.PNextClick();
            Assert.False(screen.Window.Visible);
        }
        finally
        {
            EngineFixture.Engine.Debug = previousDebug;
            shown.Dispose();
        }
    }

    [Fact]
    public void DebugModeKeepsAnotherPlayersCityWindowOpen()
    {
        using PlaceHost host = PlaceHost.Open();
        City shown = host.City(listed: true);
        CityScreen screen = host.Cities(shown);
        screen.PPrevClick();
        Assert.True(screen.Window.Visible);
        bool previousDebug = EngineFixture.Engine.Debug;
        EngineFixture.Engine.Debug = true;
        try
        {
            shown.Player = PlayerId.Player2;
            _ = host.Scope.Map.Players.GetPlayers(PlayerId.Player1).Structures.RemoveChild(shown);

            UpdateWindow(screen.Window);

            Assert.True(screen.Window.Visible);
            screen.PPrevClick();
            Assert.False(screen.Window.Visible);
            screen.Window.Visible = true;
            screen.PNextClick();
            Assert.False(screen.Window.Visible);
        }
        finally
        {
            EngineFixture.Engine.Debug = previousDebug;
            shown.Dispose();
        }
    }

    [Fact]
    public void AMigrationSortKeepsTheRaceTheTextDescribes()
    {
        using PlaceHost host = PlaceHost.Open();
        City city = host.City(listed: true);
        SetCityRace(city, race: 0);
        CityScreen screen = host.Cities(city);
        AddMigration(screen, race: 1, time: 1);
        AddMigration(screen, race: 2, time: 9);
        screen.SelectMigration(0);

        screen.SortMigrationTurnsClick();

        MigrationItem selected = screen.MigrationRaceList.Items.Objects[screen.MigrationRaceList.Selected]!;
        Assert.Equal(1, selected.Race);
        Assert.Equal(selected.Time.ToString(CultureInfo.InvariantCulture), screen.MigrateTurnsLabel.Text);
        Assert.True(screen.CityButton1.Visible);
        city.Dispose();
    }

    [Fact]
    public void AMigrationSortClearsARaceThatIsGone()
    {
        using PlaceHost host = PlaceHost.Open();
        City city = host.City(listed: true);
        SetCityRace(city, race: 0);
        CityScreen screen = host.Cities(city);
        AddMigration(screen, race: 1, time: 1);
        AddMigration(screen, race: 2, time: 9);
        screen.SelectMigration(0);
        screen.MigrationRaceList.Items.Delete(0);
        screen.MigrationTurnsList.Items.Delete(0);
        screen.MigrationRelationList.Items.Delete(0);

        screen.SortMigrationTurnsClick();

        Assert.Equal(-1, screen.MigrationRaceList.Selected);
        Assert.False(screen.CityButton1.Visible);
        Assert.Equal("", screen.MigrateInfoLabel.Text);
        city.Dispose();
    }

    [Fact]
    public void AnEnchantmentSortKeepsTheRowDispelTakes()
    {
        using MagicHost host = MagicHost.Open();
        Enchantment low = host.AddEnchantment(upkeep: 1);
        Enchantment high = host.AddEnchantment(upkeep: 9);
        MagicWindow.RefreshMagicWindow(host.Window);
        int lowIndex = IndexOf(host.Window.EnchantmentList, held: low);
        host.Window.SelectEnchantment(lowIndex);
        host.Window.UpkeepSortBtnClick();

        int selected = host.Window.EnchantmentList.Selected;
        Assert.Same(low, host.Window.EnchantmentList.Items.Objects[selected]);
        Assert.Equal(expected: low.Upkeep.ToString(CultureInfo.InvariantCulture), actual: host.Window.UpkeepList.Items[host.Window.UpkeepList.Selected]);
        Assert.Equal(expected: selected, actual: host.Window.BindingList.Selected);
        Assert.True(host.Window.DispelButton.Visible);
    }

    [Fact]
    public void AGlobalSortKeepsTheDispelButtonWithTheEnchantment()
    {
        using MagicHost host = MagicHost.Open();
        GlobalEnchantment mine = AddGlobal(host, name: "Sanctuary", id: 2, player: PlayerId.Player1);
        GlobalEnchantment theirs = AddGlobal(host, name: "Anarchy", id: 1, player: PlayerId.Player2);
        _ = host.Window.GlobalEnchantmentList.Items.AddObject("Anarchy", item: theirs);
        _ = host.Window.GlobalNameList.Items.Add("Zara");
        _ = host.Window.GlobalUpkeepList.Items.Add("1");
        _ = host.Window.GlobalEnchantmentList.Items.AddObject("Sanctuary", item: mine);
        _ = host.Window.GlobalNameList.Items.Add("Amy");
        _ = host.Window.GlobalUpkeepList.Items.Add("2");
        host.Window.SelectGlobalEnchantment(1);

        host.Window.GlobalEnchantmentSortBtnClick();

        GlobalEnchantment selected = host.Window.GlobalEnchantmentList.Items.Objects[host.Window.GlobalEnchantmentList.Selected]!;
        string reason = "";
        Assert.Same(mine, selected);
        Assert.Equal(expected: selected.CanRemove(PlayerId.Player1, reason: ref reason), actual: host.Window.GlobalDispelButton.Visible);
    }

    [Fact]
    public void ARebuiltEnchantmentListClearsAGoneRow()
    {
        using MagicHost host = MagicHost.Open();
        Enchantment low = host.AddEnchantment(upkeep: 1);
        _ = host.AddEnchantment(upkeep: 9);
        MagicWindow.RefreshMagicWindow(host.Window);
        host.Window.SelectEnchantment(IndexOf(host.Window.EnchantmentList, held: low));
        _ = host.Scope.Map.Players.GetPlayers(PlayerId.Player1).MagicControl.Enchantments.RemoveChild(low);

        MagicWindow.RefreshMagicWindow(host.Window);

        Assert.Equal(-1, host.Window.EnchantmentList.Selected);
        Assert.False(host.Window.DispelButton.Visible);
    }

    [Fact]
    public void APowerSortKeepsTheSource()
    {
        using MagicHost host = MagicHost.Open();
        NamedPower low = new(name: "Amy", power: 1);
        NamedPower high = new(name: "Zara", power: 9);
        _ = host.Window.PowerSourceList.Items.AddObject(low.Name(), item: low);
        _ = host.Window.PowerValueList.Items.Add("1");
        _ = host.Window.PowerSourceList.Items.AddObject(high.Name(), item: high);
        _ = host.Window.PowerValueList.Items.Add("9");
        host.Window.SelectPowerSource(0);

        host.Window.PowerValueSortBtnClick();
        host.Window.PowerValueSortBtnClick();

        Assert.Same(low, host.Window.PowerSourceList.Items.Objects[host.Window.PowerSourceList.Selected]);
    }

    [Fact]
    public void ARebuiltPowerListClearsAGoneSource()
    {
        using MagicHost host = MagicHost.Open();
        NamedPower low = new(name: "Amy", power: 1);
        NamedPower high = new(name: "Zara", power: 9);
        _ = host.Magic.PowerSources.AddChild(low);
        _ = host.Magic.PowerSources.AddChild(high);
        MagicWindow.RefreshMagicWindow(host.Window);
        host.Window.SelectPowerSource(IndexOf(host.Window.PowerSourceList, held: low));
        _ = host.Magic.PowerSources.RemoveChild(low);

        MagicWindow.RefreshMagicWindow(host.Window);

        Assert.Equal(-1, host.Window.PowerSourceList.Selected);
        Assert.Equal(-1, host.Window.PowerValueList.Selected);
    }

    [Fact]
    public void ASortScrollsTheHeldEnchantmentIntoView()
    {
        using DisjunctionHost host = DisjunctionHost.Open();
        host.Dialog.EnchantmentList.VisibleRows = 1;
        host.Dialog.OwnerList.VisibleRows = 1;
        host.Dialog.EnchantmentList.ListOffset = 0;
        host.Dialog.OwnerList.ListOffset = 0;

        host.Dialog.SortEnchantmentClick();

        int selected = host.Dialog.EnchantmentList.Selected;
        Assert.Equal("Anarchy", host.Dialog.EnchantmentList.Items[selected]);
        Assert.InRange(selected, low: host.Dialog.EnchantmentList.ListOffset, high: host.Dialog.EnchantmentList.ListOffset + host.Dialog.EnchantmentList.VisibleRows - 1);
        Assert.Equal(expected: host.Dialog.EnchantmentList.ListOffset, actual: host.Dialog.OwnerList.ListOffset);
    }

    [Fact]
    public void PreviousAndNextWalkThreePlacesInOrder()
    {
        using PlaceHost host = PlaceHost.Open();
        host.AddGeneral();
        host.AddGrid(width: 6, height: 6);
        ProductionPlace first = host.PlaceOnGrid(2, 2);
        ProductionPlace second = host.PlaceOnGrid(3, 2);
        ProductionPlace third = host.PlaceOnGrid(2, 3);
        ProductionScreen screen = host.Production(first);
        screen.ProductionScreenCreate();

        screen.PNextClick();
        Assert.Same(second, ShownPlace(screen));
        screen.PNextClick();
        Assert.Same(third, ShownPlace(screen));
        screen.PNextClick();
        Assert.Same(first, ShownPlace(screen));
        screen.PPrevClick();
        Assert.Same(third, ShownPlace(screen));
        screen.PPrevClick();
        Assert.Same(second, ShownPlace(screen));
        screen.PPrevClick();
        Assert.Same(first, ShownPlace(screen));
    }

    [Fact]
    public void ACityChangeKeepsTheMigrateButtonOnTheSecondRace()
    {
        using PlaceHost host = PlaceHost.Open();
        City city = host.City(listed: true);
        SetCityRace(city, race: 0);
        CityScreen screen = host.Cities(city);
        AddMigration(screen, race: 1, time: 1);
        AddMigration(screen, race: 2, time: 9);
        screen.SelectAction(CityAction.Migrate);
        screen.SelectMigration(1);
        string text = screen.MigrateInfoLabel.Text;
        string turns = screen.MigrateTurnsLabel.Text;

        // UpdateInfo orders the list, then tells SelectAction that this call is a rebuild.
        screen.SortMigration();
        screen.SelectAction(CityAction.Migrate, rebuilding: true);

        MigrationItem selected = screen.MigrationRaceList.Items.Objects[screen.MigrationRaceList.Selected]!;
        Assert.Equal(expected: 2, actual: selected.Race);
        Assert.Equal(expected: 1, actual: screen.MigrationRaceList.Selected);
        Assert.Equal(expected: text, actual: screen.MigrateInfoLabel.Text);
        Assert.Equal(expected: turns, actual: screen.MigrateTurnsLabel.Text);
        Assert.True(screen.CityButton1.Visible);
        Assert.Equal(expected: "Migrate", actual: screen.CityButton1.Text);
        city.Dispose();
    }

    [Fact]
    public void AMigrateOrderThenTheMigrateBoxChoosesTheFirstRace()
    {
        using PlaceHost host = PlaceHost.Open();
        City city = host.City(listed: true);
        SetCityRace(city, race: 0);
        CityScreen screen = host.Cities(city);
        AddMigration(screen, race: 1, time: 1);
        AddMigration(screen, race: 2, time: 9);
        screen.SelectAction(CityAction.Migrate);
        screen.SelectMigration(1);
        _ = new ProductionItem(city.Production.Queue) { Order = new Migrate(1) };
        _ = screen.QueueList.Items.Add("1. Migrate");
        screen.QueueList.Selected = 0;

        screen.QueueLBChange(screen.QueueList);
        screen.SelectAction(CityAction.Migrate);

        Assert.Equal(expected: 0, actual: screen.MigrationRaceList.Selected);
        Assert.True(screen.CityButton1.Visible);
        Assert.Equal(expected: "Migrate", actual: screen.CityButton1.Text);
        MigrationItem first = screen.MigrationRaceList.Items.Objects[0]!;
        Assert.Equal(expected: first.Time.ToString(CultureInfo.InvariantCulture), actual: screen.MigrateTurnsLabel.Text);
        city.Dispose();
    }

    [Fact]
    public void ARebuiltEnchantmentListLeavesTheOffset()
    {
        using MagicHost host = MagicHost.Open();
        for (int i = 0; i < 10; i++)
        {
            NamedEnchantment enchantment = new(name: $"A{i.ToString(CultureInfo.InvariantCulture)}") { Holder = EngineFixture.Engine };
            _ = host.Magic.Enchantments.AddChild(enchantment);
        }

        MagicWindow.RefreshMagicWindow(host.Window);
        host.Window.SelectEnchantment(0);
        ShowFrom(host.Window.EnchantmentList, offset: 5, linked: [host.Window.BindingList, host.Window.UpkeepList]);
        Enchantment held = host.Window.EnchantmentList.Items.Objects[0]!;

        MagicWindow.RefreshMagicWindow(host.Window);

        Assert.Same(expected: held, actual: host.Window.EnchantmentList.Items.Objects[host.Window.EnchantmentList.Selected]);
        AssertOffset(offset: 5, list: host.Window.EnchantmentList, linked: [host.Window.BindingList, host.Window.UpkeepList]);
    }

    [Fact]
    public void ARebuiltGlobalListLeavesTheOffset()
    {
        using MagicHost host = MagicHost.Open();
        for (int i = 0; i < 10; i++)
        {
            _ = AddGlobal(host, name: $"A{i.ToString(CultureInfo.InvariantCulture)}", id: i + 1, player: PlayerId.Player1);
        }

        MagicWindow.RefreshGlobalMagic(host.Window);
        host.Window.SelectGlobalEnchantment(0);
        ShowFrom(host.Window.GlobalEnchantmentList, offset: 5, linked: [host.Window.GlobalNameList, host.Window.GlobalUpkeepList]);
        GlobalEnchantment held = host.Window.GlobalEnchantmentList.Items.Objects[0]!;

        MagicWindow.RefreshGlobalMagic(host.Window);

        Assert.Same(expected: held, actual: host.Window.GlobalEnchantmentList.Items.Objects[host.Window.GlobalEnchantmentList.Selected]);
        AssertOffset(offset: 5, list: host.Window.GlobalEnchantmentList, linked: [host.Window.GlobalNameList, host.Window.GlobalUpkeepList]);
    }

    [Fact]
    public void ARebuiltPowerListLeavesTheOffset()
    {
        using MagicHost host = MagicHost.Open();
        for (int i = 0; i < 10; i++)
        {
            _ = host.Magic.PowerSources.AddChild(new NamedPower(name: $"A{i.ToString(CultureInfo.InvariantCulture)}", power: i + 1));
        }

        MagicWindow.RefreshMagicWindow(host.Window);
        host.Window.SelectPowerSource(0);
        ShowFrom(host.Window.PowerSourceList, offset: 5, linked: [host.Window.PowerValueList]);
        PowerSource held = host.Window.PowerSourceList.Items.Objects[0]!;

        MagicWindow.RefreshMagicWindow(host.Window);

        Assert.Same(expected: held, actual: host.Window.PowerSourceList.Items.Objects[host.Window.PowerSourceList.Selected]);
        AssertOffset(offset: 5, list: host.Window.PowerSourceList, linked: [host.Window.PowerValueList]);
    }

    [Fact]
    public void ARebuiltDisjunctionListLeavesTheOffset()
    {
        using DisjunctionHost host = DisjunctionHost.Open();
        _ = host.Scope.Map.GlobalMagicControl.Enchantments.RemoveChild(host.Anarchy);
        _ = host.Scope.Map.GlobalMagicControl.Enchantments.RemoveChild(host.Sanctuary);
        for (int i = 0; i < 10; i++)
        {
            _ = AddEnchantment(host.Scope.Map, name: $"A{i.ToString(CultureInfo.InvariantCulture)}", id: i + 1, player: PlayerId.Player2);
        }

        host.Dialog.RefreshWhileOpen();
        host.Dialog.SelectEnchantment(0);
        ShowFrom(host.Dialog.EnchantmentList, offset: 5, linked: [host.Dialog.OwnerList]);
        int held = ObjectToInt(host.Dialog.EnchantmentList.Items.Objects[0]);

        host.Dialog.RefreshWhileOpen();

        Assert.Equal(expected: held, actual: ObjectToInt(host.Dialog.EnchantmentList.Items.Objects[host.Dialog.EnchantmentList.Selected]));
        AssertOffset(offset: 5, list: host.Dialog.EnchantmentList, linked: [host.Dialog.OwnerList]);
    }

    [Fact]
    public void ARebuiltMigrationListLeavesTheOffset()
    {
        using PlaceHost host = PlaceHost.Open();
        City city = host.City(listed: true);
        SetCityRace(city, race: 0);
        CityScreen screen = host.Cities(city);
        for (int i = 0; i < 10; i++)
        {
            AddMigration(screen, race: i + 1, time: i + 1);
        }

        screen.SelectAction(CityAction.Migrate);
        ShowFrom(screen.MigrationRaceList, offset: 5, linked: [screen.MigrationTurnsList, screen.MigrationRelationList]);
        screen.MigrationRaceList.Items.Clear();
        screen.MigrationTurnsList.Items.Clear();
        screen.MigrationRelationList.Items.Clear();
        for (int i = 0; i < 10; i++)
        {
            AddMigration(screen, race: i + 1, time: i + 1);
        }

        screen.SelectAction(CityAction.Migrate, rebuilding: true);

        MigrationItem selected = screen.MigrationRaceList.Items.Objects[screen.MigrationRaceList.Selected]!;
        Assert.Equal(expected: 0, actual: screen.MigrationRaceList.Selected);
        Assert.Equal(expected: 1, actual: selected.Race);
        Assert.True(screen.CityButton1.Visible);
        AssertOffset(offset: 5, list: screen.MigrationRaceList, linked: [screen.MigrationTurnsList, screen.MigrationRelationList]);
        city.Dispose();
    }

    private static void ShowFrom(ListBox list, int offset, params ListBox[] linked)
    {
        list.VisibleRows = 3;
        list.ListOffset = offset;
        foreach (ListBox linkedList in linked)
        {
            linkedList.VisibleRows = 3;
            linkedList.ListOffset = offset;
        }
    }

    private static void AssertOffset(int offset, ListBox list, params ListBox[] linked)
    {
        Assert.Equal(expected: offset, actual: list.ListOffset);
        foreach (ListBox linkedList in linked)
        {
            Assert.Equal(expected: offset, actual: linkedList.ListOffset);
        }
    }

    private sealed class NamedEnchantment(string name) : Enchantment(null)
    {
        public override string GetName() => name;
    }

    private static void SetCityRace(City city, int race)
    {
        FieldInfo field = typeof(City).GetField("<Race>k__BackingField", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The race field is missing.");
        field.SetValue(city, value: race);
    }

    private static void SetStoredHex(MultiHexMapObject sprite, int x, int y)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        typeof(MultiHexMapObject).GetProperty(nameof(MultiHexMapObject.StoredHexX), bindingAttr: flags)!.SetValue(sprite, value: x);
        typeof(MultiHexMapObject).GetProperty(nameof(MultiHexMapObject.StoredHexY), bindingAttr: flags)!.SetValue(sprite, value: y);
    }

    private static void AddMigration(CityScreen screen, int race, int time)
    {
        MigrationItem item = new(null) { Holder = EngineFixture.Engine, Race = race, Time = time, Relation = Status.Neutral };
        _ = screen.MigrationRaceList.Items.AddObject(race.ToString(CultureInfo.InvariantCulture), item: item);
        _ = screen.MigrationTurnsList.Items.Add(time.ToString(CultureInfo.InvariantCulture));
        _ = screen.MigrationRelationList.Items.Add("Neutral");
    }

    private static int IndexOf<T>(ListBox<T> list, T held) where T : class
    {
        for (int i = 0; i < list.Items.Count; i++)
        {
            if (ReferenceEquals(list.Items.Objects[i], held))
            {
                return i;
            }
        }

        throw new InvalidOperationException("The row is missing.");
    }

    private static ProductionPlace ShownPlace(ProductionScreen screen)
    {
        PropertyInfo property = typeof(ProductionScreen).GetProperty("Place", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The property Place is missing.");
        return (ProductionPlace)property.GetValue(screen)!;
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

    private static void SetProperty(object target, string name, object? value)
    {
        PropertyInfo property = target.GetType().GetProperty(name, bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"The property {name} is missing.");
        property.SetValue(target, value);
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

    private sealed class NamedPower : PowerSource
    {
        private readonly string _name;
        private readonly int _power;

        internal NamedPower(string name, int power) : base(null)
        {
            Holder = EngineFixture.Engine;
            _name = name;
            _power = power;
        }

        public override string Name() => _name;

        public override int Power() => _power;
    }

    private sealed class MagicHost : IDisposable
    {
        private bool _disposed;

        private MagicHost()
        {
            Scope = new UnitMapScope();
            AddPlayers(Scope.Map);
            Scope.Map.SeatedPlayer = PlayerId.Player1;
            Scope.Map.Players.GetPlayers(PlayerId.Player1).Leader = new Leader(null) { Holder = EngineFixture.Engine, HeroName = "Amy" };
            Scope.Map.Players.GetPlayers(PlayerId.Player2).Leader = new Leader(null) { Holder = EngineFixture.Engine, HeroName = "Zara" };
            Ui = new UIContext(EngineFixture.Engine);
            Owner = new Component();
            General general = Ui.Add(new General(Ui));
            general.Manager = new WindowManager(Owner);
            Window = Ui.Add(new MagicWindow(Ui));
            DialogControls.Fill(Window, Owner);
            Magic = Scope.Map.Players.GetPlayers(PlayerId.Player1).MagicControl;
        }

        internal UnitMapScope Scope { get; }

        internal UIContext Ui { get; }

        internal Component Owner { get; }

        internal MagicWindow Window { get; }

        internal PlayerMagicControl Magic { get; }

        internal static MagicHost Open() => new();

        internal Enchantment AddEnchantment(int upkeep)
        {
            Enchantment enchantment = new(null) { Holder = EngineFixture.Engine, Upkeep = upkeep };
            _ = Magic.Enchantments.AddChild(enchantment);
            return enchantment;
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

    private static GlobalEnchantment AddGlobal(MagicHost host, string name, int id, PlayerId player)
    {
        GlobalEnchantment enchantment = new(null)
        {
            Holder = EngineFixture.Engine,
            Name = name,
            EnchantmentId = id,
            PlayerIndex = player,
        };
        _ = host.Scope.Map.GlobalMagicControl.Enchantments.AddChild(enchantment);
        return enchantment;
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
            SetProperty(screen, name: "Place", value: place);
            screen.Window.Visible = true;
            return screen;
        }

        internal CityScreen Cities(City city)
        {
            CityScreen screen = Ui.Add(new CityScreen(Ui));
            DialogControls.Fill(screen, Owner);
            SetProperty(screen, name: "City", value: city);
            screen.Window.Visible = true;
            return screen;
        }

        internal void AddGeneral()
        {
            General general = Ui.Add(new General(Ui));
            general.Manager = new WindowManager(Owner);
            _ = Ui.Add(new UIGraphics());
        }

        internal ProductionPlace PlaceOnGrid(int x, int y)
        {
            ProductionPlace place = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Independent };
            Resource resource = new(null) { Holder = EngineFixture.Engine };
            resource.TerrainList.SetTerrain(0, value: 1);
            IEngineAttachment.WalkAttachToEngine(resource, engine: EngineFixture.Engine);
            place.SetResource(resource);
            place.SetOwnerWithoutNotify(Scope.Map.MapContainer.GetMapLevel(0).GetField(x, y));
            SetStoredHex(place, x: x, y: y);
            place.SetPlayer(PlayerId.Player1);
            return place;
        }

        internal void AddGrid(int width = 2, int height = 2)
        {
            StrategicMap map = Scope.Map;
            MapContainer container = new(map) { Holder = EngineFixture.Engine, Map = map };
            map.MapContainer = container;
            EngineFixture.Engine.ActivateEngineObject(container);
            MapLevel level = new(container) { Holder = EngineFixture.Engine, HexLevel = 0 };
            level.CreateMapFieldList(width, height);
            container.Width = width;
            container.Height = height;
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
