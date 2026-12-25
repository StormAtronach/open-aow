// Translated from AoWDeformFaceDlg.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Game.Units;
using Aow.Rtl;

namespace Aow.Game.UI.Dialogs;

// cosmagic-surgery caster
public sealed partial class CosmagicSurgeryDialog(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Window Window { get; private set; } = null!;
    public Label UnitNameLabel { get; private set; } = null!;

    // The caster that the open window shows. Execute sets it and the hide clears it.
    [AllowNull]
    private CosmagicSurgerySpellCaster Caster { get => field!; set; }

    private CosmagicSurgerySpellCaster? CasterOrNull => Caster;

    // AoWDeformFaceDlg.pas:127
    public void Execute(CosmagicSurgerySpellCaster caster)
    {
        _ = (CasterOrNull?.Release());
        _ = caster.AddRef();
        Caster = caster;
        Troop? u = UI.Engine.StrategicMap.UnitControl.FindUnitInPlay(Caster.TargetUnitId);
        if (u is not null)
        {
            string name = u.GetName();
            UnitNameLabel.Text = name;
            Window.HasSubject = () => CasterOrNull is null || Caster.Valid();
            Window.Visible = true;
        }
        else
        {
            Window.Visible = false;
            Finish();
        }
    }

    // AoWDeformFaceDlg.pas:121
    public void Finish()
    {
        _ = (CasterOrNull?.Release());
        Caster = null;
    }

    // AoWDeformFaceDlg.pas:55
    public void CancelBtnClick()
    {
        UI.General.PlayButtonSound(0);
        Window.Visible = false;
    }

    // AoWDeformFaceDlg.pas:61
    public void CastBtnClick()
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

    // AoWDeformFaceDlg.pas:73
    public void DrawFace(Frame sender, LockedSurface lockedSurface, int offset)
    {
        int face = Caster.FaceIndex;
        while (offset < 0)
        {
            offset += 1;
            face = UI.Engine.GamePack.FaceResources.PreviousFace(face);
        }

        while (offset > 0)
        {
            offset -= 1;
            face = UI.Engine.GamePack.FaceResources.NextFace(face);
        }

        Rect r = new(Window.WinLeft + sender.WinLeft + 2, Window.WinTop + sender.WinTop, Window.WinLeft + sender.WinLeft + sender.WinWidth - 2, Window.WinTop + sender.WinTop + sender.WinHeight - 2);
        if (face != -1)
        {
            // The index is a face of the list.
            FaceResource resource = UI.Engine.GamePack.FaceResources.GetFaceResource(face)!;
            _ = resource.AddRef();
            resource.FaceImage?.ShowStretched(r, lockedSurface);
            _ = resource.Release();
        }
    }

    // AoWDeformFaceDlg.pas:104
    public void PrevFaceBtnClick()
    {
        UI.General.PlayButtonSound(0);
        int previousFace = UI.Engine.GamePack.FaceResources.PreviousFace(Caster.FaceIndex);
        Caster.FaceIndex = previousFace;
        Window.IsDrawn = false;
    }

    // AoWDeformFaceDlg.pas:111
    public void NextFaceBtnClick()
    {
        UI.General.PlayButtonSound(0);
        int nextFace = UI.Engine.GamePack.FaceResources.NextFace(Caster.FaceIndex);
        Caster.FaceIndex = nextFace;
        Window.IsDrawn = false;
    }

    // AoWDeformFaceDlg.pas:118
    public void DlgHide() => Finish();

    // AoWDeformFaceDlg.pas:142
    public void DlgKeyDown(in int key, ShiftStates shift)
    {
        if (key == 27)
        {
            Window.Visible = false;
        }
    }
}
