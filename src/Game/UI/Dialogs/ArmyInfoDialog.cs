// Translated from AoWArmyInfoDlg.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;

using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Game.Units;

using Aow.Rtl;

namespace Aow.Game.UI.Dialogs;

// unit-info window open. completion callback. army-info event
public sealed partial class ArmyInfoDialog(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Panel UnitPanel { get; private set; } = null!;
    public Label TitleLabel { get; private set; } = null!;
    public Window Window { get; private set; } = null!;
    public Memo MessageMemo { get; private set; } = null!;
    public Image FaceFrame { get; private set; } = null!;
    public Label HeaderLabel { get; private set; } = null!;

    private bool _unitInfoShown;
    private ExecuteDoneEvent? _close;

    // The log that the open window shows. ShowArmyInfo sets it and the hide clears it.
    [AllowNull]
    private ArmyInfoEventLog Event { get => field!; set; }

    private ArmyInfoEventLog? EventOrNull => Event;

    // AoWArmyInfoDlg.pas:63
    public void DrawUnit(int index, in Rect R, ref LockedSurface lockedSurface)
    {
        UnitShowInfo info;
        if (index < Event.ArmyView.Units.Count)
        {
            Rect saveRectangle = lockedSurface.ClipRectangle;
            if (!lockedSurface.TryNarrowClip(R))
            {
                return;
            }

            int x = (R.Right + R.Left) / 2;
            int y = (R.Top + R.Bottom) / 2;
            Units.Alignment alignment = Event.ArmyView.Units.GetUnit(index).GetAlignment();
            LibraryImage? image;
            if ((int)alignment < UI.Graphics.UnitBackgrounds.Count)
            {
                // { D3 masks the enum index after the original full-byte guard. }
                image = ImageDraw.Required(UI.Graphics.UnitBackgrounds, index: (int)alignment);
                image.ShowClipped(x - (image.Width / 2), y - (image.Height / 2), lockedSurface);
            }

            info = default;
            info.Direction = 3;
            info.Overlays = UnitOverlayModes.HitPoints | UnitOverlayModes.Rank;
            _ = Event.ArmyView.Units.GetUnit(index).Show(x - 33, y - 35, lockedSurface, info);
            if (((Event.Selection >>> index) & 1) == 0)
            {
                image = ImageDraw.Required(UI.Graphics.UnitBackgrounds, index: 7);
                image.ShowClipped(x - (image.Width / 2), y - (image.Height / 2), lockedSurface);
            }

            lockedSurface.ClipRectangle = saveRectangle;
        }
    }

    // AoWArmyInfoDlg.pas:92
    public void ClearEvent()
    {
        if (_unitInfoShown)
        {
            _unitInfoShown = false;
            UI.UnitWindow.MainWindow.Priority = UI.ControlWindow.MainWindow.Priority;
            UI.UnitWindow.MainWindow.Visible = false;
        }

        ExecuteDoneEvent? notify = _close;
        ArmyInfoEventLog? eventValue = EventOrNull;
        _close = null;
        Event = null;
        // The Show method sets the callback and the log together.
        notify?.Invoke(eventValue!);

        _ = (eventValue?.Release());
    }

    // AoWArmyInfoDlg.pas:109
    public void CloseBtnClick()
    {
        UI.General.PlayButtonSound(0);
        Window.Visible = false;
    }

    // AoWArmyInfoDlg.pas:115
    public void CloseClick()
    {
        UI.General.PlayButtonSound(0);
        Window.Visible = false;
    }

    // AoWArmyInfoDlg.pas:121
    public void U1MouseDown(MouseButton button, ShiftStates shift, int X, int Y, int slot)
    {
        int count = Event.ArmyView.Units.Count;
        if (slot < count)
        {
            Troop? troop = Event.ArmyView.Units.GetUnit(slot);
            UI.General.SelectedUnit = troop;
            if (button == MouseButton.Left)
            {
                _unitInfoShown = true;
                UI.UnitWindow.ShowUnit();
                UI.UnitWindow.MainWindow.Priority = Window.Priority + 1;
            }
        }
    }

    // AoWArmyInfoDlg.pas:134
    public void U1PreDraw(Frame sender, LockedSurface lockedSurface, int slot)
    {
        Rect r = default;
        r.Left = sender.WinLeft + UnitPanel.AbsoluteLeft + 1;
        r.Right = sender.WinWidth + r.Left;
        r.Top = sender.WinTop + UnitPanel.AbsoluteTop;
        r.Bottom = sender.WinHeight + r.Top;
        DrawUnit(slot, r, ref lockedSurface);
    }

    // AoWArmyInfoDlg.pas:146
    public void FaceFramePreDraw(LockedSurface lockedSurface)
    {
        Rect r = default;
        r.Left = FaceFrame.WinLeft + Window.WinLeft;
        r.Right = FaceFrame.WinWidth + r.Left;
        r.Top = FaceFrame.WinTop + Window.WinTop;
        r.Bottom = FaceFrame.WinHeight + r.Top;

        int i = 0;
        while ((Event.Selection & (1 << i)) == 0 && i != Event.ArmyView.Units.Count)
        {
            i += 1;
        }

        if (i < Event.ArmyView.Units.Count)
        {
            Event.ArmyView.Units.GetUnit(i).ShowFace(r, lockedSurface);
        }
    }

    // AoWArmyInfoDlg.pas:161
    public void DlgHide() => ClearEvent();

    // AoWArmyInfoDlg.pas:166
    public void DlgKeyDown(in int key, ShiftStates shift)
    {
        if (key is 27 or 32)
        {
            Window.Visible = false;
        }
    }

    internal static void ShowArmyInfo(ArmyInfoDialog dialog, ArmyInfoEventLog eventValue, ExecuteDoneEvent? done)
    {
        EventWindows.CloseForNextLog(dialog.Window, holdsLog: () => dialog.EventOrNull is not null, finish: dialog.ClearEvent);
        dialog._close = done;
        _ = eventValue.AddRef();
        dialog.Event = eventValue;
        string text = eventValue.Messages.Text;
        dialog.MessageMemo.Items.Text = text;
        dialog.TitleLabel.Text = eventValue.Title;
        dialog.HeaderLabel.Text = eventValue.Description;
        dialog.Window.Visible = true;
        dialog._unitInfoShown = false;
    }
}
