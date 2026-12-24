#nullable disable warnings
// Translated from AoWConstructDlg.pas.
using System.Globalization;
using Aow.Game.Magic.Abilities;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Game.World.Structures;
using Aow.Rtl;

namespace Aow.Game.UI.Dialogs;

// activation request
public sealed partial class ConstructDialog(UIContext ui) : UIModule(ui)
{
    public Window Window { get; private set; }
    public ListBox<ConstructionControl> ConstructionList { get; private set; }
    public ListBox ConstructionCostList { get; private set; }
    public ListBox ConstructionTurnsList { get; private set; }

    private AbilityActivation? _request;

    // AoWConstructDlg.pas:117
    public void Execute(AbilityActivation request)
    {
        _ = (_request?.Release());

        _ = request.AddRef();
        _request = request;
        if (UI.Engine.StrategicMap.UnitControl.FindUnitInPlay(_request.UnitId) is null)
        {
            Window.Visible = false;
            Finish();
            return;
        }

        UpdateConstructions();
        Window.HasSubject = () => _request is null || UI.Engine.StrategicMap.UnitControl.FindUnitInPlay(_request.UnitId) is not null;
        Window.Visible = true;
    }

    // AoWConstructDlg.pas:108
    public void Finish()
    {
        _ = (_request?.Release());
        _request = null;
    }

    // AoWConstructDlg.pas:142
    public void UpdateConstructions()
    {
        Window.IsDrawn = false;
        Troop? u = UI.Engine.StrategicMap.UnitControl.FindUnitInPlay(_request.UnitId);
        if (u is null)
        {
            Window.Visible = false;
            return;
        }

        ConstructionList.Items.Clear();
        ConstructionCostList.Items.Clear();
        ConstructionTurnsList.Items.Clear();
        ConstructionControlList controls = UI.Engine.GamePack.AbilityControl.GetAbility<ConstructAbility>(AbilityId.Construct).ConstructionControls;
        for (int i = 0, last = controls.Count - 1; i <= last; i++)
        {
            ConstructionControl control = controls.GetConstructionControl(i);
            control.GetInfo(u, text: out string name, out int gold, out int days);
            _ = ConstructionList.Items.AddObject(name, item: control);
            _ = ConstructionCostList.Items.Add(gold != 0 ? gold.ToString(CultureInfo.InvariantCulture) : "-");

            _ = ConstructionTurnsList.Items.Add(days != 0 ? days.ToString(CultureInfo.InvariantCulture) : "-");
        }
    }

    // AoWConstructDlg.pas:126
    public void SelectConstruction(int index)
    {
        if (index >= 0 && index < ConstructionList.Items.Count)
        {
            ConstructionList.Selected = index;
            ConstructionCostList.Selected = index;
            ConstructionTurnsList.Selected = index;
        }
        else
        {
            ConstructionList.Selected = -1;
            ConstructionCostList.Selected = -1;
            ConstructionTurnsList.Selected = -1;
        }
    }

    // AoWConstructDlg.pas:62
    public void CancelBtnClick()
    {
        UI.General.PlayButtonSound(0);
        Window.Visible = false;
    }

    // AoWConstructDlg.pas:68
    public void ConstructionListChange() => SelectConstruction(ConstructionList.Selected);

    // AoWConstructDlg.pas:71
    public void ConstructionCostListChange() => SelectConstruction(ConstructionCostList.Selected);

    // AoWConstructDlg.pas:74
    public void ConstructionTurnsListChange() => SelectConstruction(ConstructionTurnsList.Selected);

    // AoWConstructDlg.pas:77
    public void ConstructBtnClick()
    {
        UI.General.PlayButtonSound(0);
        if (!Window.ValidateSubject())
        {
            return;
        }

        bool condition = ConstructionList.Selected >= 0;
        if (condition)
        {
            int count = ConstructionList.Items.Count;
            condition = ConstructionList.Selected < count;
        }

        if (condition)
        {
            Troop? u = UI.Engine.StrategicMap.UnitControl.FindUnitInPlay(_request.UnitId);
            ConstructionControl? control = ConstructionList.Items.Objects[ConstructionList.Selected];
            string reason = "";
            if (control.CanConstruct(u, ref reason))
            {
                if (control.Construct(u))
                {
                    Window.Visible = false;
                }
            }
            else
            {
                UI.Engine.StrategicMap.ShowWarning(reason);
            }
        }
    }

    // AoWConstructDlg.pas:96
    public void SortConstructionsBtnClick() => UI.General.PlayButtonSound(0);

    // AoWConstructDlg.pas:99
    public void SortConstructionCostBtnClick() => UI.General.PlayButtonSound(0);

    // AoWConstructDlg.pas:102
    public void SortConstructionTurnsBtnClick() => UI.General.PlayButtonSound(0);

    // AoWConstructDlg.pas:105
    public void DlgHide() => Finish();

    // AoWConstructDlg.pas:169
    public void DlgKeyDown(in int key, ShiftStates shift)
    {
        if (key == 27)
        {
            Window.Visible = false;
        }
    }
}
