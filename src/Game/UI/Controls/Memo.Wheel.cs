
using Aow.Rtl;

namespace Aow.Game.UI.Controls;

public sealed partial class Memo
{
    // A memo with CaptureInput clear still takes the wheel. The world map intro text is one of those.
    public override bool WantsMouseWheel => Visible;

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
        return true;
    }

    public override int WheelStepHeight(int X, int Y)
        => ContainsPoint(X, Y) && (WheelScrollBar ?? _verticalScrollBar) is { } bar && bar.HasWheelRange() ? ItemHeight * bar.SmallChange : 0;
}
