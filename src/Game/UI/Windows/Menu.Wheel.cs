#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.

using Aow.Game.UI.Controls;
using Aow.Rtl;

namespace Aow.Game.UI.Windows;

public partial class Menu
{
    public override bool ContainsPoint(int X, int Y) => PointInside(X, Y, WinLeft, WinTop, WinWidth, WinHeight);

    public override bool CheckMouseWheel(int steps, ShiftStates shift, int X, int Y)
    {
        if (steps == 0 || !Visible || !ContainsPoint(X, Y))
        {
            return false;
        }

        UIComponent child = TopWheelChild(X, Y);
        return (child is not null && child.CheckMouseWheel(steps, shift, X, Y)) || ScrollOwnedBar(steps);
    }

    public override int WheelStepHeight(int X, int Y) => Visible && ContainsPoint(X, Y) ? ChildStepHeight(X, Y) : 0;
}
