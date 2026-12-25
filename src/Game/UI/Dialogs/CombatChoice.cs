// Translated from TCFCDlg.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Game.World.Map;
using Aow.Rtl;
using static Aow.Rtl.DelegateRoutines;

namespace Aow.Game.UI.Dialogs;

// combat request, completion event
public sealed partial class CombatChoice(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Window Window { get; private set; } = null!;
    public Button FightButton { get; private set; } = null!;
    public Button CancelButton { get; private set; } = null!;
    public CheckBox TacticalCombatCheckBox { get; private set; } = null!;
    public UserDrawBox MapView { get; private set; } = null!;

    // The request that the open window shows. ShowCombatType sets it and the hide clears it.
    [AllowNull]
    private CombatTypeRequestEventLog Request { get => field!; set; }

    private CombatTypeRequestEventLog? RequestOrNull => Request;

    private NotifyEvent<object>? _done;

    // TCFCDlg.pas:119
    public void Finish()
    {
        UI.General.Manager.OverlayPriority = 0;
        NotifyEvent<object>? done = _done;
        CombatTypeRequestEventLog? request = RequestOrNull;
        _done = null;
        Request = null;
        // The Show method sets the callback and the request together.
        done?.Invoke(request!);

        _ = (request?.Release());
    }

    // TCFCDlg.pas:57
    public void CancelBtnClick()
    {
        UI.General.PlayButtonSound(0);
        Request.Select(0);
        Window.Visible = false;
    }

    // TCFCDlg.pas:64
    public void FightBtnClick()
    {
        UI.General.PlayButtonSound(0);
        Window.Visible = false;
    }

    // TCFCDlg.pas:70
    public void FCchkChange(CheckBox sender)
    {
        CheckBox checkBox = sender;
        if (checkBox.Checked)
        {
            Request.Select(CombatType.Fast);
        }

        if (checkBox.Checked)
        {
            UI.General.PlayButtonSound(1);
        }
        else
        {
            UI.General.PlayButtonSound(2);
        }
    }

    // TCFCDlg.pas:79
    public void TCchkChange(CheckBox sender)
    {
        CheckBox checkBox = sender;
        if (checkBox.Checked)
        {
            Request.Select(CombatType.Tactical);
        }

        if (checkBox.Checked)
        {
            UI.General.PlayButtonSound(1);
        }
        else
        {
            UI.General.PlayButtonSound(2);
        }
    }

    // TCFCDlg.pas:88
    public void MapViewDraw(UserDrawBox sender, LockedSurface lockedSurface)
    {
        Rect r = new(Window.WinLeft + sender.WinLeft, Window.WinTop + sender.WinTop, Window.WinLeft + sender.WinLeft + sender.WinWidth, Window.WinTop + sender.WinTop + sender.WinHeight);
        int w = r.Right - r.Left;
        int h = r.Bottom - r.Top;
        HexGeometry.HexToPixel(Request.Location.X, Request.Location.Y, out int x, out int y);
        x = x + 16 - (w >>> 1);
        y = y + 16 - (h >>> 1);
        if (x < 16)
        {
            x = 16;
        }

        if (y < 16)
        {
            y = 16;
        }

        LockedSurface viewSurfaceDescription = LockedSurface.CreateFrom(lockedSurface, region: r);
        _ = UI.Engine.StrategicMap.SetViewPort(x, y, mapLevel: Request.Location.MapLevel, r.Right - r.Left, r.Bottom - r.Top);
        UI.Engine.StrategicMap.UpdateStaticScene();
        UI.Engine.StrategicMap.UpdateDynamicScene();
        UI.Engine.StrategicMap.DrawStaticScene(in viewSurfaceDescription);
        UI.Engine.StrategicMap.DrawDynamicScene(ref viewSurfaceDescription);
    }

    // TCFCDlg.pas:113
    public void MapViewUpdate() => MapView.IsDrawn = MapView.IsDrawn && (UI.Engine.StrategicMap.Frame & 1) != 0;

    // TCFCDlg.pas:116
    public void DlgHide() => Finish();

    // TCFCDlg.pas:133
    public void TCchkDoubleClick(CheckBox sender)
    {
        if (sender.Checked)
        {
            Request.Select(CombatType.Tactical);
        }

        Window.Visible = false;
    }

    // TCFCDlg.pas:139
    public void FCchkDoubleClick(CheckBox sender)
    {
        if (sender.Checked)
        {
            Request.Select(CombatType.Fast);
        }

        Window.Visible = false;
    }

    internal static void ShowCombatType(CombatChoice dialog, CombatTypeRequestEventLog eventValue, ExecuteDoneEvent? done)
    {
        EventWindows.CloseForNextLog(dialog.Window, holdsLog: () => dialog.RequestOrNull is not null, finish: dialog.Finish);
        if (dialog.UI.ConfirmationDialog.SkipCombatChoice)
        {
            if (dialog.TacticalCombatCheckBox.Checked)
            {
                eventValue.Select(CombatType.Tactical);
            }
            else
            {
                eventValue.Select(CombatType.Fast);
            }

            // The move that asks for the combat type waits for the answer.
            done!(eventValue);
        }
        else
        {
            _ = eventValue.AddRef();
            dialog.Request = eventValue;
            dialog._done = RebindDelegate<NotifyEvent<object>>(done);
            dialog.UI.General.Manager.OverlayPriority = 49;
            if (dialog.TacticalCombatCheckBox.Checked)
            {
                eventValue.Select(CombatType.Tactical);
            }
            else
            {
                eventValue.Select(CombatType.Fast);
            }

            if (dialog.UI.Engine.StrategicMap.Players.GetPlayers(dialog.Request.AttackerPlayer).PlayerType == PlayerType.Human)
            {
                dialog.CancelButton.Visible = true;
                dialog.FightButton.Alignment.AlignWidth = AlignWidth.Left;
            }
            else
            {
                dialog.CancelButton.Visible = false;
                dialog.FightButton.Alignment.AlignWidth = AlignWidth.Center;
            }

            dialog.Window.ReAlign();
            dialog.Window.Visible = true;
            dialog.UI.Engine.StrategicMap.TutorialControl.ShowMessage(61, immediate: true, onceOnly: true);
        }
    }
}
