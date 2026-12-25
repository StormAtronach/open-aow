// Translated from AoWUnitSelDlg.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;

using Aow.Game.Magic.Abilities;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Game.Units;
using Aow.Graphics;
using Aow.Rtl;

namespace Aow.Game.UI.Dialogs;

// unit selector. retained event log
public sealed partial class UnitSelectionDialog(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Window Window { get; private set; } = null!;
    public Panel UnitPanel { get; set; } = null!;
    public Panel SourcePanel { get; private set; } = null!;
    public Label SourceNameLabel { get; private set; } = null!;
    public CheckBox Unit1CheckBox { get; set; } = null!;
    public CheckBox Unit2CheckBox { get; private set; } = null!;
    public CheckBox Unit3CheckBox { get; private set; } = null!;
    public CheckBox Unit4CheckBox { get; private set; } = null!;
    public CheckBox Unit5CheckBox { get; private set; } = null!;
    public CheckBox Unit6CheckBox { get; private set; } = null!;
    public CheckBox Unit7CheckBox { get; private set; } = null!;
    public CheckBox Unit8CheckBox { get; private set; } = null!;
    public Image SourceFace { get; private set; } = null!;
    public Label SelectionInfoLabel { get; private set; } = null!;
    public Label SelectionLabel { get; private set; } = null!;

    // The selector that the open window shows. Execute sets it and the hide clears it.
    [AllowNull]
    public UnitSelector Event { get => field!; set; }

    public UnitSelector? EventOrNull => Event;

    private UnitSelectionActivation? _eventLog;

    // AoWUnitSelDlg.pas:66
    public void DrawUnit(int index, int X, int Y, ref LockedSurface lockedSurface)
    {
        UnitShowInfo info;
        if (index < Event.Units.GetCount())
        {
            Rect saveRectangle = lockedSurface.ClipRectangle;
            Rect rectangle = new(X + 5, Y + 4, X + 46, Y + 56);
            if (!lockedSurface.TryNarrowClip(rectangle))
            {
                return;
            }

            Units.Alignment alignment = Event.Units.GetUnit(index).GetAlignment();
            LibraryImage? image;
            if ((int)alignment < UI.Graphics.UnitBackgrounds.Count)
            {
                // { D3 masks the enum index after the original full-byte guard. }
                image = ImageDraw.Required(UI.Graphics.UnitBackgrounds, index: (int)alignment);
                image.ShowClipped(X + 25 - (image.Width / 2), Y + 30 - (image.Height / 2), lockedSurface);
            }

            info = default;
            info.Direction = 3;
            info.Overlays = UnitOverlayModes.HitPoints | UnitOverlayModes.Rank;
            _ = Event.Units.GetUnit(index).Show(X - 8, Y - 5, lockedSurface, info);
            if (((Event.Selectable >>> index) & 1) == 0)
            {
                image = ImageDraw.Required(UI.Graphics.UnitBackgrounds, index: 7);
                image.ShowClipped(X + 25 - (image.Width / 2), Y + 30 - (image.Height / 2), lockedSurface);
            }

            lockedSurface.ClipRectangle = saveRectangle;
        }
    }

    // AoWUnitSelDlg.pas:177
    public void ResetSelection()
    {
        _ = (EventOrNull?.Release());
        Event = null;
        _ = (_eventLog?.Release());
        _eventLog = null;

        Unit1CheckBox.Checked = false;
        Unit2CheckBox.Checked = false;
        Unit3CheckBox.Checked = false;
        Unit4CheckBox.Checked = false;
        Unit5CheckBox.Checked = false;
        Unit6CheckBox.Checked = false;
        Unit7CheckBox.Checked = false;
        Unit8CheckBox.Checked = false;
        SelectionInfoLabel.Text = "";
    }

    // AoWUnitSelDlg.pas:186
    public void Execute(UnitSelectionActivation request)
    {
        ResetSelection();
        _ = request.AddRef();
        _eventLog = request;
        // The dialog takes its reference on the selector before it stores it. The original stored first.
        // SetUnitSelector gives the request its selector before the dialog opens.
        UnitSelector selector = request.UnitSelector!;
        _ = selector.AddRef();
        Event = selector;
        Troop? u = UI.Engine.StrategicMap.UnitControl.FindUnitInPlay(Event.SourceUnitId);
        if (u is not null)
        {
            SourcePanel.Visible = true;
            string name = u.GetName();
            SourceNameLabel.Text = name;
        }
        else
        {
            SourcePanel.Visible = false;
        }

        SelectionLabel.Text = Event.Caption;
        Window.HasSubject = () => EventOrNull is null || UI.Engine.StrategicMap.UnitControl.FindUnitInPlay(Event.SourceUnitId) is not null;
        Window.Visible = true;
    }

    // AoWUnitSelDlg.pas:95
    public void ClearEvent()
    {
        _ = (EventOrNull?.Release());
        Event = null;
        _ = (_eventLog?.Release());
        _eventLog = null;
    }

    // AoWUnitSelDlg.pas:101
    public void CloseClick()
    {
        UI.General.PlayButtonSound(0);
        Window.Visible = false;
    }

    // AoWUnitSelDlg.pas:107
    public void SelectBtnClick()
    {
        string reason = "";
        UI.General.PlayButtonSound(0);
        if (!Window.ValidateSubject())
        {
            return;
        }

        if (Event.CanSelect(ref reason))
        {
            _ = Event.Select();
            Window.Visible = false;
        }
        else
        {
            UI.Engine.StrategicMap.ShowWarning(reason);
        }
    }

    // AoWUnitSelDlg.pas:120
    public void U1Change(CheckBox sender, int slot)
    {
        if (!Window.ValidateSubject())
        {
            return;
        }

        if (sender.Checked)
        {
            if (!Event.IsCanceled)
            {
                Event.SetSelection((1 << slot).TruncateToByte());
            }
            else
            {
                Event.SetSelection((Event.Selection | (1 << slot)).TruncateToByte());
            }
        }
        else
        {
            Event.SetSelection(Event.Selection & ~(1 << slot));
        }

        Unit1CheckBox.Checked = (Event.Selection & 1) != 0;
        Unit2CheckBox.Checked = (Event.Selection & 0b0010) != 0;
        Unit3CheckBox.Checked = (Event.Selection & 0b0100) != 0;
        Unit4CheckBox.Checked = (Event.Selection & 0b1000) != 0;
        Unit5CheckBox.Checked = (Event.Selection & 0b0001_0000) != 0;
        Unit6CheckBox.Checked = (Event.Selection & 0b0010_0000) != 0;
        Unit7CheckBox.Checked = (Event.Selection & 0b0100_0000) != 0;
        Unit8CheckBox.Checked = (Event.Selection & 0b1000_0000) != 0;
        if ((Event.Selectable & (1 << slot)) != 0)
        {
            if (sender.Checked)
            {
                UI.General.PlayButtonSound(1);
            }
            else
            {
                UI.General.PlayButtonSound(2);
            }
        }

        if (Event.Selection != 0)
        {
            string reason = "";
            SelectionInfoLabel.TextColor = Event.CanSelect(ref reason) ? Color.Black : new Color(149, 0, 0);
        }
        else
        {
            SelectionInfoLabel.Text = "";
        }
    }

    // AoWUnitSelDlg.pas:146
    public void U1PreDraw(CheckBox sender, LockedSurface lockedSurface, int slot) => DrawUnit(slot, UnitPanel.AbsoluteLeft + sender.WinLeft, UnitPanel.AbsoluteTop + sender.WinTop, ref lockedSurface);

    // AoWUnitSelDlg.pas:151
    public void SourceFacePreDraw(LockedSurface lockedSurface)
    {
        Rect r = default;
        if (EventOrNull is not null)
        {
            Troop? u = UI.Engine.StrategicMap.UnitControl.FindUnitInPlay(Event.SourceUnitId);
            if (u is not null)
            {
                r.Left = SourceFace.WinLeft + SourcePanel.AbsoluteLeft;
                r.Right = SourceFace.WinWidth + r.Left;
                r.Top = SourceFace.WinTop + SourcePanel.AbsoluteTop;
                r.Bottom = SourceFace.WinHeight + r.Top;

                u.GetFace()?.ShowStretched(r, lockedSurface);
            }
        }
    }

    // AoWUnitSelDlg.pas:171
    public void DlgHide() => ClearEvent();
}
