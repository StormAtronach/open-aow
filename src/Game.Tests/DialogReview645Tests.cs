using System.Reflection;
using Aow.Game.Audio;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.Units;
using Aow.Platform;

namespace Aow.Game.Tests;

/// <summary>
/// Headless pins for the dialog review of issue 645. A refused load leaves the screen that was
/// already up. A hero offer whose hero has left finishes without opening. The spell book opens a
/// short list on page 0. A disposed unit closes its window. A unit shown from outside that
/// army stays open, including a hero of another army. A notice with no event stays until the
/// player dismisses it.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class DialogReview645Tests
{
    [Fact]
    public void ARefusedCampaignStartLeavesTheFactionChoice()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"open-aow-faction-{Guid.NewGuid():N}");
        string root = Path.Combine(directory, "root");
        string user = Path.Combine(directory, "user");
        IFileSystem previousFiles = RtlHost.Files;
        string previousStartup = EngineFixture.Engine.StartupDirectory;
        Action<string> previousMessage = LegacyApplication.MessageHandler;
        SoundSystem? previousSound = AudioHost.SoundSystem;
        WorldMapCampaign? campaign = EngineFixture.Engine.Campaign;
        try
        {
            _ = Directory.CreateDirectory(Path.Combine(root, "Scenario", "Campaign"));
            _ = Directory.CreateDirectory(user);
            File.WriteAllBytes(Path.Combine(root, "Scenario", "Campaign", "Storm.cam"), bytes: [1, 2, 3, 4]);
            RtlHost.Files = new LayeredFileSystem(root, userDirectory: user);
            EngineFixture.Engine.StartupDirectory = root + Path.DirectorySeparatorChar;
            LegacyApplication.MessageHandler = static _ => { };
            AudioHost.SoundSystem = null;

            using UIContext ui = new(EngineFixture.Engine);
            using Component owner = new();
            _ = ui.Add(new General(ui));
            _ = ui.Add(new WorldMap(ui));
            _ = ui.Add(new FileDialogWindow(ui));
            CampaignJoinDialog join = ui.Add(new CampaignJoinDialog(ui));
            DialogControls.Fill(join, owner);
            FactionSelectionWindow faction = ui.Add(new FactionSelectionWindow(ui));
            DialogControls.Fill(faction, owner);
            join.CharacterGenerationPanel.Visible = false;
            faction.FactionPanel.Visible = true;
            faction.Fade = 7;

            faction.LStartClick(1);

            Assert.False(join.CharacterGenerationPanel.Visible);
            Assert.True(faction.FactionPanel.Visible);
            Assert.Equal(7, faction.Fade);
            Assert.Equal(0, join.Stage);
            Assert.Same(campaign, EngineFixture.Engine.Campaign);
        }
        finally
        {
            AudioHost.SoundSystem = previousSound;
            LegacyApplication.MessageHandler = previousMessage;
            EngineFixture.Engine.StartupDirectory = previousStartup;
            RtlHost.Files = previousFiles;
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void ARefusedGameLoadLeavesTheInstalledMap()
    {
        using UnitMapScope scope = new();
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        General general = ui.Add(new General(ui));
        general.Manager = new WindowManager(owner);
        ProgressDialog progress = ui.Add(new ProgressDialog(ui));
        DialogControls.Fill(progress, owner);
        // The layout hides this window. Fill does not run the layout.
        progress.Window.Visible = false;
        TitleScene title = ui.Add(new TitleScene(ui));
        DialogControls.Fill(title, owner);
        title.Window.Visible = true;
        string missing = Path.Combine(EngineFixture.Root, $"missing-{Guid.NewGuid():N}.hsm");

        bool loaded = General.LoadGame(general, name: missing);

        Assert.False(loaded);
        Assert.Same(scope.Map, EngineFixture.Engine.StrategicMap);
        Assert.False(progress.Window.Visible);
    }

    [Fact]
    public void AHeroOfferWhoseHeroHasLeftDoesNotOpen()
    {
        using UnitMapScope scope = new();
        Assert.Same(scope.Map, EngineFixture.Engine.StrategicMap);
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        using HeroJoinDialog dialog = ui.Add(new HeroJoinDialog(ui));
        DialogControls.Fill(dialog, owner);
        dialog.HeroJoinDialogCreate();
        dialog.Window.Hidden += (_, _) => dialog.DlgHide();
        dialog.Window.Visible = false;

        Show(new HeroJoinEventLog(null, holder: EngineFixture.Engine), static (target, log, done) => HeroJoinDialog.ShowHeroJoin(target, eventValue: (HeroJoinEventLog)log, done: done));
        Show(new NegotiateRequestEventLog(null, holder: EngineFixture.Engine), static (target, log, done) => HeroJoinDialog.ShowHeroNegotiation(target, eventValue: (NegotiateRequestEventLog)log, done: done));
        Show(new PrisonersJoinEventLog(null, holder: EngineFixture.Engine), static (target, log, done) => HeroJoinDialog.ShowPrisonerHero(target, eventValue: (PrisonersJoinEventLog)log, done: done));

        void Show(EventLog log, Action<HeroJoinDialog, EventLog, ExecuteDoneEvent> show)
        {
            int finished = 0;
            ((JoinEventLog)log).FirstUnitId = 99;
            show(dialog, log, _ => finished++);
            Assert.False(dialog.Window.Visible);
            Assert.Equal(1, finished);
            Assert.Equal(0, log.Release());
        }
    }

    [Fact]
    public void SpellBookOpensAShortListOnPageZero()
    {
        using UnitMapScope scope = new();
        scope.Map.SeatedPlayer = PlayerId.Player1;
        scope.Map.Players.SetNumberOfPlayers(2);
        Player player = scope.Map.Players.GetPlayers(PlayerId.Player1);
        player.PlayerType = PlayerType.Human;
        player.Status = PlayerStatus.Playing;
        Leader leader = new(null) { Holder = EngineFixture.Engine };
        leader.SetPlayer(PlayerId.Player1);
        _ = scope.Register(leader);
        player.Leader = leader;
        SpellControl catalog = EngineFixture.Engine.GamePack.SpellControl;
        Flood? catalogFlood = catalog.FindSpell(SpellId.Flood) as Flood;
        bool created = catalogFlood is null;
        Flood flood = catalogFlood ?? new Flood(null, holder: EngineFixture.Engine);
        int previousCost = flood.BaseManaCost;
        MethodInfo setCost = typeof(Spell).GetProperty(nameof(Spell.BaseManaCost))?.GetSetMethod(nonPublic: true)
            ?? throw new InvalidOperationException("BaseManaCost has no setter.");
        bool registered = false;
        SoundSystem? previousSound = AudioHost.SoundSystem;
        AudioHost.SoundSystem = null;
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        General general = ui.Add(new General(ui));
        general.Manager = new WindowManager(owner);
        using SpellBook book = ui.Add(new SpellBook(ui));
        AbilityActivation activation = new(null)
        {
            Holder = EngineFixture.Engine,
            UnitId = leader.UnitId,
            AbilityId = AbilityId.SpellCasting,
        };
        try
        {
            if (created)
            {
                catalog.RegisterSpell(flood);
                registered = true;
            }

            _ = setCost.Invoke(flood, parameters: [0]);
            DialogControls.Fill(book, owner);
            book.SpellBookCreate();
            player.MagicControl.Spells.Add(SpellId.Flood.Value);
            player.MagicControl.Spells.Add(SpellId.Flood.Value);
            player.MagicControl.Spells.Add(SpellId.Flood.Value);
            PlayerSpellPages pages = BookPages(book);
            pages.Remember(PlayerIdExtensions.ToOriginal(scope.Map.SeatedPlayer), spellType: SpellType.Global, page: 1);

            book.ShowCasting(activation);

            Assert.True(book.Book.Visible);
            Assert.Equal(0, book.Page);
            Assert.Equal(flood.SpellName, book.Spell1SpellLabel.Text);
        }
        finally
        {
            book.SpellBookDestroy();
            Assert.Equal(0, activation.Release());
            if (registered)
            {
                catalog.UnregisterSpell(flood);
            }
            else if (created)
            {
                flood.Dispose();
            }
            else
            {
                _ = setCost.Invoke(flood, parameters: [previousCost]);
            }

            AudioHost.SoundSystem = previousSound;
        }
    }

    [Fact]
    public void ADepartedUnitClosesItsWindow()
    {
        using UnitMapScope scope = new();
        scope.Map.SeatedPlayer = PlayerId.Player1;
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        General general = ui.Add(new General(ui));
        ControlWindow control = ui.Add(new ControlWindow(ui));
        DialogControls.Fill(control, owner);
        TaskBar bar = ui.Add(new TaskBar(ui));
        DialogControls.Fill(bar, owner);
        UnitBanner banner = ui.Add(new UnitBanner(ui));
        DialogControls.Fill(banner, owner);
        banner.BannerMenu.Visible = false;
        UnitWindow unit = ui.Add(new UnitWindow(ui));
        DialogControls.Fill(unit, owner);
        unit.UnitWindowCreate();
        unit.MainWindow.Visible = true;
        MapEvents events = ui.Add(new MapEvents(ui));
        using Army army = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Independent };
        Troop staying = new(null) { Holder = EngineFixture.Engine };
        Troop leaving = new(null) { Holder = EngineFixture.Engine };
        Assert.True(army.AddUnit(staying));
        Assert.True(army.AddUnit(leaving));
        general.UnitList = army;
        general.SelectedUnit = leaving;

        // DeleteUnit leaves the unit alive. The window closes for a unit that is gone.
        Assert.True(army.DeleteUnit(leaving));
        leaving.Dispose();
        events.TheMapArmyChanged(army);

        Assert.False(unit.MainWindow.Visible);
        Assert.Null(general.SelectedUnit);
        unit.AbilityUseButton.Visible = true;
        unit.UseAbility();
        unit.T1AbilityLBChange(new ListBox(owner));
        Assert.False(unit.AbilityUseButton.Visible);
    }

    [Fact]
    public void AnOfferedUnitStaysOpenWhenItIsNotInTheArmy()
    {
        using UnitMapScope scope = new();
        scope.Map.SeatedPlayer = PlayerId.Player1;
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        General general = ui.Add(new General(ui));
        UnitWindow unit = ui.Add(new UnitWindow(ui));
        DialogControls.Fill(unit, owner);
        unit.UnitWindowCreate();
        unit.MainWindow.Visible = true;
        Troop offered = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Independent };
        general.SelectedUnit = offered;
        unit.AbilityUseButton.Visible = true;

        unit.T1AbilityLBChange(new ListBox(owner));

        Assert.True(unit.MainWindow.Visible);
        Assert.Same(offered, general.SelectedUnit);
        Assert.False(unit.AbilityUseButton.Visible);
    }

    // The lists are empty, so the handler has no ability to offer. The window and the unit stay.
    [Fact]
    public void AnEmptyAbilityListHidesTheUseButton()
    {
        using UnitMapScope scope = new();
        scope.Map.SeatedPlayer = PlayerId.Player1;
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        General general = ui.Add(new General(ui));
        UnitWindow unit = ui.Add(new UnitWindow(ui));
        DialogControls.Fill(unit, owner);
        unit.UnitWindowCreate();
        unit.MainWindow.Visible = true;
        Troop member = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        general.SelectedUnit = member;
        unit.AbilityUseButton.Visible = true;

        unit.T1AbilityLBChange(new ListBox(owner));

        Assert.True(unit.MainWindow.Visible);
        Assert.Same(member, general.SelectedUnit);
        Assert.False(unit.AbilityUseButton.Visible);
    }

    // Army A is the selected army. The realm overview opens a hero that lives in army B.
    // An update of army A is not that hero leaving play.
    [Fact]
    public void AnArmyChangeLeavesAHeroFromAnotherArmyOpen()
    {
        using UnitMapScope scope = new();
        scope.Map.SeatedPlayer = PlayerId.Player1;
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        General general = ui.Add(new General(ui));
        ControlWindow control = ui.Add(new ControlWindow(ui));
        DialogControls.Fill(control, owner: owner);
        TaskBar bar = ui.Add(new TaskBar(ui));
        DialogControls.Fill(bar, owner: owner);
        UnitBanner banner = ui.Add(new UnitBanner(ui));
        DialogControls.Fill(banner, owner: owner);
        banner.BannerMenu.Visible = false;
        UnitWindow unit = ui.Add(new UnitWindow(ui));
        DialogControls.Fill(unit, owner: owner);
        unit.UnitWindowCreate();
        RealmWindow realm = ui.Add(new RealmWindow(ui));
        DialogControls.Fill(realm, owner: owner);
        MapEvents events = ui.Add(new MapEvents(ui));
        using Army armyA = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Independent };
        using Army armyB = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Independent };
        Troop member = new(null) { Holder = EngineFixture.Engine };
        HeroResource resource = new(null) { Holder = EngineFixture.Engine, HeroType = HeroType.Hero };
        MethodInfo setRace = typeof(HeroResource).GetProperty(nameof(HeroResource.Race))?.GetSetMethod(nonPublic: true)
            ?? throw new InvalidOperationException("The hero race is missing.");
        _ = setRace.Invoke(obj: resource, parameters: [-1]);
        Hero hero = new(null)
        {
            Holder = EngineFixture.Engine,
            Player = PlayerId.Independent,
            HeroName = "Bram",
            HeroResource = resource,
        };
        Assert.True(armyA.AddUnit(member));
        Assert.True(armyB.AddUnit(hero));
        general.UnitList = armyA;
        general.GeneralCreate();
        _ = realm.HeroNameList.Items.AddObject("Bram", item: armyB);
        _ = realm.HeroHealthList.Items.AddObject("10/10", item: hero);
        realm.HeroNameList.Selected = 0;

        realm.HeroInfoClick();

        Assert.True(unit.MainWindow.Visible);
        Assert.Same(hero, general.SelectedUnit);

        events.TheMapArmyChanged(armyA);

        Assert.True(unit.MainWindow.Visible);
        Assert.Same(hero, general.SelectedUnit);
    }

    [Fact]
    public void ANoticeWithoutAnEventStaysUntilItIsDismissed()
    {
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        using MessageDialog dialog = ui.Add(new MessageDialog(ui));
        DialogControls.Fill(dialog, owner);
        dialog.Window.Hidden += (_, _) => dialog.DlgHide();
        MessageDialog.ResetMessageDialog(dialog);
        _ = dialog.MessageMemo.Items.Add("dropped-axe");
        dialog.OKPanel.Visible = true;
        dialog.Window.Visible = true;
        int finished = 0;
        MessageEventLog log = new(null, holder: EngineFixture.Engine)
        {
            Title = "Intro",
        };
        _ = log.Message.Add("The day begins.");

        MessageDialog.ShowMessageEvent(dialog, eventValue: log, done: _ => finished++);

        Assert.Equal(0, finished);
        Assert.True(dialog.Window.Visible);
        Assert.Contains("dropped-axe", string.Join(separator: "\n", values: dialog.MessageMemo.Items), comparisonType: StringComparison.Ordinal);

        dialog.OKBtnClick();

        string shown = string.Join(separator: "\n", values: dialog.MessageMemo.Items);
        Assert.Equal(0, finished);
        Assert.True(dialog.Window.Visible);
        Assert.Equal("Intro", dialog.TitleLabel.Text);
        Assert.DoesNotContain("dropped-axe", shown, comparisonType: StringComparison.Ordinal);
        Assert.Contains("The day begins.", shown, comparisonType: StringComparison.Ordinal);

        dialog.OKBtnClick();

        Assert.Equal(1, finished);
        Assert.False(dialog.Window.Visible);
        Assert.Equal(0, log.Release());
    }

    private static PlayerSpellPages BookPages(SpellBook book)
    {
        FieldInfo field = typeof(SpellBook).GetField(name: "_playerPages", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The spell book page store is missing.");
        return field.GetValue(book) as PlayerSpellPages
            ?? throw new InvalidOperationException("The spell book page store is missing.");
    }
}
