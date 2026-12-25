using Aow.Rtl;

namespace Aow.Game.UI.Controls;

// Port links for the mouse wheel. They are not instance fields. The construction recordings walk
// every instance field, and these links are state the original components do not have.
public partial class UIComponent
{
    private sealed class WheelLink
    {
        public VerticalScrollBar? Bar { get; set; }
        public Button? Back { get; set; }
        public Button? Forward { get; set; }
    }

    // The links of the components that carry one, found by reference. A weak table takes each
    // component's identity hash on the game thread (issue 417). The ephemeron entries keep the
    // weak table's lifetime: a link that reaches its component through the dialog does not keep
    // the component alive.
    private static readonly EphemeronList<UIComponent, WheelLink> s_wheelLinks = new();

    internal static bool PointInside(int X, int Y, int left, int top, int width, int height)
        => X > left - 1 && X < left + width && Y > top - 1 && Y < top + height;

    public virtual bool ContainsPoint(int X, int Y) => false;

    // Visible and willing to take a click. A wheel follows that, then bubbles to the parent.
    public virtual bool WantsMouseWheel => _visible && CaptureInput;

    public virtual bool CheckMouseWheel(int steps, ShiftStates shift, int X, int Y) => false;

    // The height in pixels that one wheel step scrolls at this point, or 0 where the wheel scrolls
    // nothing. A finger that drags a list takes its steps from it.
    public virtual int WheelStepHeight(int X, int Y) => 0;

    // The height for a bar that moves an area of the given height.
    protected static int BarStepHeight(VerticalScrollBar? bar, int areaHeight)
        => bar is null || !bar.HasWheelRange() ? 0 : Math.Max(1, areaHeight * bar.SmallChange / Math.Max(1, bar.NumberVisible));

    // For a component with children: the child decides, then the component's own bar. A finger on a
    // scroll bar holds its tab, so nothing scrolls under it.
    protected int ChildStepHeight(int X, int Y)
    {
        UIComponent? child = TopWheelChild(X, Y);
        if (child is ScrollBar)
        {
            return 0;
        }

        int height = child is null ? 0 : child.WheelStepHeight(X, Y);
        return height > 0 ? height : OwnedBar() is { } bar ? BarStepHeight(bar, areaHeight: bar.WinHeight) : 0;
    }

    internal VerticalScrollBar? WheelScrollBar
    {
        get => FindLink() is WheelLink link ? link.Bar : null;
        set => Link().Bar = value;
    }

    internal Button? PageBack
    {
        get => FindLink() is WheelLink link ? link.Back : null;
        set => Link().Back = value;
    }

    internal Button? PageForward
    {
        get => FindLink() is WheelLink link ? link.Forward : null;
        set => Link().Forward = value;
    }

    private WheelLink? FindLink() => s_wheelLinks.Find(this);

    private WheelLink Link() => s_wheelLinks.GetOrAdd(this, create: static () => new WheelLink());

    // No slot of the child list is empty.
    protected UIComponent? TopWheelChild(int X, int Y) => Children.Reverse().FirstOrDefault(item => item!.WantsMouseWheel && item.ContainsPoint(X, Y));

    // The named bar wins. A hidden named bar does not fall through to another bar. With no named
    // bar, exactly one visible enabled vertical scroll bar among the direct children is used.
    protected bool ScrollOwnedBar(int steps)
    {
        if (OwnedBar() is not { } bar)
        {
            return false;
        }

        bar.ScrollSteps(steps);
        return true;
    }

    private VerticalScrollBar? OwnedBar()
    {
        if (FindLink() is WheelLink link && link.Bar is not null)
        {
            return link.Bar._visible && link.Bar.CaptureInput ? link.Bar : null;
        }

        VerticalScrollBar? bar = null;
        foreach (UIComponent? component in Children)
        {
            if (component is VerticalScrollBar candidate && candidate._visible && candidate.CaptureInput)
            {
                if (bar is not null)
                {
                    return null;
                }

                bar = candidate;
            }
        }

        return bar;
    }
}
