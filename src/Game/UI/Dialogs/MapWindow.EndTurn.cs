using Aow.Game.UI.Grids;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.UI.Dialogs;

// Ctrl+E and Ctrl+Enter on the strategic map. AoWHSMap.PAS:1004 called
// AoWHSMap.EndTurn from TAoWHSMapKeyboard.KeyDown. A key that stays down does
// nothing more. A click on the button still toggles. Combat keeps its own
// Ctrl+E and Ctrl+Enter in MapWindowKeyDown.
public sealed partial class MapWindow
{
    private bool _endTurnEHeld;
    private bool _endTurnEnterHeld;

    private void PressEndTurnShortcut(int key, ShiftStates shift)
    {
        StrategicMap? strategicMap = UI.Engine.StrategicMap;
        if (strategicMap is null || UI.Engine.CombatMap is not null)
        {
            return;
        }

        HexSpriteMapKeyboard keyboard = strategicMap.Keyboard;
        if (keyboard.LockCount != 0 || keyboard.Mode != HexSpriteMapKeyboardMode.Default)
        {
            return;
        }

        if (!shift.Contains(ShiftStates.Ctrl) || key is not 69 and not 13)
        {
            return;
        }

        if (key == 69)
        {
            if (_endTurnEHeld)
            {
                return;
            }

            _endTurnEHeld = true;
        }
        else
        {
            if (_endTurnEnterHeld)
            {
                return;
            }

            _endTurnEnterHeld = true;
        }

        TurnButton? button = UI.Find<TaskBar>()?.WorldTurnButton;
        if (button is null || button.Animating || button.ButtonChecked)
        {
            return;
        }

        if (!strategicMap.EndTurn())
        {
            return;
        }

        button.ButtonChecked = true;
        button.IsDrawn = false;
    }

    internal void ReleaseEndTurnKey(int key)
    {
        if (key == 69)
        {
            _endTurnEHeld = false;
        }
        else if (key == 13)
        {
            _endTurnEnterHeld = false;
        }
    }

    internal void ReleaseEndTurnKeys()
    {
        _endTurnEHeld = false;
        _endTurnEnterHeld = false;
    }
}
