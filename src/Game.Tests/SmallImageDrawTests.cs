using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.UI.Dialogs;
using Aow.Game.UI.Windows;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using Aow.Platform;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 663. A drawing routine that sets its own clip stays inside the clip it was given, so a
/// window that reaches past a small image is cut off and does not write past the surface. The
/// headless host reports no draw fault, so a fault fails the test.
/// </summary>
public sealed class SmallImageDrawTests
{
    [Fact]
    public void AClipNarrowsToTheCommonPartOnly()
    {
        LockedSurface surface = new() { Width = 640, Height = 480, ClipRectangle = new Rect(10, 20, 300, 200) };
        Assert.True(surface.TryNarrowClip(new Rect(0, 100, 500, 500)));
        Assert.Equal(new Rect(10, 100, 300, 200), surface.ClipRectangle);
        Assert.False(surface.TryNarrowClip(new Rect(300, 100, 400, 200)));
        Assert.Equal(new Rect(10, 100, 300, 200), surface.ClipRectangle);
    }

    [InstalledFact]
    public void TheUnitWindowsDrawOnEverySmallImage()
    {
        DrawUnitWindows(width: 320, height: 200);
        DrawUnitWindows(width: 720, height: 360);
        DrawUnitWindows(width: 734, height: 372);
    }

    [InstalledFact]
    public void TheCampaignTextScrollsOnEverySmallImage()
    {
        DrawCampaignText(width: 320, height: 200);
        DrawCampaignText(width: 720, height: 360);
        DrawCampaignText(width: 734, height: 372);
    }

    private static void Boot(int width, int height, bool loadSave, Action<MainForm> body)
        => TitleSceneSizeTests.Boot(fullscreen: false, allowSwitches: false, displayWidth: 640, displayHeight: 480, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: width, windowHeight: height,
            body: (form, _) => body(form),
            loadSave: loadSave,
            minimumImage: (width, height));

    internal static void DrawCampaignText(int width, int height)
        => Boot(width, height, loadSave: false, body: static form =>
        {
            TitleSceneSizeTests.Step(form);
            form.UI.TitleScene.HideScene();
            CampaignJoinDialog dialog = form.UI.CampaignJoinDialog;
            dialog.ResetCampaignJoin();
            dialog.Stage = 0;
            for (int i = 0; i < 12; i++)
            {
                _ = dialog.ScrollText.Add("The Valley of Wonders");
            }

            for (int i = 0; i < 400; i++)
            {
                TitleSceneSizeTests.Step(form);
            }

            Assert.True(dialog.ScrollTextView.Visible);
        });

    internal static void DrawUnitWindows(int width, int height)
        => Boot(width, height, loadSave: true, body: static form =>
        {
            for (int i = 0; i < 60 && form.UI.Engine.StrategicMapOrNull is null; i++)
            {
                TitleSceneSizeTests.Step(form);
            }

            StrategicMap map = form.UI.Engine.StrategicMap;
            Hero leader = map.Players.GetPlayers(map.SeatedPlayer)!.Leader!;
            Army army = (Army)leader.Owner!;
            foreach (Hero hero in Enumerable.Range(0, count: map.HeroControl.GetCount()).Select(index => map.HeroControl[index]).Where(static listed => listed is not Leader && listed.Owner is null).Take(3).ToArray())
            {
                Assert.True(army.AddUnit(hero));
            }

            int[] unitIds = [.. Enumerable.Range(0, count: army.Units.Count).Select(index => army.Units.GetUnit(index).UnitId)];
            Assert.True(unitIds.Length > 1);
            form.UI.NewTurnDialog.Window.Visible = false;
            Draw(form, window: form.UI.ScannerWindow.MainWindow);

            foreach (Action<MainForm, Army, int[]> open in s_openers)
            {
                open(form, army, unitIds);
            }
        });

