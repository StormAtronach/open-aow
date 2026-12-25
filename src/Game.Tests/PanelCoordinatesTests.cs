using Aow.Game.Draw;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;

namespace Aow.Game.Tests;

public sealed class PanelCoordinatesTests
{
    private static void Place(UIComponent component, UIComponent? owner, int left, int top, int width, int height, int priority = 0)
    {
        component.SetWinLeftWithoutInvalidate(left);
        component.SetWinTopWithoutInvalidate(top);
        component.SetWinWidthWithoutInvalidate(width);
        component.SetWinHeightWithoutInvalidate(height);
        component.SetPriorityWithoutReorder(priority);
        component.SetOwner(owner);
        component.Valid = true;
        component.Sized = true;
        component.Aligned = true;
    }

    [Fact]
    public void PanelCoordinatesStayFixedAcrossInputWheelAndDrawWhileChildrenSeeAbsoluteOrigin()
    {
        WindowManager manager = new(null);
        Place(manager, owner: null, left: 0, top: 0, width: 640, height: 480);

        Window window = new(null) { DoubleBuffered = false };
        Place(window, owner: manager, 100, 50, 400, 350, priority: 1);
        window.Validate();

        Panel panel = new(null);
        Place(panel, owner: window, 20, 30, 220, 180);
        panel.Validate();

        Panel nested = new(null);
        Place(nested, owner: panel, 15, 25, 100, 80);
        nested.Validate();

        List<(int WinLeft, int WinTop)> observedPanelCoords = [];
        List<(int WinLeft, int WinTop)> observedNestedCoords = [];
        (int X, int Y)? mouseDownLocal = null;
        (int X, int Y)? mouseMoveLocal = null;
        (int X, int Y)? mouseUpScreen = null;
        (int AbsLeft, int AbsTop, Rect Clip)? drawObserved = null;
        (int AbsLeft, int AbsTop)? nestedDrawObserved = null;

        // The control stands alone, without an owner.
        UserDrawBox box = new(null!);
        Place(box, owner: panel, 7, 9, 40, 30, priority: 1);
        box.MousePressed += (_, e) =>
        {
            observedPanelCoords.Add((panel.WinLeft, panel.WinTop));
            mouseDownLocal = (e.X, e.Y);
        };
        box.MouseMoved += (_, e) =>
        {
            observedPanelCoords.Add((panel.WinLeft, panel.WinTop));
            mouseMoveLocal = (e.X, e.Y);
        };
        box.MouseReleased += (_, e) =>
        {
            observedPanelCoords.Add((panel.WinLeft, panel.WinTop));
            mouseUpScreen = (e.X, e.Y);
        };
        box.Drawn += (_, e) =>
        {
            observedPanelCoords.Add((panel.WinLeft, panel.WinTop));
            drawObserved = (box.Window.AbsoluteLeft, box.Window.AbsoluteTop, e.Surface.ClipRectangle);
        };

        // The control stands alone, without an owner.
        UserDrawBox nestedBox = new(null!);
        Place(nestedBox, owner: nested, 3, 4, 20, 20);
        nestedBox.Drawn += (_, _) =>
        {
            observedNestedCoords.Add((nested.WinLeft, nested.WinTop));
            nestedDrawObserved = (nestedBox.Window.AbsoluteLeft, nestedBox.Window.AbsoluteTop);
        };

        ListBox list = new(null) { VisibleRows = 2 };
        Place(list, owner: panel, 60, 10, 80, 40);
        for (int i = 0; i < 6; i++)
        {
            _ = list.Items.Add($"item{i}");
        }

        ShiftStates shift = default;
        manager.CheckMouseDown(MouseButton.Left, shift, 132, 94);
        Assert.Equal((20, 30), (panel.WinLeft, panel.WinTop));
        Assert.Equal((5, 5), mouseDownLocal);

        manager.CheckMouseMove(shift, 134, 97);
        Assert.Equal((20, 30), (panel.WinLeft, panel.WinTop));
        Assert.Equal((7, 8), mouseMoveLocal);

        manager.CheckMouseUp(MouseButton.Left, shift, 132, 94);
        Assert.Equal((20, 30), (panel.WinLeft, panel.WinTop));
        Assert.Equal((132, 94), mouseUpScreen);

        Assert.True(manager.CheckMouseWheel(-1, shift, 190, 100));
        Assert.Equal((20, 30), (panel.WinLeft, panel.WinTop));
        Assert.Equal(1, list.FirstShownItem);
        list.Valid = false;

        DataSurface surface = new(640, 480, pixelFormatId: PixelFormat.Rgb555, palette: null);
        LockedSurface lockedSurface = default;
        Assert.Equal(GraphicsResult.Ok, surface.Lock(ref lockedSurface));
        try
        {
            lockedSurface.ClipRectangle = new Rect(0, 0, 640, 480);
            panel.Draw(lockedSurface);
        }
        finally
        {
            _ = surface.Unlock();
        }

        Assert.Equal((20, 30), (panel.WinLeft, panel.WinTop));
        Assert.Equal((15, 25), (nested.WinLeft, nested.WinTop));
        (int absLeft, int absTop, Rect clip) = Assert.NotNull(drawObserved);
        Assert.Equal((120, 80), (absLeft, absTop));
        Assert.Equal(new Rect(120, 80, 340, 260), clip);
        Assert.Equal((135, 105), nestedDrawObserved);
        Assert.All(observedPanelCoords, coords => Assert.Equal((20, 30), coords));
        Assert.All(observedNestedCoords, coords => Assert.Equal((15, 25), coords));
    }

