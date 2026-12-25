#nullable disable warnings
// Translated from AoWSendEmailGameDlg.pas.
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Game.World.Map;
using Aow.Rtl;

using static Aow.Rtl.DelphiStrings;

namespace Aow.Game.UI.Dialogs;

// callback, send event
public sealed partial class SendEmailGameDialog(UIContext ui) : UIModule(ui)
{
    public Window Window { get; private set; }
    public Edit EmailAddressEdit { get; private set; }
    public CheckBox ManualCheckBox { get; private set; }
    public CheckBox AutomatedCheckBox { get; private set; }
    public Label RecipientNameLabel { get; private set; }

    private ExecuteDoneEvent? _done;
    private SendEmailGameEventLog? _sendEvent;

    // AoWSendEmailGameDlg.pas:63
    public void FinishDialog()
    {
        Window.Visible = false;
        ExecuteDoneEvent? done = _done;
        EventLog? eventValue = _sendEvent;
        _done = null;
        _sendEvent = null;
        done?.Invoke(eventValue);

        _ = (eventValue?.Release());
    }

    // AoWSendEmailGameDlg.pas:77
    public void ShowSendDialog(SendEmailGameEventLog eventValue, ExecuteDoneEvent done)
    {
        EventWindows.CloseForNextLog(Window, holdsLog: () => _sendEvent is not null, finish: FinishDialog);
        _done = done;
        _ = eventValue.AddRef();
        _sendEvent = eventValue;
        SendEmailGameEventLog sendEmailGameEventLog = _sendEvent;
        StrategicMap strategicMap = UI.Engine.StrategicMap;
        Player? player = strategicMap.Players.GetPlayers(_sendEvent.SendPlayer);
        EmailAddressEdit.Text = player.PbemSettings.EmailGame.EmailAddress;
        // { Original reuses the resource-string temporary for the formatted text. }
        string nameEx = strategicMap.Players.GetPlayers(_sendEvent.SendPlayer).GetNameWithRace();
        string format = AbilityRules.Format(UI.Engine.TranslateResourceString(s_nextPlayerFormat), arguments: [nameEx]);
        RecipientNameLabel.Text = format;
        if (sendEmailGameEventLog.Mode == 2)
        {
            string smtpServer = UI.Engine.Registry.GetSmtpServer();
            AutomatedCheckBox.Checked = !IsEmpty(smtpServer);
            string fRegistrySmtpServer = UI.Engine.Registry.GetSmtpServer();
            ManualCheckBox.Checked = IsEmpty(fRegistrySmtpServer);
        }
        else
        {
            AutomatedCheckBox.Checked = sendEmailGameEventLog.Mode == 0;
            ManualCheckBox.Checked = sendEmailGameEventLog.Mode == 1;
        }

        Window.Visible = true;
    }

    // AoWSendEmailGameDlg.pas:102
    public void DlgHide() => FinishDialog();

    // AoWSendEmailGameDlg.pas:107
    public void OKBtnClick()
    {
        if (AutomatedCheckBox.Checked)
        {
            _sendEvent.Mode = 0;
        }

        if (ManualCheckBox.Checked)
        {
            _sendEvent.Mode = 1;
        }

        Window.Visible = false;
    }

    // AoWSendEmailGameDlg.pas:114
    public void ExitBtnClick()
    {
        _sendEvent.Mode = 2;
        Window.Visible = false;
    }

    // AoWSendEmailGameDlg.pas:120
    public void EmailAddressEditChange() => UI.Engine.StrategicMap.Players.GetPlayers(_sendEvent.SendPlayer).PbemSettings.EmailGame.EmailAddress = EmailAddressEdit.Text;

    // AoWSendEmailGameDlg.pas:125
    public void DlgKeyDown(in int key, ShiftStates shift)
    {
        if (key == 27)
        {
            Window.Visible = false;
        }
    }

    private static readonly string s_nextPlayerFormat = "Next Player: %s";
}
