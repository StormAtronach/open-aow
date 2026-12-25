using Aow.Game.UI.Controls;
using Aow.Rtl;

namespace Aow.Game.UI.Windows;

public sealed partial class HtmlMemo
{
    public override bool WantsMouseWheel => Visible;

    public override bool ContainsPoint(int X, int Y)
    {
        int left = WinLeft;
        int top = WinTop;
        if (WindowOrNull is not null)
        {
            left += _window.AbsoluteLeft;
            top += _window.AbsoluteTop;
        }

        return PointInside(X, Y, left, top, WinWidth, WinHeight);
    }

    public override bool CheckMouseWheel(int steps, ShiftStates shift, int X, int Y)
    {
        if (steps == 0 || !ContainsPoint(X, Y))
        {
            return false;
        }

        VerticalScrollBar? bar = WheelScrollBar ?? _verticalScrollBar;
        if (bar is null || !bar.HasWheelRange())
        {
            return false;
        }

        bar.ScrollSteps(steps);
        _topItem = bar.Position;
        return true;
    }

    public override int WheelStepHeight(int X, int Y)
        => ContainsPoint(X, Y) ? BarStepHeight(WheelScrollBar ?? _verticalScrollBar, areaHeight: WinHeight) : 0;
}
