#nullable disable warnings
// Translated from AoWMessageDlg.pas.
using Aow.Game.Events;

using Aow.Game.Magic.Abilities;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Rtl.Host;

namespace Aow.Game.UI.Dialogs;

// completion event, retained message event
public sealed partial class MessageDialog(UIContext ui) : UIModule(ui)
{
    public Window Window { get; private set; }
    public Label TitleLabel { get; private set; }
    public Panel YesNoPanel { get; private set; }
    public Panel OKPanel { get; private set; }
    public Panel OKCancelPanel { get; private set; }
    public Memo MessageMemo { get; private set; }
    public Panel YesNoCancelPanel { get; private set; }
    public Panel MemoPanel { get; private set; }
    public Panel HeaderMemoPanel { get; private set; }
    public Memo HeaderMemo { get; private set; }
    public Label HeaderLabel { get; private set; }

    private ExecuteDoneEvent? _done;
    private MessageEventLog? _event;
    private ExecuteDoneEvent? _heldDone;
    private MessageEventLog? _heldEvent;
    private bool _finishing;

    // AoWMessageDlg.pas:68
    // Hiding the window raises this method again. The second call returns. After the current
    // event's done call, a message that arrived while a notice was up is shown. The original
    // finish leaves that held message unshown (deviations.md section 133).
    public void FinishDialog()
    {
        if (GateSwitches.EmulateOriginalBugs)
        {
            if (_event is null && _heldEvent is not null)
            {
                ShowHeldMessage();
                return;
            }

            Window.Visible = false;
            ExecuteDoneEvent originalDone = _done;
            MessageEventLog originalLog = _event;
            _done = null;
            _event = null;
            originalDone?.Invoke(originalLog);
            _ = (originalLog?.Release());
            return;
        }

        if (_finishing)
        {
            return;
        }

        if (_event is null)
        {
            if (_heldEvent is not null)
            {
                ShowHeldMessage();
            }

            return;
        }

        _finishing = true;
        try
        {
            ExecuteDoneEvent done = _done;
            MessageEventLog log = _event;
            _done = null;
            _event = null;
            Window.Visible = false;
            done?.Invoke(log);
            _ = (log?.Release());
            if (_event is null && _heldEvent is not null)
            {
                ShowHeldMessage();
            }
        }
        finally
        {
            _finishing = false;
        }
    }

    // AoWMessageDlg.pas:83
    public void DlgHide() => FinishDialog();

    // AoWMessageDlg.pas:88
    public void YesBtnClick()
    {
        if (_event.Yes())
        {
            Window.Visible = false;
        }
    }

    // AoWMessageDlg.pas:93
    public void NoBtnClick()
    {
        if (_event.No())
        {
            Window.Visible = false;
        }
    }

    // AoWMessageDlg.pas:98
    public void OKBtnClick()
    {
        if (_event is not null)
        {
            if (!_event.Ok())
            {
                return;
            }

            Window.Visible = false;
            return;
        }

        if (_heldEvent is not null)
        {
            ShowHeldMessage();
            return;
        }

        Window.Visible = false;
    }

    // AoWMessageDlg.pas:105
    public void OKBtn2Click()
    {
        if (_event.Ok())
        {
            Window.Visible = false;
        }
    }

    // AoWMessageDlg.pas:110
    public void CancelBtnClick()
    {
        if (_event.Cancel())
        {
            Window.Visible = false;
        }
    }

    internal void ShowDemoMessage()
    {
        ResetMessageDialog(UI.MessageDialog);
        _ = UI.MessageDialog.MessageMemo.Items.Add("");
        string demoVersionMessage = UI.Engine.TranslateResourceString(GameText.DemoVersionMessageText);
        _ = UI.MessageDialog.MessageMemo.Items.Add(demoVersionMessage);
        UI.MessageDialog.OKPanel.Visible = true;
        UI.MessageDialog.Window.Visible = true;
    }

    internal static void ResetMessageDialog(MessageDialog dialog)
    {
        dialog.YesNoPanel.Visible = false;
        dialog.YesNoCancelPanel.Visible = false;
        dialog.OKPanel.Visible = false;
        dialog.OKCancelPanel.Visible = false;
        dialog.MessageMemo.Items.Clear();
        dialog.MemoPanel.Visible = true;
        dialog.HeaderMemoPanel.Visible = false;
        string message = dialog.UI.Engine.TranslateResourceString(GameText.MessageText);
        dialog.TitleLabel.Text = message;
    }

    internal static void ShowMessageEvent(MessageDialog dialog, MessageEventLog eventValue, ExecuteDoneEvent done)
    {
        // A notice with no event, such as the dropped-object list, stays until the player dismisses it.
        if (dialog.Window.Visible && dialog._event is null && dialog._heldEvent is null && dialog.MessageMemo.Items.Count > 0)
        {
            dialog._heldDone = done;
            _ = eventValue.AddRef();
            dialog._heldEvent = eventValue;
            return;
        }

        PresentMessageEvent(dialog, eventValue, done);
    }

    private void ShowHeldMessage()
    {
        MessageEventLog held = _heldEvent;
        ExecuteDoneEvent heldDone = _heldDone;
        _heldEvent = null;
        _heldDone = null;
        PresentMessageEvent(this, eventValue: held, done: heldDone);
        _ = held.Release();
    }

    private static void PresentMessageEvent(MessageDialog dialog, MessageEventLog eventValue, ExecuteDoneEvent done)
    {
        ResetMessageDialog(dialog);
        dialog._done = done;
        _ = eventValue.AddRef();
        dialog._event = eventValue;
        MessageEventLog log = dialog._event;
        dialog.TitleLabel.Text = log.Title;
        switch (log.Layout)
        {
            case MessageEventLogLayout.Normal:
                string text = log.Message.Text;
                dialog.MessageMemo.Items.Text = text;
                if (dialog.MessageMemo.Items.Text.Length < 80)
                {
                    dialog.MessageMemo.Items.Insert(0, value: "");
                }

                break;
            case MessageEventLogLayout.Header:
                dialog.MemoPanel.Visible = false;
                dialog.HeaderMemoPanel.Visible = true;
                dialog.HeaderLabel.Text = log.Header;
                string fMessageText = log.Message.Text;
                dialog.HeaderMemo.Items.Text = fMessageText;
                break;
            default:
                break;
        }

        switch (log.Buttons)
        {
            case MessageEventLogButtons.Ok:
                dialog.OKPanel.Visible = true;
                break;
            case MessageEventLogButtons.OkCancel:
                dialog.OKCancelPanel.Visible = true;
                break;
            case MessageEventLogButtons.YesNo:
                dialog.YesNoPanel.Visible = true;
                break;
            case MessageEventLogButtons.YesNoCancel:
                dialog.YesNoCancelPanel.Visible = true;
                break;
            default:
                break;
        }

        dialog.Window.Visible = true;
    }
}