    private static readonly Action<MainForm, Army, int[]>[] s_openers =
    [
        static (form, army, unitIds) =>
        {
            ArmyInfoEventLog log = NewArmyInfo(form, army);
            ArmyInfoDialog.ShowArmyInfo(form.UI.ArmyInfoDialog, eventValue: log, done: static _ => { });
            Draw(form, window: form.UI.ArmyInfoDialog.Window);
            _ = log.Release();
        },
        static (form, army, unitIds) =>
        {
            ArmyInfoEventLog log = NewArmyInfo(form, army);
            HeroInfoDialog.ShowHeroInfo(form.UI.HeroInfoDialog, eventValue: log, done: static _ => { });
            Draw(form, window: form.UI.HeroInfoDialog.Window);
            _ = log.Release();
        },
        static (form, army, unitIds) =>
        {
            MapCoordinate location = army.Location;
            Arena arena = new(null) { Holder = form.UI.Engine };
            arena.SetOwnerWithoutNotify(form.UI.Engine.StrategicMap.MapContainer.GetField(location.X, location.Y, location.MapLevel));
            EnterArenaEventLog log = new(null, holder: form.UI.Engine) { Arena = arena, Trainable = 1 };
            log.UnitIds.AddRange(unitIds);
            ArenaDialog.ShowArena(form.UI.ArenaDialog, eventValue: log, done: static _ => { });
            Draw(form, window: form.UI.ArenaDialog.Window);
            _ = log.Release();
        },
        static (form, army, unitIds) =>
        {
            HeroJoinEventLog log = new(null, holder: form.UI.Engine) { Player = form.UI.Engine.StrategicMap.SeatedPlayer, FirstUnitId = unitIds[0], Selection = 1 };
            log.UnitIds.AddRange(unitIds);
            HeroJoinDialog.ShowHeroJoin(form.UI.HeroJoinDialog, eventValue: log, done: static _ => { });
            Draw(form, window: form.UI.HeroJoinDialog.Window);
            _ = log.Release();
        },
        static (form, army, unitIds) =>
        {
            NegotiateRequestEventLog log = new(null, holder: form.UI.Engine) { Player = form.UI.Engine.StrategicMap.SeatedPlayer, FirstUnitId = unitIds[0], Selection = 1 };
            log.UnitIds.AddRange(unitIds);
            PartyJoinDialog.ShowPartyJoin(form.UI.PartyJoinDialog, eventValue: log, done: static _ => { });
            Draw(form, window: form.UI.PartyJoinDialog.Window);
            _ = log.Release();
        },
        static (form, army, unitIds) =>
        {
            HealingUnitSelector selector = new(form.UI.Engine);
            selector.Setup(army.Units.GetUnit(0), units: army.Units);
            UnitSelectionActivation request = new(null) { Holder = form.UI.Engine, UnitId = unitIds[0] };
            request.SetUnitSelector(selector);
            form.UI.UnitSelectionDialog.Execute(request);
            Draw(form, window: form.UI.UnitSelectionDialog.Window);
        },
        static (form, army, unitIds) =>
        {
            UnitSpellCaster caster = new(null) { Holder = form.UI.Engine, CasterSourceId = unitIds[0], CasterSpellId = SpellId.Bless, ValidSelection = 1 };
            for (int i = 0; i < army.Units.Count; i++)
            {
                _ = caster.TargetUnits.AddUnit(army.Units.GetUnit(i));
            }

            MapEvents.ShowUnitSpellCaster(form.UI.CastUnitSpellDialog, caster: caster);
            Draw(form, window: form.UI.CastUnitSpellDialog.Window);
            _ = caster.Release();
        },
        static (form, army, unitIds) =>
        {
            RealmWindow realm = form.UI.RealmWindow;
            RealmWindow.RestoreOverview(realm, visible: true);
            Draw(form, window: realm.Window);
            // No tab of the window leads to its party list, so the row is drawn directly, half past
            // the bottom of the surface and wholly past it.
            ArmyCollection armies = form.UI.Engine.StrategicMap.Players.GetPlayers(form.UI.Engine.StrategicMap.SeatedPlayer).Armies;
            int row = Enumerable.Range(0, count: armies.Count).First(index => armies.GetArmy(index) == army);
            DataSurface surface = new(64, 64, pixelFormatId: PixelFormat.Rgb555, palette: null);
            LockedSurface lockedSurface = default;
            Assert.True(surface.Lock(ref lockedSurface) >= 0);
            realm.DrawArmyUnit(0, drawRectangle: new Rect(4, 40, 56, 92), drawItem: row, ref lockedSurface);
            realm.DrawArmyUnit(0, drawRectangle: new Rect(4, 70, 56, 122), drawItem: row, ref lockedSurface);
            Assert.Equal(new Rect(0, 0, 64, 64), lockedSurface.ClipRectangle);
            _ = surface.Unlock();
            surface.Dispose();
        },
        static (form, army, unitIds) =>
        {
            form.UI.Engine.StrategicMap.SelectedArmy.Select(army.GetArmyHexSprite());
            Draw(form, window: form.UI.ControlWindow.MainWindow);
        },
    ];

    private static ArmyInfoEventLog NewArmyInfo(MainForm form, Army army)
    {
        ArmyInfoEventLog log = new(null, holder: form.UI.Engine) { Selection = 1 };
        log.ArmyView.Setup(army, selection: 255);
        return log;
    }

    // The pointer crosses the window, so its parts are drawn again one by one after the first frame.
    private static void Draw(MainForm form, Window window)
    {
        TitleSceneSizeTests.Step(form);
        Assert.True(window.Visible, userMessage: window.Name);
        for (int i = 0; i < 24; i++)
        {
            int x = window.WinLeft + (window.WinWidth * i / 24);
            int y = window.WinTop + (window.WinHeight * (i * 5 % 24) / 24);
            form.MouseMove(ShiftStates.None, x, y);
            TitleSceneSizeTests.Step(form);
        }

        window.Visible = false;
        TitleSceneSizeTests.Step(form);
    }
}
