// Translated from AoWArenaDlg.pas.
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Events;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Graphics;
using Aow.Rtl;
using static Aow.Rtl.DelphiAssert;

namespace Aow.Game.UI.Dialogs;

// arena event. completion callback
public sealed partial class ArenaDialog(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Window Window { get; private set; } = null!;
    public Panel UnitPanel { get; private set; } = null!;
    public CheckBox Unit1CheckBox { get; private set; } = null!;
    public CheckBox Unit2CheckBox { get; private set; } = null!;
    public CheckBox Unit3CheckBox { get; private set; } = null!;
    public CheckBox Unit4CheckBox { get; private set; } = null!;
    public CheckBox Unit5CheckBox { get; private set; } = null!;
    public CheckBox Unit6CheckBox { get; private set; } = null!;
    public CheckBox Unit7CheckBox { get; private set; } = null!;
    public CheckBox Unit8CheckBox { get; private set; } = null!;
    public Label SelectionInfoLabel { get; private set; } = null!;
    public UserDrawBox MapView { get; private set; } = null!;

    // The log that the open window shows. ShowArena sets it and the hide clears it.
    [AllowNull]
    private EnterArenaEventLog Event { get => field!; set; }

    private EnterArenaEventLog? EventOrNull => Event;

    private ExecuteDoneEvent? _close;

    // AoWArenaDlg.pas:104
    public void DrawUnit(int index, int X, int Y, ref LockedSurface lockedSurface)
    {
        UnitShowInfo info;
        // A unit that left the game while the window is open has nothing to show.
        if (index < Event.GetCount() && Event[index] is { } u)
        {
            Rect saveRectangle = lockedSurface.ClipRectangle;
            Rect rectangle = new(X + 5, Y + 4, X + 46, Y + 56);
            if (!lockedSurface.TryNarrowClip(rectangle))
            {
                return;
            }

            Units.Alignment alignment = u.GetAlignment();
            LibraryImage? image;
            if ((byte)alignment < UI.Graphics.UnitBackgrounds.Count)
            {
                image = ImageDraw.Required(UI.Graphics.UnitBackgrounds, index: (int)alignment);
                image.ShowClipped(X + 25 - (image.Width / 2), Y + 30 - (image.Height / 2), lockedSurface);
            }

            info = default;
            info.Direction = 3;
            info.Overlays = UnitOverlayModes.HitPoints | UnitOverlayModes.Rank;
            _ = u.Show(X - 8, Y - 5, lockedSurface, info);
            if (((Event.Trainable >>> index) & 1) == 0)
            {
                image = ImageDraw.Required(UI.Graphics.UnitBackgrounds, index: 7);
                image.ShowClipped(X + 25 - (image.Width / 2), Y + 30 - (image.Height / 2), lockedSurface);
            }

            lockedSurface.ClipRectangle = saveRectangle;
            if (((Event.Trainable >>> index) & 1) != 0)
            {
                UI.Fonts.Age8.Color = Color.Black;
                int unitTrainCost = Event.Arena.UnitTrainCost(u);
                UI.Fonts.Age8.SetTextCentered(X + 25, Y + 62, text: unitTrainCost.ToString(CultureInfo.InvariantCulture), lockedSurface);
            }
        }
    }

    // AoWArenaDlg.pas:140
    public void ClearEvent()
    {
        UI.General.Manager.OverlayPriority = 0;
        ExecuteDoneEvent? notify = _close;
        EnterArenaEventLog? eventValue = EventOrNull;
        _close = null;
        Event = null;
        // The Show method sets the callback and the log together.
        notify?.Invoke(eventValue!);

        _ = (eventValue?.Release());
    }

    // AoWArenaDlg.pas:152
    public void CloseClick()
    {
        UI.General.PlayButtonSound(0);
        Window.Visible = false;
    }

    // AoWArenaDlg.pas:158
    public void SelectBtnClick()
    {
        UI.General.PlayButtonSound(0);
        if (!Window.ValidateSubject())
        {
            return;
        }

        if (Event.Train(out string reason))
        {
            Window.Visible = false;
        }
        else
        {
            UI.Engine.StrategicMap.ShowWarning(reason);
        }
    }

    // AoWArenaDlg.pas:170
    public void U1Change(CheckBox sender, int slot)
    {
        if (sender.Checked)
        {
            Event.SetSelection((Event.Selection | (1 << slot)).TruncateToByte());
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
        if ((Event.Trainable & (1 << slot)) != 0)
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
            SelectionInfoLabel.TextColor = Event.CanTrain(ref reason) ? Color.Black : new Color(149, 0, 0);

            string selectionInfo = Event.GetSelectionInfo();
            SelectionInfoLabel.Text = selectionInfo;
        }
        else
        {
            SelectionInfoLabel.Text = "";
        }
    }

    // AoWArenaDlg.pas:196
    public void U1PreDraw(CheckBox sender, LockedSurface lockedSurface, int slot) => DrawUnit(slot, UnitPanel.AbsoluteLeft + sender.WinLeft, UnitPanel.AbsoluteTop + sender.WinTop, ref lockedSurface);

    // AoWArenaDlg.pas:201
    public void DlgHide() => ClearEvent();

    // AoWArenaDlg.pas:206
    public void MapViewDraw(UIComponent sender, LockedSurface lockedSurface)
    {
        Rect r = new(Window.WinLeft + sender.WinLeft, Window.WinTop + sender.WinTop, Window.WinLeft + sender.WinLeft + sender.WinWidth, Window.WinTop + sender.WinTop + sender.WinHeight);
        int w = r.Right - r.Left;
        int h = r.Bottom - r.Top;
        int hexY = Event.Arena.HexY;
        HexGeometry.HexToPixel(Event.Arena.HexX, hexY, out int x, out int y);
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

        LockedSurface mapSurfaceDescription = LockedSurface.CreateFrom(lockedSurface, region: r);
        int hexLevel = Event.Arena.HexLevel;
        _ = UI.Engine.StrategicMap.SetViewPort(x, y, mapLevel: hexLevel, r.Right - r.Left, r.Bottom - r.Top);
        UI.Engine.StrategicMap.UpdateStaticScene();
        UI.Engine.StrategicMap.UpdateDynamicScene();
        UI.Engine.StrategicMap.DrawStaticScene(in mapSurfaceDescription);
        UI.Engine.StrategicMap.DrawDynamicScene(ref mapSurfaceDescription);
    }

    // AoWArenaDlg.pas:224
    public void MapViewUpdate() => MapView.IsDrawn = MapView.IsDrawn && (UI.Engine.StrategicMap.Frame & 1) != 0;

    // AoWArenaDlg.pas:229
    public void DlgDrawBack()
    {
    }

    // AoWArenaDlg.pas:232
    public void DlgKeyDown(in int key, ShiftStates shift)
    {
        if (key == 27)
        {
            Window.Visible = false;
        }
    }

    internal static void ShowArena(ArenaDialog dialog, EnterArenaEventLog eventValue, ExecuteDoneEvent? done)
    {
        EventWindows.CloseForNextLog(dialog.Window, holdsLog: () => dialog.EventOrNull is not null, finish: dialog.ClearEvent);
        Assert(dialog.EventOrNull is null, message: "", file: "AoWArenaDlg.pas", line: 94);
        ResetArena(dialog);
        dialog._close = done;
        _ = eventValue.AddRef();
        dialog.Event = eventValue;
        dialog.UI.General.Manager.OverlayPriority = 49;
        dialog.Window.HasSubject = () => dialog.EventOrNull is null || dialog.Event.HasUnitInPlay();
        dialog.Window.Visible = true;
    }

    internal static void ResetArena(ArenaDialog dialog)
    {
        dialog.Unit1CheckBox.Checked = false;
        dialog.Unit2CheckBox.Checked = false;
        dialog.Unit3CheckBox.Checked = false;
        dialog.Unit4CheckBox.Checked = false;
        dialog.Unit5CheckBox.Checked = false;
        dialog.Unit6CheckBox.Checked = false;
        dialog.Unit7CheckBox.Checked = false;
        dialog.Unit8CheckBox.Checked = false;
        dialog.SelectionInfoLabel.Text = "";
    }
}
