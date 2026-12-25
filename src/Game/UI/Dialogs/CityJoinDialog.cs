#nullable disable warnings
// Translated from AoWCityJoinDlg.pas.
using Aow.Game.Draw;
using Aow.Game.Draw.Images;

using Aow.Game.Events;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Game.World.Structures;
using Aow.Rtl;

namespace Aow.Game.UI.Dialogs;

// race, completion event, retained negotiation event
public sealed partial class CityJoinDialog(UIContext ui) : UIModule(ui)
{
    public Window Window { get; private set; }
    public Label ApproachLabel { get; private set; }
    public Frame CelticFrame { get; private set; }
    public Memo Memo { get; private set; }
    public ArnoLine CityPictureLine { get; private set; }

    private int _race;
    private ExecuteDoneEvent? _done;
    private NegotiateRequestEventLog? _event;

    // AoWCityJoinDlg.pas:55
    public void FinishDialog()
    {
        ExecuteDoneEvent? done = _done;
        NegotiateRequestEventLog? log = _event;
        _done = null;
        _event = null;
        done?.Invoke(log);

        _ = (log?.Release());
    }

    // AoWCityJoinDlg.pas:69
    public void AcceptBtnClick()
    {
        string reason = "";
        UI.General.PlayButtonSound(0);
        if (!_event.Accept(ref reason))
        {
            UI.Engine.StrategicMap.ShowWarning(reason);
        }
        else
        {
            Window.Visible = false;
        }
    }

    // AoWCityJoinDlg.pas:78
    public void AttackBtnClick()
    {
        string reason = "";
        UI.General.PlayButtonSound(0);
        if (!_event.Reject(ref reason))
        {
            UI.Engine.StrategicMap.ShowWarning(reason);
        }
        else
        {
            Window.Visible = false;
        }
    }

    // AoWCityJoinDlg.pas:87
    public void CancelBtnClick()
    {
        UI.General.PlayButtonSound(0);
        Window.Visible = false;
    }

    // AoWCityJoinDlg.pas:93
    public void DlgDrawBack(LockedSurface surface)
    {
        LibraryImage? face = UI.Engine.GamePack.RaceResources.GetRaceResource(_race).GetFace();
        face?.ShowClipped(CelticFrame.WinLeft + 10, CelticFrame.WinTop + 28, lockedSurface: surface);
    }

    // AoWCityJoinDlg.pas:102
    public void DlgHide() => FinishDialog();

    // AoWCityJoinDlg.pas:107
    public void CloseBtnClick()
    {
        UI.General.PlayButtonSound(0);
        Window.Visible = false;
    }

    // AoWCityJoinDlg.pas:113
    public void DlgKeyDown(in int key, ShiftStates shift)
    {
        if (key == 27)
        {
            Window.Visible = false;
        }
    }

    internal static void ShowCityNegotiation(CityJoinDialog dialog, NegotiateRequestEventLog eventValue, ExecuteDoneEvent done)
    {
        EventWindows.CloseForNextLog(dialog.Window, holdsLog: () => dialog._event is not null, finish: dialog.FinishDialog);
        dialog._done = done;
        _ = eventValue.AddRef();
        dialog._event = eventValue;
        NegotiateRequestEventLog log = dialog._event;
        string text = log.JoinMessage.Text;
        dialog.Memo.Items.Text = text;
        dialog.ApproachLabel.Text = log.Text;
        City? town = dialog.UI.Engine.StrategicMap.MapContainer.GetField(log.Hex.X, log.Hex.Y, log.Hex.MapLevel).FindNoneTransparentHexSprite<City>();
        if (town is null)
        {
            dialog.Window.Visible = false;
            dialog.FinishDialog();
            return;
        }

        dialog._race = town.Race;
        LibraryImage? topCityActionImage = town.GetTopCityActionImage(null);
        dialog.CityPictureLine.ImageTop = topCityActionImage;
        LibraryImage? middleCityActionImage = town.GetMiddleCityActionImage(null);
        dialog.CityPictureLine.ImageMiddle = middleCityActionImage;
        LibraryImage? bottomCityActionImage = town.GetBottomCityActionImage(null);
        dialog.CityPictureLine.ImageBottom = bottomCityActionImage;
        dialog.Window.Visible = true;
        dialog.UI.Engine.StrategicMap.TutorialControl.ShowMessage(62, immediate: true, onceOnly: true);
    }
}