    [Fact]
    public void AChildHandlerWriteToThePanelPositionDuringDispatchIsKept()
    {
        WindowManager manager = new(null);
        Place(manager, owner: null, left: 0, top: 0, width: 640, height: 480);

        Window window = new(null) { DoubleBuffered = false };
        Place(window, owner: manager, 100, 50, 400, 350, priority: 1);
        window.Validate();

        Panel panel = new(null);
        Place(panel, owner: window, 20, 30, 220, 180);
        panel.Validate();

        // The control stands alone, without an owner.
        UserDrawBox box = new(null!);
        Place(box, owner: panel, 7, 9, 40, 30);
        box.MousePressed += (_, _) =>
        {
            panel.WinLeft = 40;
            panel.WinTop = 60;
        };

        ShiftStates shift = default;
        manager.CheckMouseDown(MouseButton.Left, shift, 132, 94);

        Assert.Equal((40, 60), (panel.WinLeft, panel.WinTop));
    }

    [Fact]
    public void APanelInvalidateMarksTheChildAtTheSingleAbsoluteOrigin()
    {
        WindowManager manager = new(null);
        Place(manager, owner: null, left: 0, top: 0, width: 640, height: 480);

        Window window = new(null) { DoubleBuffered = false };
        Place(window, owner: manager, 100, 50, 400, 350, priority: 1);

        Panel panel = new(null);
        Place(panel, owner: window, 20, 30, 220, 180);

        // The panel sits at (120, 80) on the screen. The rectangle at (225, 135) covers the far
        // child at the single absolute origin. The original's double add of the window position
        // tests the near child there instead.
        // The control stands alone, without an owner.
        UserDrawBox nearBox = new(null!);
        Place(nearBox, owner: panel, 5, 5, 10, 10);
        // The control stands alone, without an owner.
        UserDrawBox farBox = new(null!);
        Place(farBox, owner: panel, 105, 55, 10, 10);
        nearBox.IsDrawn = true;
        farBox.IsDrawn = true;

        Rect rectangle = new(225, 135, 234, 144);
        panel.InvalidateRectangle(0, ref rectangle, sender: null);

        Assert.False(farBox.IsDrawn);
        Assert.True(nearBox.IsDrawn);
        Assert.Equal((20, 30), (panel.WinLeft, panel.WinTop));
    }

    [Fact]
    public void AControlInAMovedPanelStartsItsToolTipFromTheAbsoluteOrigin()
    {
        WindowManager manager = new(null);
        Place(manager, owner: null, left: 0, top: 0, width: 640, height: 480);

        Window window = new(null);
        Place(window, owner: manager, 100, 50, 400, 350);

        Panel panel = new(null);
        Place(panel, owner: window, 20, 30, 220, 180);

        Control control = new(null);
        Place(control, owner: panel, 5, 5, 40, 20);
        // The control stands alone, without an owner.
        ToolTip tip = new(null!) { ToolTipDelay = 5 };
        control.ToolTip = tip;

        ShiftStates shift = default;
        control.CheckMouseMove(shift, 130, 90);
        Assert.Equal(1, control.ToolTipCount);
        Assert.Equal(10, control.ToolTipLeft);

        control.CheckMouseMove(shift, 30, 40);
        Assert.Equal(0, control.ToolTipCount);
    }

    [Fact]
    public void AMenuUnderABarInAMovedPanelUsesTheAbsoluteLeft()
    {
        WindowManager manager = new(null);
        Place(manager, owner: null, left: 0, top: 0, width: 640, height: 480);

        Window window = new(null);
        Place(window, owner: manager, 100, 50, 400, 350);

        Panel panel = new(null);
        Place(panel, owner: window, 20, 30, 220, 180);

        // The control stands alone, without an owner.
        MenuBar bar = new(null!);
        Place(bar, owner: panel, 4, 7, 40, 20);
        _ = bar.Items.Add("Start");
        bar.Selected = 0;

        Menu menu = new(null);
        Place(menu, owner: manager, 0, 0, 80, 40);
        menu.OwnerMenuBar = bar;
        menu.SetVisibleWithoutUpdate(false);
        menu.Visible = true;

        Assert.Equal(120 + bar.WinLeft, menu.WinLeft);
    }

    [Fact]
    public void ATaskBarButtonInTheBottomPanelStartsItsToolTip()
    {
        WindowManager manager = new(null);
        Place(manager, owner: null, left: 0, top: 0, width: 640, height: 480);

        Window taskWindow = new(null);
        Place(taskWindow, owner: manager, 0, 432, 640, 48);

        Panel worldPanel = new(null);
        Place(worldPanel, owner: taskWindow, 0, 0, 640, 48);

        Button nextButton = new(null);
        Place(nextButton, owner: worldPanel, 568, 7, 26, 26);
        // The control stands alone, without an owner.
        ToolTip tip = new(null!) { ToolTipDelay = 1 };
        tip.SetVisibleWithoutUpdate(false);
        nextButton.ToolTip = tip;
        _ = nextButton.ToolTipText.Add("Selects the next available Unit");

        ShiftStates shift = default;
        manager.CheckMouseMove(shift, 576, 439);
        nextButton.Update();

        Assert.True(tip.Visible);
        Assert.Equal("Selects the next available Unit", tip.Items[0]);
    }
}
