// Translated from AoWPartyJoin.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Game.Units;
using Aow.Game.World.Structures;
using Aow.Rtl;

namespace Aow.Game.UI.Dialogs;

// done callback, join event, details flag, selection mask, unit list, face unit
public sealed partial class PartyJoinDialog(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Panel UnitPanel { get; private set; } = null!;
    public Button MiddleButton { get; private set; } = null!;
    public Label TitleLabel { get; private set; } = null!;
    public Button RightButton { get; private set; } = null!;
    public Button LeftButton { get; private set; } = null!;
    public Window Window { get; private set; } = null!;
    public Memo JoinMemo { get; private set; } = null!;
    public Image FaceFrame { get; private set; } = null!;

    private ExecuteDoneEvent? _done;

    // The offer that the open window shows. The Show methods set it and the hide clears it.
    [AllowNull]
    private JoinEventLog JoinEvent { get => field!; set; }

    private JoinEventLog? JoinEventOrNull => JoinEvent;

    private bool _detailsOpen;
    private int _selection;
    // PartyJoinDialogCreate makes the list when the layout runs.
    private UnitUserList _units = null!;
    private Troop? _faceUnit;

    // AoWPartyJoin.pas:73
    public bool ValidateJoin()
    {
        bool result = IsOfferValid();
        if (!result)
        {
            Window.Visible = false;
        }

        return result;
    }

    // The window is open only while it holds its offer.
    private bool IsOfferValid() => JoinEvent.Validate() && JoinEvent.HasUnitInPlay();

    // AoWPartyJoin.pas:79
    public void FinishDialog()
    {
        _units.Clear();
        if (_detailsOpen)
        {
            _detailsOpen = false;
            UI.UnitWindow.MainWindow.Priority = UI.ControlWindow.MainWindow.Priority;
            UI.UnitWindow.MainWindow.Visible = false;
        }

        ExecuteDoneEvent? done = _done;
        EventLog? eventValue = JoinEventOrNull;
        _done = null;
        JoinEvent = null;
        // The dialog stores the callback and its event together.
        done?.Invoke(eventValue!);

        _ = (eventValue?.Release());
    }

    // AoWPartyJoin.pas:99
    public void DrawUnit(int index, in Rect R, ref LockedSurface surface)
    {
        UnitShowInfo info;
        if (index < _units.GetCount())
        {
            Rect oldClip = surface.ClipRectangle;
            if (!surface.TryNarrowClip(R))
            {
                return;
            }

            int x = (R.Right + R.Left) / 2;
            int y = (R.Top + R.Bottom) / 2;
            Units.Alignment alignment = _units.GetUnit(index).GetAlignment();
            if ((int)alignment < UI.Graphics.UnitBackgrounds.Count)
            {
                LibraryImage? image = ImageDraw.Required(UI.Graphics.UnitBackgrounds, index: (int)alignment);
                image.ShowClipped(x - (image.Width / 2), y - (image.Height / 2), lockedSurface: surface);
            }

            info = default;
            info.Direction = 3;
            info.Overlays = UnitOverlayModes.HitPoints | UnitOverlayModes.Rank;
            _ = _units.GetUnit(index).Show(x - 33, y - 35, lockedSurface: surface, info);
            if (((_selection >>> index) & 1) == 0)
            {
                LibraryImage? image = ImageDraw.Required(UI.Graphics.UnitBackgrounds, index: 7);
                image.ShowClipped(x - (image.Width / 2), y - (image.Height / 2), lockedSurface: surface);
            }

            surface.ClipRectangle = oldClip;
        }
    }

    // AoWPartyJoin.pas:127
    public void PartyJoinDialogCreate() => _units = new UnitUserList(null) { Holder = UI.Engine };

    // AoWPartyJoin.pas:132
    public void PartyJoinDialogDestroy() => _units?.Dispose();

    // AoWPartyJoin.pas:137
    public void LeftBtnClick()
    {
        if (ValidateJoin())
        {
            UI.General.PlayButtonSound(0);
            string reason = "";
            // ValidateJoin read the offer.
            if (!JoinEvent.Accept(ref reason))
            {
                UI.Engine.StrategicMap.ShowWarning(reason);
            }
            else
            {
                Window.Visible = false;
            }
        }
    }

    // AoWPartyJoin.pas:149
    public void MiddleBtnClick()
    {
        if (ValidateJoin())
        {
            UI.General.PlayButtonSound(0);
            string reason = "";
            // ValidateJoin read the offer.
            if (!JoinEvent.Reject(ref reason))
            {
                UI.Engine.StrategicMap.ShowWarning(reason);
            }
            else
            {
                Window.Visible = false;
            }
        }
    }

    // AoWPartyJoin.pas:161
    public void RightBtnClick()
    {
        if (ValidateJoin())
        {
            UI.General.PlayButtonSound(0);
            Window.Visible = false;
        }
    }

    // AoWPartyJoin.pas:170
    public void CloseClick()
    {
        if (ValidateJoin())
        {
            UI.General.PlayButtonSound(0);
            Window.Visible = false;
        }
    }

    // AoWPartyJoin.pas:179
    public void FaceFramePreDraw(LockedSurface surface)
    {
        Rect r = default;
        if (ValidateJoin())
        {
            r.Left = FaceFrame.WinLeft + Window.WinLeft;
            r.Right = FaceFrame.WinWidth + r.Left;
            r.Top = FaceFrame.WinTop + Window.WinTop;
            r.Bottom = FaceFrame.WinHeight + r.Top;
            _faceUnit?.GetFace()?.ShowStretched(r, lockedSurface: surface);
        }
    }

    // AoWPartyJoin.pas:194
    public void U1PreDraw(Frame sender, LockedSurface surface, int slot)
    {
        Rect r = default;
        if (ValidateJoin())
        {
            r.Left = sender.WinLeft + UnitPanel.AbsoluteLeft + 1;
            r.Right = sender.WinWidth + r.Left;
            r.Top = sender.WinTop + UnitPanel.AbsoluteTop;
            r.Bottom = sender.WinHeight + r.Top;

            DrawUnit(slot, r, ref surface);
        }
    }

    // AoWPartyJoin.pas:211
    public void U1MouseDown(MouseButton button, ShiftStates shift, int X, int Y, int slot)
    {
        if (ValidateJoin())
        {
            int count = _units.GetCount();
            if (slot < count)
            {
                Troop? troop = _units.GetUnit(slot);
                UI.General.SelectedUnit = troop;
                if (button == MouseButton.Left)
                {
                    _detailsOpen = true;
                    UI.UnitWindow.ShowUnit();
                    UI.UnitWindow.MainWindow.Priority = Window.Priority + 1;
                }
            }
        }
    }

    // AoWPartyJoin.pas:226
    public void DlgHide() => FinishDialog();

    // AoWPartyJoin.pas:231
    public void DlgKeyDown(in int key, ShiftStates shift)
    {
        if (key == 27)
        {
            Window.Visible = false;
        }
    }

    internal static void ResetPartyJoin(PartyJoinDialog dialog)
    {
        EventWindows.CloseForNextLog(dialog.Window, holdsLog: () => dialog.JoinEventOrNull is not null, finish: dialog.FinishDialog);
        dialog.LeftButton.Visible = true;
        dialog.MiddleButton.Visible = true;
        dialog.RightButton.Visible = true;
        string partyJoin = dialog.UI.Engine.TranslateResourceString(GameText.PartyJoinText);
        dialog.TitleLabel.Text = partyJoin;
    }

    internal static void UpdatePartyJoin(PartyJoinDialog dialog)
    {
        if (dialog.ValidateJoin())
        {
            dialog._units.Clear();
            // ValidateJoin read the offer.
            dialog._faceUnit = dialog.UI.Engine.StrategicMap.UnitControl.FindUnitInPlay(dialog.JoinEvent.FirstUnitId);
            dialog._selection = dialog.JoinEvent.ListJoinUnits(dialog._units);
            string text = dialog.JoinEvent.JoinMessage.Text;
            dialog.JoinMemo.Items.Text = text;
        }
    }

    internal static void ShowPartyJoin(PartyJoinDialog dialog, NegotiateRequestEventLog eventValue, ExecuteDoneEvent? done)
    {
        ResetPartyJoin(dialog);
        dialog.Window.HasSubject = () => dialog.JoinEventOrNull is null || dialog.IsOfferValid();
        dialog.Window.Visible = true;
        _ = eventValue.AddRef();
        dialog.JoinEvent = eventValue;
        dialog._done = done;
        string accept = dialog.UI.Engine.TranslateResourceString(GameText.AcceptText);
        dialog.LeftButton.Text = accept;
        string attack = dialog.UI.Engine.TranslateResourceString(GameText.AttackText);
        dialog.MiddleButton.Text = attack;
        string cancel = dialog.UI.Engine.TranslateResourceString(GameText.CancelText);
        dialog.RightButton.Text = cancel;
        UpdatePartyJoin(dialog);
        dialog.UI.Engine.StrategicMap.TutorialControl.ShowMessage(70, immediate: true, onceOnly: true);
    }

    internal static void ShowPrisonersJoin(PartyJoinDialog dialog, PrisonersJoinEventLog eventValue, ExecuteDoneEvent? done)
    {
        ResetPartyJoin(dialog);
        dialog.Window.HasSubject = () => dialog.JoinEventOrNull is null || dialog.IsOfferValid();
        dialog.Window.Visible = true;
        string prisonerLiberation = dialog.UI.Engine.TranslateResourceString(Dungeon.PrisonerLiberationText);
        dialog.TitleLabel.Text = prisonerLiberation;
        _ = eventValue.AddRef();
        dialog.JoinEvent = eventValue;
        dialog._done = done;
        string accept = dialog.UI.Engine.TranslateResourceString(GameText.AcceptText);
        dialog.LeftButton.Text = accept;
        dialog.MiddleButton.Visible = false;
        string reject = dialog.UI.Engine.TranslateResourceString(GameText.RejectText);
        dialog.RightButton.Text = reject;
        UpdatePartyJoin(dialog);
    }
}
