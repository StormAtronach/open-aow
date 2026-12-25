using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;

namespace Aow.Game.UI.Dialogs;

public sealed partial class TargetSelectionDialog(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Window Window { get; private set; } = null!;
    public Button MainButton { get; private set; } = null!;
    public Memo DefaultMemo { get; private set; } = null!;
    public Label HeaderLabel { get; private set; } = null!;
    public ArnoLine BorderLine { get; private set; } = null!;
    public Label TargetLabel { get; private set; } = null!;

    // AoWTargetSelection.pas:45
    public void CloseClick()
    {
        UI.General.PlayButtonSound(0);
        UI.Engine.StrategicMap.TargetSelection.Deactivate();
    }

    // AoWTargetSelection.pas:51
    public void MainBtnClick() => CloseClick();
}
