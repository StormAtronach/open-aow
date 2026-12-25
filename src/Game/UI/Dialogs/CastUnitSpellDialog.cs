// Translated from AoWCastUnitSpellDlg.pas.
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Game.Units;
using Aow.Graphics;
using Aow.Rtl;

namespace Aow.Game.UI.Dialogs;

// retained unit spell caster
public sealed partial class CastUnitSpellDialog(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Window Window { get; private set; } = null!;
    public Panel UnitPanel { get; private set; } = null!;
    public Panel TopPanel { get; private set; } = null!;
    public Label SpellUpkeepLabel { get; private set; } = null!;
    public Label SpellManaLabel { get; private set; } = null!;
    public Label CastingManaLabel { get; private set; } = null!;
    public Label SpellNameLabel { get; private set; } = null!;
    public Label CasterNameLabel { get; private set; } = null!;
    public Label CastingPointsLabel { get; private set; } = null!;
    public CheckBox Unit1CheckBox { get; private set; } = null!;
    public CheckBox Unit2CheckBox { get; private set; } = null!;
    public CheckBox Unit3CheckBox { get; private set; } = null!;
    public CheckBox Unit4CheckBox { get; private set; } = null!;
    public CheckBox Unit5CheckBox { get; private set; } = null!;
    public CheckBox Unit6CheckBox { get; private set; } = null!;
    public CheckBox Unit7CheckBox { get; private set; } = null!;
    public CheckBox Unit8CheckBox { get; private set; } = null!;
    public Image SpellFrame { get; private set; } = null!;
    public Image FaceFrame { get; private set; } = null!;
    public Label SelectionInfoLabel { get; private set; } = null!;

    // The caster that the open window shows. MapEvents.ShowUnitSpellCaster sets it and the hide clears it.
    [AllowNull] public UnitSpellCaster Caster { get => field!; set; }
    public UnitSpellCaster? CasterOrNull => Caster;

    // AoWCastUnitSpellDlg.pas:79
    public void ClearCaster()
    {
        _ = (CasterOrNull?.Release());
        Caster = null;
    }

    // AoWCastUnitSpellDlg.pas:85
    public void DrawUnit(int index, int X, int Y, ref LockedSurface surface)
    {
        UnitShowInfo info;
        if (index < Caster.TargetUnits.GetCount())
        {
            Rect oldClip = surface.ClipRectangle;
            Rect rectangle = new(X + 5, Y + 4, X + 46, Y + 56);
            if (!surface.TryNarrowClip(rectangle))
            {
                return;
            }

            Units.Alignment alignment = Caster.TargetUnits.GetUnit(index).GetAlignment();
            if ((int)alignment < UI.Graphics.UnitBackgrounds.Count)
            {
                LibraryImage? image = ImageDraw.Required(UI.Graphics.UnitBackgrounds, index: (int)alignment);
                image.ShowClipped(X + 25 - (image.Width / 2), Y + 30 - (image.Height / 2), lockedSurface: surface);
            }

            info = default;
            info.Direction = 3;
            info.Overlays = UnitOverlayModes.HitPoints | UnitOverlayModes.Rank;
            _ = Caster.TargetUnits.GetUnit(index).Show(X - 8, Y - 4, lockedSurface: surface, info);
            if (((Caster.ValidSelection >>> index) & 1) == 0)
            {
                LibraryImage? image = ImageDraw.Required(UI.Graphics.UnitBackgrounds, index: 7);
                image.ShowClipped(X + 25 - (image.Width / 2), Y + 30 - (image.Height / 2), lockedSurface: surface);
            }

            surface.ClipRectangle = oldClip;
        }
    }

    // AoWCastUnitSpellDlg.pas:111
    public void CloseClick()
    {
        UI.General.PlayButtonSound(0);
        Window.Visible = false;
    }

    // AoWCastUnitSpellDlg.pas:117
    public void CastButClick()
    {
        string reason = "";
        UI.General.PlayButtonSound(0);
        if (!Window.ValidateSubject())
        {
            return;
        }

        if (Caster.CanCast(ref reason))
        {
            _ = Caster.Cast();
            Window.Visible = false;
        }
        else
        {
            UI.Engine.StrategicMap.ShowMessage(reason);
        }
    }

    // AoWCastUnitSpellDlg.pas:163
    public void FaceFramePreDraw(LockedSurface surface)
    {
        Rect r = default;
        Troop? u = UI.Engine.StrategicMap.UnitControl.FindUnit(Caster.CasterSourceId);
        if (u is not null)
        {
            if (u.GetFace() is not null)
            {
                // The test above found the face.
                r.Left = FaceFrame.WinLeft + TopPanel.AbsoluteLeft;
                r.Right = r.Left + FaceFrame.WinWidth;
                r.Top = FaceFrame.WinTop + TopPanel.AbsoluteTop;
                r.Bottom = r.Top + FaceFrame.WinHeight;

                u.GetFace()!.ShowStretched(r, lockedSurface: surface);
            }
        }
    }

    // AoWCastUnitSpellDlg.pas:188
    public void U1Draw()
    {
    }

    // AoWCastUnitSpellDlg.pas:191
    public void SpellFrPreDraw(LockedSurface surface)
    {
        Rect r = default;
        if (CasterOrNull is not null)
        {
            Spell? spell = UI.Engine.GamePack.SpellControl[Caster.CasterSpellId];
            if (spell is not null)
            {
                r.Left = SpellFrame.WinLeft + TopPanel.AbsoluteLeft;
                r.Right = r.Left + SpellFrame.WinWidth;
                r.Top = SpellFrame.WinTop + TopPanel.AbsoluteTop;
                r.Bottom = r.Top + SpellFrame.WinHeight;

                if (spell.CastImages.GetImageSequence(10) is not null)
                {
                    _ = spell.CastImages.Show(10, r.Left + 5, r.Top + 15, frame: 0, lockedSurface: surface);
                }
            }
        }
    }

    // AoWCastUnitSpellDlg.pas:214
    public void DlgHide() => ClearCaster();

    // AoWCastUnitSpellDlg.pas:219
    public void DlgUpdate() => _ = Window.ValidateSubject();

    public void U1Change(CheckBox sender, int slot)
    {
        if (!Window.ValidateSubject())
        {
            return;
        }

        int oldSelection = Caster.SelectionMask;
        int bit = 1 << slot;
        Caster.SetSelection((sender.Checked
            ? Caster.AllowMultipleTargets ? Caster.SelectionMask | bit : bit
            : Caster.SelectionMask & ~bit).TruncateToByte());
        CheckBox[] checks = [Unit1CheckBox, Unit2CheckBox, Unit3CheckBox, Unit4CheckBox, Unit5CheckBox, Unit6CheckBox, Unit7CheckBox, Unit8CheckBox];
        for (int i = 0; i < checks.Length; i++)
        {
            checks[i].Checked = (Caster.SelectionMask & (1 << i)) != 0;
        }

        if (Caster.SelectionMask != oldSelection)
        {
            UI.General.PlayButtonSound(sender.Checked ? 1 : 2);
        }

        if (Caster.SelectionMask == 0)
        {
            SelectionInfoLabel.Text = "";
            return;
        }
        string reason = "";
        SelectionInfoLabel.TextColor = Caster.CanCast(ref reason) ? Color.Black : new Color(149, 0, 0);
        // AoW.exe loads the two-byte separator
        SelectionInfoLabel.Text = $"{UI.Engine.TranslateResourceString(s_requiredManaText)}: {Caster.GetRequiredMana().ToString(CultureInfo.InvariantCulture)}";
    }

    // AoWCastUnitSpellDlg.pas:183
    public void U1PreDraw(CheckBox sender, LockedSurface surface, int slot)
        => DrawUnit(slot, UnitPanel.AbsoluteLeft + sender.WinLeft, UnitPanel.AbsoluteTop + sender.WinTop, ref surface);

    private static readonly string s_requiredManaText = "Required Mana";
}
