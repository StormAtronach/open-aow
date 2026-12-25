using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.UI.Windows;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 636: the windows open for a unit that is in the game and close when it is gone, and the unit window still
/// shows a hero who was dead before (deviations.md section 141). The game set is that of the installed game.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class MissingSubjectWindow636Tests
{
    private sealed class Windows : IDisposable
    {
        private readonly InvariantFlowTests.InstalledSession _session = new();
        private readonly Component _owner = new();

        public Windows()
        {
            UI = new UIContext(_session.Engine);
            General = Add(new General(UI));
            General.GeneralCreate();
            General.Manager = new WindowManager(_owner);
            UnitWindow = Add(new UnitWindow(UI));
            UnitWindow.UnitWindowCreate();
            Map.SeatedPlayer = PlayerId.Player1;
            Leader = Map.Players.GetPlayers(PlayerId.Player1).Leader!;
        }

        public UIContext UI { get; }

        public General General { get; }

        public UnitWindow UnitWindow { get; }

        public StrategicMap Map => _session.Map;

        public Hero Leader { get; }

        public Army Army => (Army)Leader.Owner!;

        public T Add<T>(T module) where T : UIModule
        {
            _ = UI.Add(module);
            DialogControls.Fill(module, _owner);
            return module;
        }

        private Hero FindFreeHero()
            => Enumerable.Range(0, count: Map.HeroControl.GetCount()).Select(index => Map.HeroControl[index]).First(listed => listed is not Magic.Abilities.Leader && listed.Owner is null);

        /// <summary>A hero of the save who joins the army of the leader.</summary>
        public Hero AddHero()
        {
            Hero hero = FindFreeHero();
            Assert.True(Army.AddUnit(hero));
            return hero;
        }

        /// <summary>A hero of the save who is alone in an army next to the leader.</summary>
        public Hero AddLoneHero()
        {
            Hero hero = FindFreeHero();
            MapCoordinate location = Leader.GetLocation();
            Assert.NotNull(hero.Place(location.X, location.Y, L: location.MapLevel, player: PlayerId.Player1, mode: UnitPlaceModes.ScanArea | UnitPlaceModes.CreateNewArmy));
            return hero;
        }

        public void Dispose()
        {
            UI.Dispose();
            _owner.Dispose();
            _session.Dispose();
        }
    }

    // One pass of the display loop over one window.
    private static void UpdateWindow(BaseWindow window)
    {
        window.Valid = true;
        window.Sized = true;
        window.Aligned = true;
        window.Update();
    }

    private static void ShowsTheDeadHero(Windows windows, Hero shown)
    {
        Assert.True(windows.UnitWindow.MainWindow.Visible);
        Assert.StartsWith(shown.HeroName, windows.UnitWindow.UnitNameLabel.Text, comparisonType: StringComparison.Ordinal);
        UpdateWindow(windows.UnitWindow.MainWindow);
        Assert.True(windows.UnitWindow.MainWindow.Visible);
        Assert.Same(shown, windows.General.SelectedUnit);
    }

    // The list of the realm keeps a hero who dies while it is open.
    [InstalledManifestFact(playedSave: true)]
    public void TheRealmListOpensADeadHero()
    {
        using Windows windows = new();
        RealmWindow realm = windows.Add(new RealmWindow(windows.UI));
        Hero hero = windows.AddHero();
        realm.UpdateHeroes();
        hero.Killed();
        Assert.Null(hero.Player);
        realm.HeroNameList.Selected = Enumerable.Range(0, count: realm.HeroHealthList.Items.Count).Single(index => realm.HeroHealthList.Items.Objects[index] == hero);

        realm.HeroInfoClick();

        ShowsTheDeadHero(windows, shown: hero);
        Assert.False(windows.UnitWindow.SpherePanel.Visible);
    }

    // An event keeps a copy of the army, so it shows a hero who died after it.
    [InstalledManifestFact(playedSave: true)]
    public void AHeroEventOpensAHeroWhoIsDeadNow()
    {
        using Windows windows = new();
        HeroInfoDialog dialog = windows.Add(new HeroInfoDialog(windows.UI));
        Hero hero = windows.AddHero();
        ArmyInfoEventLog log = new(null, holder: windows.UI.Engine);
        log.ArmyView.Setup(windows.Army, selection: 255);
        int slot = windows.Army.Units.IndexOf(hero);
        log.Selection = 1 << slot;
        hero.Killed();
        HeroInfoDialog.ShowHeroInfo(dialog, eventValue: log, done: static _ => { });

        dialog.U1MouseDown(MouseButton.Left, shift: ShiftStates.None, X: 0, Y: 0, slot: slot);

        ShowsTheDeadHero(windows, shown: (Hero)log.ArmyView.Units.GetUnit(slot));
        _ = log.Release();
    }

    // The window lists the units of an army. It leaves out a unit that is gone and closes without the last one.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void TheArenaWindowClosesWithoutItsLastUnit(bool clicks)
    {
        using Windows windows = new();
        ArenaDialog dialog = windows.Add(new ArenaDialog(windows.UI));
        Hero first = windows.AddHero();
        Hero second = windows.AddHero();
        EnterArenaEventLog log = new(null, holder: windows.UI.Engine);
        log.UnitIds.AddRange([first.UnitId, second.UnitId]);
        ArenaDialog.ShowArena(dialog, eventValue: log, done: static _ => { });

        UpdateWindow(dialog.Window);
        Assert.True(dialog.Window.Visible);
        first.Killed();
        UpdateWindow(dialog.Window);
        Assert.True(dialog.Window.Visible);
        Assert.Null(log[0]);
        Assert.Same(second, log[1]);
        second.Killed();
        if (clicks)
        {
            dialog.SelectBtnClick();
        }
        else
        {
            UpdateWindow(dialog.Window);
        }

        Assert.False(dialog.Window.Visible);
        _ = log.Release();
    }

    private static int QueuedOrders(Windows windows) => windows.Map.TokenManager.GetTokenControl(PlayerId.Player1).Count;

    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void TheHeroUpgradeWindowClosesWithoutItsHero(bool clicks)
    {
        using Windows windows = new();
        HeroUpgradeDialog dialog = windows.Add(new HeroUpgradeDialog(windows.UI));
        dialog.Window.Hidden += (_, _) => dialog.DlgHide();
        Hero hero = windows.AddHero();
        hero.UpgradePending = true;
        HeroUpgradeEventLog log = new(null, holder: windows.UI.Engine) { UnitId = hero.UnitId, OldLevel = hero.GetLevel(), NewLevel = hero.GetLevel() + 1 };
        int completions = 0;
        HeroUpgradeDialog.ShowHeroUpgrade(dialog, eventValue: log, completed: _ => completions++);
        UpdateWindow(dialog.Window);
        Assert.True(dialog.Window.Visible);
        int orders = QueuedOrders(windows);
        hero.Killed();

        if (clicks)
        {
            dialog.DoneClick();
        }
        else
        {
            UpdateWindow(dialog.Window);
        }

        Assert.False(dialog.Window.Visible);
        Assert.Equal(orders, actual: QueuedOrders(windows));
        Assert.Equal(1, completions);
        Assert.Equal(0, log.Release());
    }

    private static HeroJoinEventLog NewOffer(Windows windows, Hero hero)
    {
        HeroJoinEventLog log = new(null, holder: windows.UI.Engine) { Player = PlayerId.Player1, FirstUnitId = hero.UnitId, Selection = 1 };
        log.UnitIds.Add(hero.UnitId);
        return log;
    }

    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void TheHeroOfferClosesWithoutItsHero(bool clicks)
    {
        using Windows windows = new();
        HeroJoinDialog dialog = windows.Add(new HeroJoinDialog(windows.UI));
        dialog.HeroJoinDialogCreate();
        dialog.Window.Hidden += (_, _) => dialog.DlgHide();
        Hero hero = windows.AddHero();
        HeroJoinEventLog log = NewOffer(windows, hero: hero);
        int completions = 0;
        HeroJoinDialog.ShowHeroJoin(dialog, eventValue: log, done: _ => completions++);
        UpdateWindow(dialog.Window);
        Assert.True(dialog.Window.Visible);
        int orders = QueuedOrders(windows);
        hero.Killed();

        if (clicks)
        {
            dialog.LeftBtnClick();
        }
        else
        {
            UpdateWindow(dialog.Window);
        }

        Assert.False(dialog.Window.Visible);
        Assert.Equal(orders, actual: QueuedOrders(windows));
        Assert.Equal(1, completions);
        Assert.Equal(0, log.Release());
        dialog.HeroJoinDialogDestroy();
    }

    // A window that is hidden does not raise its hide event, so the offer ends without it.
    [InstalledManifestFact(playedSave: true)]
    public void AHeroOfferDoesNotOpenForAHeroWhoIsDead()
    {
        using Windows windows = new();
        HeroJoinDialog dialog = windows.Add(new HeroJoinDialog(windows.UI));
        dialog.HeroJoinDialogCreate();
        dialog.Window.Hidden += (_, _) => dialog.DlgHide();
        Hero hero = windows.AddHero();
        HeroJoinEventLog log = NewOffer(windows, hero: hero);
        hero.Killed();
        int completions = 0;

        HeroJoinDialog.ShowHeroJoin(dialog, eventValue: log, done: _ => completions++);

        Assert.False(dialog.Window.Visible);
        Assert.Equal(1, completions);
        Assert.Equal(0, log.Release());
        dialog.HeroJoinDialogDestroy();
    }

    [InstalledManifestFact(playedSave: true)]
    public void ThePartyOfferClosesWithoutItsLastUnit()
    {
        using Windows windows = new();
        PartyJoinDialog dialog = windows.Add(new PartyJoinDialog(windows.UI));
        dialog.PartyJoinDialogCreate();
        dialog.Window.Hidden += (_, _) => dialog.DlgHide();
        Hero first = windows.AddHero();
        Hero second = windows.AddHero();
        NegotiateRequestEventLog log = new(null, holder: windows.UI.Engine) { Player = PlayerId.Player1, FirstUnitId = first.UnitId, Selection = 0b0011 };
        log.UnitIds.AddRange([first.UnitId, second.UnitId]);
        int completions = 0;
        PartyJoinDialog.ShowPartyJoin(dialog, eventValue: log, done: _ => completions++);
        first.Killed();
        UpdateWindow(dialog.Window);
        Assert.True(dialog.Window.Visible);
        second.Killed();

        UpdateWindow(dialog.Window);

        Assert.False(dialog.Window.Visible);
        Assert.Equal(1, completions);
        Assert.Equal(0, log.Release());
        dialog.PartyJoinDialogDestroy();
    }

    // The army of a lone hero is gone with him.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void TheRealmListDoesNotGoToADeadHero(bool isAlone)
    {
        using Windows windows = new();
        RealmWindow realm = windows.Add(new RealmWindow(windows.UI));
        Hero hero = isAlone ? windows.AddLoneHero() : windows.AddHero();
        realm.UpdateHeroes();
        realm.HeroNameList.Selected = Enumerable.Range(0, count: realm.HeroHealthList.Items.Count).Single(index => realm.HeroHealthList.Items.Objects[index] == hero);
        List<int> centers = [];
        windows.Map.SetCenterViewHandler((hexX, _, _) => centers.Add(hexX));
        realm.HeroListMouseDown(realm.HeroNameList, button: MouseButton.Left, shift: ShiftStates.None, X: 0, Y: 0);
        realm.HeroListDoubleClick(realm.HeroNameList);
        Assert.Equal(2, actual: centers.Count);
        hero.Killed();

        realm.HeroListMouseDown(realm.HeroNameList, button: MouseButton.Left, shift: ShiftStates.None, X: 0, Y: 0);
        realm.HeroListDoubleClick(realm.HeroNameList);

        Assert.Equal(2, actual: centers.Count);
        windows.Map.SetCenterViewHandler(null);
    }

    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void AReadySpellOfADeadHeroOpensNothingAndGoesNowhere(bool isDead)
    {
        using Windows windows = new();
        Hero hero = windows.AddHero();
        MemberNames.Field(typeof(Hero), name: nameof(Hero.CastingSpellId))!.SetValue(hero, value: SpellId.Bless);
        MemberNames.Field(typeof(Hero), name: nameof(Hero.CastingManaValue))!.SetValue(hero, value: 5);
        MemberNames.Field(typeof(Hero), name: nameof(Hero.CastingProgress))!.SetValue(hero, value: 5);
        Assert.True(hero.CastingReady());
        if (isDead)
        {
            hero.Killed();
        }

        SpellCastEventLog log = new(null, holder: windows.UI.Engine) { UnitId = hero.UnitId, SpellId = hero.CastingSpellId };
        List<int> centers = [];
        int activations = 0;
        windows.Map.SetCenterViewHandler((hexX, _, _) => centers.Add(hexX));
        windows.Map.AbilityActivated += (_, _) => activations++;

        log.ViewLocation();
        _ = log.Execute(immediate: true, trigger: ExecuteTrigger.User, done: null);

        Assert.Equal(isDead ? 0 : 1, actual: centers.Count);
        Assert.Equal(isDead ? 0 : 1, actual: activations);
        windows.Map.SetCenterViewHandler(null);
        _ = log.Release();
    }

    [InstalledManifestFact(playedSave: true)]
    public void AScrollOfADeadHeroIsNotRead()
    {
        using Windows windows = new();
        Hero hero = windows.AddHero();
        Item scroll = new(null) { Holder = windows.UI.Engine, ItemType = ItemType.Scroll };
        MemberNames.Field(typeof(Item), name: "_spellId")!.SetValue(scroll, value: SpellId.Bless);
        windows.Map.ItemControl.RegisterItem(scroll);
        ItemTokenEvent order = new(null) { Holder = windows.UI.Engine, ItemId = scroll.ItemId, HeroId = hero.UnitId };
        hero.Killed();

        Assert.Equal(ExecuteResult.DoneHalt, actual: order.Execute(null!));

        Assert.False(scroll.IsDisposed);
        _ = order.Release();
    }

    [InstalledManifestFact(playedSave: true)]
    public void ADeadHeroRebuildsNothing()
    {
        using Windows windows = new();
        Hero hero = windows.AddHero();
        City city = Enumerable.Range(0, count: windows.Map.StructureControl.GetCount()).Select(index => windows.Map.StructureControl[index]).OfType<City>().First();
        city.SetRazed(true);
        StructureTokenEvent order = city.CreateTokenEvent();
        city.SetupTokenEvent(order);
        order.Action = -2;
        order.Param = hero.UnitId;
        hero.Killed();

        Assert.Equal(ExecuteResult.DoneHalt, actual: city.ExecuteTokenEvent(order, executor: null!));

        Assert.False(city.Building);
        _ = order.Release();
    }

    // The map can hold its unit events back, so the death of the caster does not end the selection by itself.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void AStormTargetSelectionEndsWithItsCaster(bool holdsEvents)
    {
        using Windows windows = new();
        Hero caster = windows.AddHero();
        windows.Map.Players.GetPlayers(PlayerId.Player1).MagicControl.CheatEnabled = true;
        StormSpell spell = windows.UI.Engine.GamePack.SpellControl.GetSpell<StormSpell>(SpellId.FireStorm);
        Assert.True(spell.Activate(caster));
        TargetSelectionControl selection = windows.Map.TargetSelection;
        Assert.True(selection.Status.Contains(TargetSelectionStatuses.Activated));
        int orders = QueuedOrders(windows);
        if (holdsEvents)
        {
            _ = windows.Map.BeginUnitUpdate();
        }

        caster.Killed();
        if (holdsEvents)
        {
            windows.Map.EndUnitUpdate();
            selection.TriggerOnChangeEvent(TargetSelectionChange.Selected);
        }

        Assert.False(selection.Status.Contains(TargetSelectionStatuses.Activated));
        Assert.Equal(orders, actual: QueuedOrders(windows));
    }
}
