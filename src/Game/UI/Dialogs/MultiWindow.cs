// Translated from AOWMultiWin.pas.
using Aow.Game.Magic.Abilities;
using Aow.Game.Saves;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Rtl;
using static Aow.Rtl.DelphiStrings;
using static Aow.Rtl.LegacyApplication;

namespace Aow.Game.UI.Dialogs;

// pending map, menu animation height
public sealed partial class MultiWindow(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Panel JoinPanel { get; private set; } = null!;
    public ListBox GamesList { get; private set; } = null!;
    public Button JoinButton { get; private set; } = null!;
    public Panel MultiPanel { get; private set; } = null!;
    public Panel GamePanel { get; private set; } = null!;
    public Button TcpButton { get; private set; } = null!;
    public Button IpxButton { get; private set; } = null!;
    public Panel TcpPanel { get; private set; } = null!;
    public Edit TcpNameEdit { get; private set; } = null!;
    public Edit IPAddressEdit { get; private set; } = null!;
    public Panel LanPanel { get; private set; } = null!;
    public Panel BottomPanel { get; private set; } = null!;
    public Edit IpxNameEdit { get; private set; } = null!;
    public Panel EmailPanel { get; private set; } = null!;

    private string _pendingMap = "";
    private int _menuHeight;

    // AOWMultiWin.pas:362
    public int ConnectProvider(ConnectionType kind)
    {
        int i = 0;
        int found = -1;
        int result = 0;
        while (i < UI.SetupEvents.DirectPlay.ConnectionItems.Count)
        {
            // No slot of the connection list is empty.
            if (UI.SetupEvents.DirectPlay.ConnectionItems[i]!.FType == kind)
            {
                found = i;
                i = UI.SetupEvents.DirectPlay.ConnectionItems.Count;
            }

            i++;
        }

        if (found > -1)
        {
            UI.SetupEvents.DirectPlay.TCPPort = IPAddressEdit.Text;
            result = UI.SetupEvents.DirectPlay.Connect(found);
            // The port's own message. The offline component never connects, and the caller
            // leaves the window as it is when the connection fails.
            if (result != 0)
            {
                ShowMessage(NetworkPlayNotAvailableText);
            }
        }

        return result;
    }

    // AOWMultiWin.pas:385
    public bool ValidateEmail()
    {
        if (IsEmpty(UI.Engine.Registry.GetLocalEmailAddress()))
        {
            MessageDialog.ResetMessageDialog(UI.MessageDialog);
            _ = UI.MessageDialog.MessageMemo.Items.Add("");
            string pleaseSetupEmailSettingsFirst = UI.Engine.TranslateResourceString(s_pleaseSetupEmailSettingsFirstText);
            _ = UI.MessageDialog.MessageMemo.Items.Add(pleaseSetupEmailSettingsFirst);
            UI.MessageDialog.OKPanel.Visible = true;
            UI.MessageDialog.Window.Visible = true;
            return false;
        }
        else
        {
            return true;
        }
    }

    // AOWMultiWin.pas:103
    public void BackButtonClick()
    {
        UI.General.PlayButtonSound(0);
        if (UI.SetupEvents.DirectPlay.Connected)
        {
            UI.SetupEvents.DirectPlay.DisConnect();
        }

        UI.TitleWindow.MainWindow.Visible = false;
        MultiPanel.Visible = false;
        UI.TitleScene.ShowScene(true);
    }

    // AOWMultiWin.pas:142
    public void JoinBtnClick()
        /* TODO: Implement aowDPlayComp.JoinSession in the platform or editor service. */
        => throw new NotImplementedException();

    // AOWMultiWin.pas:157
    public void GamesLBChange() => JoinButton.Visible = GamesList.Selected > -1;

    // AOWMultiWin.pas:163
    public void BackBtnClick()
        /* TODO: Implement aowDPlayComp.GetSessions in the platform or editor service. */
        => throw new NotImplementedException();

    // AOWMultiWin.pas:175
    public void TCPBtnClick()
    {
        UI.General.PlayButtonSound(0);
        GamePanel.Visible = false;
        TcpPanel.Visible = true;
    }

    // AOWMultiWin.pas:183
    public void IPXBtnClick()
    {
        UI.General.PlayButtonSound(0);
        GamePanel.Visible = false;
        LanPanel.Visible = true;
    }

    // AOWMultiWin.pas:191
    public void CancelTCPClick()
    {
        UI.General.PlayButtonSound(0);
        GamePanel.Visible = true;
        TcpPanel.Visible = false;
        LanPanel.Visible = false;
    }

    // AOWMultiWin.pas:200
    public void FindClick()
    {
        UI.General.PlayButtonSound(0);
        if (ConnectProvider(ConnectionType.TCP) == 0)
        {
            UI.SetupEvents.DirectPlay.PlayerName = TcpNameEdit.Text;
            TcpPanel.Visible = false;
            JoinPanel.Visible = true;
            GamesList.Items.Clear();
            GamesList.Sized = false;
        }
    }

    // A file failure is shown before the scenario dialog opens. A false result that is not a file
    // failure leaves the failure record as it was.
    private void PickPendingMap()
    {
        if (IsEmpty(_pendingMap))
        {
            return;
        }

        FileLogRecord? previousFailure = FileBoundary.LastFailure;
        bool picked = false;
        try
        {
            picked = UI.SetupEvents.SetupControl.PickMap(_pendingMap);
        }
        finally
        {
            // The drop is recorded before the host branch. A throw in that branch still shows it.
            UI.FileDialogWindow.PresentIfNewFailure(_pendingMap, previousFailure: previousFailure, picked: picked);
        }
    }

    // AOWMultiWin.pas:215
    public void HostClick()
    {
        UI.General.PlayButtonSound(0);
        if (ConnectProvider(ConnectionType.TCP) == 0)
        {
            UI.SetupEvents.DirectPlay.PlayerName = TcpNameEdit.Text;
            UI.SetupEvents.DirectPlay.SessionName = AbilityRules.Format(UI.Engine.TranslateResourceString(s_playerGameFormat), arguments: [TcpNameEdit.Text]);
            if (UI.SetupEvents.DirectPlay.CreateSession() == 0)
            {
                MultiPanel.Visible = false;
                _ = UI.SetupEvents.SetupControl.BeginHosting(UI.SetupEvents.DirectPlay.PlayerName, mode: 1, remoteId: UI.SetupEvents.DirectPlay.PlayerID);
                PickPendingMap();
                UI.ScenarioSetup.Execute(UI.SetupEvents.SetupControl);
            }
        }
    }

    // AOWMultiWin.pas:232
    public void IPXNameChange() => TcpNameEdit.Text = IpxNameEdit.Text;

    // AOWMultiWin.pas:238
    public void TCPNameChange() => IpxNameEdit.Text = TcpNameEdit.Text;

    // AOWMultiWin.pas:244
    public void LANFindClick()
        /* TODO: Implement aowDPlayComp.PlayerName in the platform or editor service. */
        => throw new NotImplementedException();

    // AOWMultiWin.pas:259
    public void LANHostClick()
        /* TODO: Implement aowDPlayComp.PlayerName in the platform or editor service. */
        => throw new NotImplementedException();

    // AOWMultiWin.pas:276
    public void SingleBtnClick()
    {
        UI.General.PlayButtonSound(0);
        MultiPanel.Visible = false;
        _ = UI.SetupEvents.SetupControl.BeginHosting("", mode: 0, remoteId: 0);
        PickPendingMap();
        UI.ScenarioSetup.Execute(UI.SetupEvents.SetupControl);
    }

    // AOWMultiWin.pas:285
    public void ModemButtonClick() => UI.General.PlayButtonSound(0);

    // AOWMultiWin.pas:291
    public void DirectButtonClick() => UI.General.PlayButtonSound(0);

    // AOWMultiWin.pas:297
    public void EmailBtnClick()
    {
        UI.General.PlayButtonSound(0);
        GamePanel.Visible = false;
        EmailPanel.Visible = true;
    }

    // AOWMultiWin.pas:305
    public void CancelOKButClick() => UI.General.PlayButtonSound(0);

    // AOWMultiWin.pas:311
    public void CancelPBEMBtnClick()
    {
        GamePanel.Visible = true;
        EmailPanel.Visible = false;
    }

    // AOWMultiWin.pas:318
    public void CheckEmailBtnClick()
    {
        if (ValidateEmail())
        {
            UI.Pop3Dialog.ShowDialog();
        }
    }

    // AOWMultiWin.pas:323
    public void NewPBEMGameBtnClick()
    {
        if (ValidateEmail())
        {
            MultiPanel.Visible = false;
            _ = UI.SetupEvents.SetupControl.BeginHosting("", mode: 2, remoteId: 0);
            PickPendingMap();
            UI.ScenarioSetup.Execute(UI.SetupEvents.SetupControl);
        }
    }

    // AOWMultiWin.pas:334
    public void LoadPBEMGameBtnClick()
    {
        UI.FileDialogWindow.Mode = 0;
        UI.FileDialogWindow.Window.Visible = true;
        _ = RtlHost.Files.SetCurrentDirectory($"{UI.Engine.StartupDirectory}EmailIn\\");
        UI.FileDialogWindow.FindFiles();
    }

    // AOWMultiWin.pas:343
    public void EmailSettingsBtnClick() => EmailSettingsDialog.ShowEmailSettings(UI.EmailSettingsDialog);

    // AOWMultiWin.pas:349
    public void HeatNetBtnClick()
    {
        // The full version starts GOTOHEAT.EXE from the game folder and ends the game when it
        // starts. The installed game has no GOTOHEAT.EXE, so the original does nothing there.
        if (UI.Engine.Demo)
        {
            UI.MessageDialog.ShowDemoMessage();
        }
    }

    private static readonly string s_pleaseSetupEmailSettingsFirstText = "Please setup email settings first!";

    private static readonly string s_playerGameFormat = "%s's Game";

    internal const string NetworkPlayNotAvailableText = "Network play is not available in this version.";
}
