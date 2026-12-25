
using Aow.Game.UI.Grids;
using Aow.Game.UI.Windows;

namespace Aow.Game.UI.Dialogs;

public sealed partial class CombatScanner(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Window CombatScannerWindow { get; private set; } = null!;
    public Scanner Scanner { get; private set; } = null!;

    // AoWTCScanner.pas:38
    public void ScannerChangeTileBox()
    {
        UI.MapWindow.MapViewer.SceneX = (Scanner.TLeft + 6) * 33;
        UI.MapWindow.MapViewer.SceneY = (Scanner.TTop + 6) * 33;
        if (UI.Engine.StrategicMap.SeatedPlayer is not null)
        {
            Scanner.SetTWidth(UI.MapWindow.MapViewer.SceneWidth / 32);
            Scanner.SetTHeight(UI.MapWindow.MapViewer.SceneHeight / 32);
            Scanner.SetTLeft((UI.MapWindow.MapViewer.SceneX / 32) - 6);
            Scanner.SetTTop((UI.MapWindow.MapViewer.SceneY / 32) - 6);
        }
    }

    // AoWTCScanner.pas:51
    public void TCScannerWinDrag()
    {
        // Only a window on the screen moves, and its manager holds it.
        CombatScannerWindow.Alignment.RightOffset = CombatScannerWindow.WindowManager!.WinWidth - CombatScannerWindow.WinLeft - CombatScannerWindow.WinWidth;
        CombatScannerWindow.Alignment.TopOffset = CombatScannerWindow.WinTop;
    }

    // AoWTCScanner.pas:60
    public void SMinIconClick()
    {
        UI.General.PlayButtonSound(0);
        CombatScannerWindow.Visible = false;
    }
}
