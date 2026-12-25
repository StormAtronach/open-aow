// Translated from AoWSendEmailGameDlg.pas.
using System.Diagnostics.CodeAnalysis;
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
    // InitializeComponent sets every layout member before the module runs.
    public Window Window { get; private set; } = null!;
    public Edit EmailAddressEdit { get; private set; } = null!;
    public CheckBox ManualCheckBox { get; private set; } = null!;
    public CheckBox AutomatedCheckBox { get; private set; } = null!;
    public Label RecipientNameLabel { get; private set; } = null!;

    private ExecuteDoneEvent? _done;

    // The log that the open window shows. ShowSendDialog sets it and the hide clears it.
    [AllowNull]
    private SendEmailGameEventLog SendEvent { get => field!; set; }

    private SendEmailGameEventLog? SendEventOrNull => SendEvent;

    // AoWSendEmailGameDlg.pas:63
    public void FinishDialog()
    {
        Window.Visible = false;
        ExecuteDoneEvent? done = _done;
        EventLog? eventValue = SendEventOrNull;
        _done = null;
        SendEvent = null;
        // The dialog stores the callback and its event together.
        done?.Invoke(eventValue!);

        _ = (eventValue?.Release());
    }

    // AoWSendEmailGameDlg.pas:77
    public void ShowSendDialog(SendEmailGameEventLog eventValue, ExecuteDoneEvent? done)
    {
        EventWindows.CloseForNextLog(Window, holdsLog: () => SendEventOrNull is not null, finish: FinishDialog);
        _done = done;
        _ = eventValue.AddRef();
        SendEvent = eventValue;
        SendEmailGameEventLog sendEmailGameEventLog = SendEvent;
        StrategicMap strategicMap = UI.Engine.StrategicMap;
        Player? player = strategicMap.Players.GetPlayers(SendEvent.SendPlayer);
        EmailAddressEdit.Text = player.PbemSettings.EmailGame.EmailAddress;
        // { Original reuses the resource-string temporary for the formatted text. }
        string nameEx = strategicMap.Players.GetPlayers(SendEvent.SendPlayer).GetNameWithRace();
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
            SendEvent.Mode = 0;
        }

        if (ManualCheckBox.Checked)
        {
            SendEvent.Mode = 1;
        }

        Window.Visible = false;
    }

    // AoWSendEmailGameDlg.pas:114
    public void ExitBtnClick()
    {
        // The window is open only while it holds its event.
        SendEvent.Mode = 2;
        Window.Visible = false;
    }

    // AoWSendEmailGameDlg.pas:120. The window is open only while it holds its event.
    public void EmailAddressEditChange() => UI.Engine.StrategicMap.Players.GetPlayers(SendEvent.SendPlayer).PbemSettings.EmailGame.EmailAddress = EmailAddressEdit.Text;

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
