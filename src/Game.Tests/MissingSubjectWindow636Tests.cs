using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.UI.Windows;
using Aow.Game.Units;
using Aow.Game.World.Map;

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

        /// <summary>A hero of the save who joins the army of the leader.</summary>
        public Hero AddHero()
        {
            Hero hero = Enumerable.Range(0, count: Map.HeroControl.GetCount()).Select(index => Map.HeroControl[index]).First(listed => listed is not Magic.Abilities.Leader && listed.Owner is null);
            Assert.True(Army.AddUnit(hero));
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

    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void TheDisjunctionWindowOpensForItsCasterAndClosesWithoutIt(bool clicks)
    {
        using Windows windows = new();
        DisjunctionDialog dialog = windows.Add(new DisjunctionDialog(windows.UI));
        Hero caster = windows.AddHero();
        HatredEnchantment enchantment = new(null, holder: windows.UI.Engine);
        Assert.True(enchantment.Activate(PlayerId.Player2));
        DisjunctionSpellCaster spellCaster = new(null) { Holder = windows.UI.Engine, CasterSourceId = caster.UnitId };

        dialog.Execute(spellCaster);

        UpdateWindow(dialog.Window);
        Assert.True(dialog.Window.Visible);
        caster.Killed();
        if (clicks)
        {
            dialog.CastBtnClick();
        }
        else
        {
            UpdateWindow(dialog.Window);
        }

        Assert.False(dialog.Window.Visible);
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
}
