// Translated from AoWHeroInfoDlg.pas.
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Game.Units;
using Aow.Rtl;
using static Aow.Rtl.DelphiAssert;

namespace Aow.Game.UI.Dialogs;

// done callback, army event, unit-details flag
public sealed partial class HeroInfoDialog(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Panel UnitPanel { get; private set; } = null!;
    public Window Window { get; private set; } = null!;
    public Label HeroNameLabel { get; private set; } = null!;
    public Label HeroLevelLabel { get; private set; } = null!;
    public Image FaceFrame { get; private set; } = null!;
    public Memo MessageMemo { get; private set; } = null!;

    private ExecuteDoneEvent? _done;

    // The log that the open window shows. ShowHeroInfo sets it and the hide clears it.
    [AllowNull]
    private ArmyInfoEventLog ArmyInfo { get => field!; set; }

    private ArmyInfoEventLog? ArmyInfoOrNull => ArmyInfo;

    private bool _detailsOpen;

    // AoWHeroInfoDlg.pas:99
    public void FinishDialog()
    {
        if (_detailsOpen)
        {
            _detailsOpen = false;
            UI.UnitWindow.MainWindow.Priority = UI.ControlWindow.MainWindow.Priority;
            UI.UnitWindow.MainWindow.Visible = false;
        }

        ExecuteDoneEvent? done = _done;
        EventLog? eventValue = ArmyInfoOrNull;
        _done = null;
        ArmyInfo = null;
        // The Show method sets the callback and the log together.
        done?.Invoke(eventValue!);

        _ = (eventValue?.Release());
    }

    // AoWHeroInfoDlg.pas:118
    public void DrawUnit(int index, in Rect R, ref LockedSurface surface)
    {
        UnitShowInfo info;
        if (index < ArmyInfo.ArmyView.Units.Count)
        {
            Rect oldClip = surface.ClipRectangle;
            if (!surface.TryNarrowClip(R))
            {
                return;
            }

            int x = (R.Right + R.Left) / 2;
            int y = (R.Top + R.Bottom) / 2;
            Units.Alignment alignment = ArmyInfo.ArmyView.Units.GetUnit(index).GetAlignment();
            if ((int)alignment < UI.Graphics.UnitBackgrounds.Count)
            {
                LibraryImage? image = ImageDraw.Required(UI.Graphics.UnitBackgrounds, index: (int)alignment);
                image.ShowClipped(x - (image.Width / 2), y - (image.Height / 2), lockedSurface: surface);
            }

            info = default;
            info.Direction = 3;
            info.Overlays = UnitOverlayModes.HitPoints | UnitOverlayModes.Rank;
            _ = ArmyInfo.ArmyView.Units.GetUnit(index).Show(x - 33, y - 35, lockedSurface: surface, info);
            if (((ArmyInfo.Selection >>> index) & 1) == 0)
            {
                LibraryImage? image = ImageDraw.Required(UI.Graphics.UnitBackgrounds, index: 7);
                image.ShowClipped(x - (image.Width / 2), y - (image.Height / 2), lockedSurface: surface);
            }

            surface.ClipRectangle = oldClip;
        }
    }

    // AoWHeroInfoDlg.pas:146
    public void CloseBtnClick()
    {
        UI.General.PlayButtonSound(0);
        Window.Visible = false;
    }

    // AoWHeroInfoDlg.pas:152
    public void FaceFramePreDraw(LockedSurface surface)
    {
        Rect r = default;
        r.Left = FaceFrame.WinLeft + Window.WinLeft;
        r.Right = FaceFrame.WinWidth + r.Left;
        r.Top = FaceFrame.WinTop + Window.WinTop;
        r.Bottom = FaceFrame.WinHeight + r.Top;

        // ArmyInfoEventLog.View picks this dialog only when the selection has a hero.
        Hero hero = ArmyInfo.ArmyView.Hero(ArmyInfo.Selection, types: RosterTables.AllHeroTypes)!;
        if (hero.GetFace() is not null)
        {
            hero.ShowFace(r, lockedSurface: surface);
        }
        else
        {
            int i = 0;
            while (((1 << i) & ArmyInfo.Selection) == 0 && i != ArmyInfo.ArmyView.Units.Count)
            {
                i += 1;
            }

            if (i < ArmyInfo.ArmyView.Units.Count)
            {
                ArmyInfo.ArmyView.Units.GetUnit(i).ShowFace(r, lockedSurface: surface);
            }
        }
    }

    // AoWHeroInfoDlg.pas:175
    public void U1PreDraw(Frame sender, LockedSurface surface, int slot)
    {
        Rect r = default;
        r.Left = sender.WinLeft + UnitPanel.AbsoluteLeft + 1;
        r.Right = sender.WinWidth + r.Left;
        r.Top = sender.WinTop + UnitPanel.AbsoluteTop;
        r.Bottom = sender.WinHeight + r.Top;

        DrawUnit(slot, r, ref surface);
    }

    // AoWHeroInfoDlg.pas:189
    public void U1MouseDown(MouseButton button, ShiftStates shift, int X, int Y, int slot)
    {
        int count = ArmyInfo.ArmyView.Units.Count;
        if (slot < count)
        {
            Troop? troop = ArmyInfo.ArmyView.Units.GetUnit(slot);
            UI.General.SelectedUnit = troop;
            if (button == MouseButton.Left)
            {
                _detailsOpen = true;
                UI.UnitWindow.ShowUnit();
                UI.UnitWindow.MainWindow.Priority = Window.Priority + 1;
            }
        }
    }

    // AoWHeroInfoDlg.pas:203
    public void DlgHide() => FinishDialog();

    // AoWHeroInfoDlg.pas:208
    public void DlgKeyDown(in int key, ShiftStates shift)
    {
        if (key is 27 or 32)
        {
            Window.Visible = false;
        }
    }

    internal static void ShowHeroInfo(HeroInfoDialog dialog, ArmyInfoEventLog eventValue, ExecuteDoneEvent? done)
    {
        EventWindows.CloseForNextLog(dialog.Window, holdsLog: () => dialog.ArmyInfoOrNull is not null, finish: dialog.FinishDialog);
        Assert(dialog.ArmyInfoOrNull is null, message: "", file: "AoWHeroInfoDlg.pas", line: 80);
        dialog._done = done;
        _ = eventValue.AddRef();
        dialog.ArmyInfo = eventValue;
        string text = eventValue.Messages.Text;
        dialog.MessageMemo.Items.Text = text;
        Hero? hero = dialog.ArmyInfo.ArmyView.Hero(dialog.ArmyInfo.Selection, types: RosterTables.AllHeroTypes);
        if (hero is not null)
        {
            dialog.HeroNameLabel.Text = hero.HeroName;
            int level = hero.GetLevel();
            string format = AbilityRules.Format(dialog.UI.Engine.TranslateResourceString(GameText.LevelFormat), arguments: [level.ToString(CultureInfo.InvariantCulture)]);
            dialog.HeroLevelLabel.Text = format;
        }
        else
        {
            dialog.HeroNameLabel.Text = "";
            dialog.HeroLevelLabel.Text = "";
        }

        dialog.Window.Visible = true;
        dialog._detailsOpen = false;
    }
}
