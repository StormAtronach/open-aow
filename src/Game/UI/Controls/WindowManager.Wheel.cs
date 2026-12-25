using Aow.Rtl;

namespace Aow.Game.UI.Controls;

public sealed partial class WindowManager
{
    // The topmost visible window at or above the overlay that contains the pointer gets the wheel.
    // A window under it does not, including when the upper window handles nothing.
    public override bool CheckMouseWheel(int steps, ShiftStates shift, int x, int y)
    {
        if (steps == 0 || WindowUnder(x, y) is not { } window)
        {
            return false;
        }

        _ = window.CheckMouseWheel(steps, shift, x, y);
        return true;
    }

    public override int WheelStepHeight(int X, int Y) => WindowUnder(X, Y)?.WheelStepHeight(X, Y) ?? 0;

    /// <summary>The topmost visible window at the point, or null where there is none or a modal window keeps the pointer.</summary>
    public UIComponent? WindowUnder(int x, int y)
    {
        for (int i = Children.Count - 1; i >= 0; i--)
        {
            UIComponent? c = Children[i];
            // No slot of the child list is empty.
            if (c!.Priority < _overlayPriority || !c.Visible)
            {
                continue;
            }

            if (!c.ContainsPoint(x, y))
            {
                if (c is WindowControl { Modal: true })
                {
                    return null;
                }

                continue;
            }

            return c;
        }

        return null;
    }
}
