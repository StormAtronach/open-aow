// Translated from AoWCityRebelDlg.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Game.Events;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;

using Aow.Rtl;

namespace Aow.Game.UI.Dialogs;

// completion callback. city-rebellion event
public sealed partial class CityRebelDialog(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Window RebelWindow { get; private set; } = null!;
    public Label CityNameLabel { get; private set; } = null!;

    private ExecuteDoneEvent? _close;

    // The log that the open window shows. ShowRebellion sets it and the hide clears it.
    [AllowNull]
    private CityRebellionEventLog Event { get => field!; set; }

    private CityRebellionEventLog? EventOrNull => Event;

    // AoWCityRebelDlg.pas:49
    public void ClearEvent()
    {
        ExecuteDoneEvent? notify = _close;
        CityRebellionEventLog? eventValue = EventOrNull;
        _close = null;
        Event = null;
        // The Show method sets the callback and the log together.
        notify?.Invoke(eventValue!);

        _ = (eventValue?.Release());
    }

    // AoWCityRebelDlg.pas:60
    public void CloseClick()
    {
        UI.General.PlayButtonSound(0);
        RebelWindow.Visible = false;
    }

    // AoWCityRebelDlg.pas:66
    public void CenterButClick()
    {
        UI.General.PlayButtonSound(0);
        CityRebellionEventLog cityRebellionEventLog = Event;
        UI.Engine.StrategicMap.CenterViewTo(cityRebellionEventLog.Location.X, cityRebellionEventLog.Location.Y, cityRebellionEventLog.Location.MapLevel);
    }

    // AoWCityRebelDlg.pas:72
    public void RebelWinHide() => ClearEvent();

    // AoWCityRebelDlg.pas:77
    public void RebelWinKeyDown(in int key, ShiftStates shift)
    {
        if (key is 27 or 32)
        {
            RebelWindow.Visible = false;
        }
    }

    internal static void ShowRebellion(CityRebelDialog dialog, CityRebellionEventLog eventValue, ExecuteDoneEvent? done)
    {
        EventWindows.CloseForNextLog(dialog.RebelWindow, holdsLog: () => dialog.EventOrNull is not null, finish: dialog.ClearEvent);
        dialog._close = done;
        _ = eventValue.AddRef();
        dialog.Event = eventValue;
        dialog.CityNameLabel.Text = dialog.Event.CityName;
        dialog.RebelWindow.Visible = true;
    }
}
