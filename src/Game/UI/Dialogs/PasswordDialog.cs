// Translated from AoWPasswordDlg.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Game.Events;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Rtl;

namespace Aow.Game.UI.Dialogs;

public sealed partial class PasswordDialog(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Window Window { get; private set; } = null!;
    public Label TitleLabel { get; private set; } = null!;
    public Label PasswordLabel { get; private set; } = null!;
    public Edit PasswordEdit { get; private set; } = null!;

    private ExecuteDoneEvent? _done;

    // The log that the open window shows. ShowPasswordEvent sets it and the hide clears it.
    [AllowNull]
    private PasswordEventLog PasswordEvent { get => field!; set; }

    private PasswordEventLog? PasswordEventOrNull => PasswordEvent;

    // AoWPasswordDlg.pas:43
    public void Finish()
    {
        Window.Visible = false;
        ExecuteDoneEvent? done = _done;
        PasswordEventLog? eventValue = PasswordEventOrNull;
        _done = null;
        PasswordEvent = null;
        // The dialog stores the callback and its event together.
        done?.Invoke(eventValue!);

        _ = (eventValue?.Release());
    }

    // AoWPasswordDlg.pas:42
    public void Reset()
    {
    }

    // AoWPasswordDlg.pas:55
    public void DlgHide() => Finish();

    // AoWPasswordDlg.pas:58
    public void OKBtnClick()
    {
        // The window is open only while it holds its event.
        PasswordEvent.Password = PasswordEdit.Text;
        PasswordEvent.PressedButton = PressedEventLogButton.Ok;
        Window.Visible = false;
    }

    // AoWPasswordDlg.pas:65
    public void CancelBtnClick()
    {
        // The window is open only while it holds its event.
        PasswordEvent.Password = "";
        PasswordEvent.PressedButton = PressedEventLogButton.Cancel;
        Window.Visible = false;
    }

    // AoWPasswordDlg.pas:72
    public void DlgKeyDown(in int key, ShiftStates shift)
    {
        if (key == 27)
        {
            CancelBtnClick();
        }
    }

    internal static void ShowPasswordEvent(PasswordDialog dialog, PasswordEventLog eventValue, ExecuteDoneEvent? done)
    {
        EventWindows.CloseForNextLog(dialog.Window, holdsLog: () => dialog.PasswordEventOrNull is not null, finish: dialog.Finish);
        dialog.Reset();
        dialog._done = done;
        _ = eventValue.AddRef();
        dialog.PasswordEvent = eventValue;
        PasswordEventLog log = dialog.PasswordEvent;
        dialog.TitleLabel.Text = log.Title;
        dialog.PasswordLabel.Text = log.Prompt;
        dialog.PasswordEdit.Text = log.Password;
        dialog.PasswordEdit.Redraw = true;
        dialog.Window.Visible = true;
    }
}
