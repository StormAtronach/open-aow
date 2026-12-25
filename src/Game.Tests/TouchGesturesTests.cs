using Aow.Game.Host;
using Aow.Platform;
using Assert = Xunit.Assert;

namespace Aow.Game.Tests;

public sealed class TouchGesturesTests
{
    // A 1212 by 480 image at twice its size on a 2424 by 1080 phone, with bars of 60 above and below.
    private static readonly DisplayViewport s_viewport = DisplayViewport.Fit(1212, imageHeight: 480, windowWidth: 2424, windowHeight: 1080);

    private readonly Recorder _recorder = new();
    private readonly TouchGestures _touch = new(new InputMapper());

    [Fact]
    public void TapClicksLeftAndReleasesAtTheNextPump()
    {
        Tap(1000);
        Assert.Equal("move 200,100|down Left 200,100", _recorder.Take());
        _touch.Advance(1090, s_viewport, sink: _recorder);
        Assert.Equal("up Left 200,100", _recorder.Take());
        Assert.Equal((401f, 261f), _touch.Pointer);
    }

    [Fact]
    public void HoldPressesRightUntilTheFingerLifts()
    {
        _touch.Down(finger: 7, milliseconds: 1000, x: 401, y: 261, s_viewport, sink: _recorder);
        _touch.Move(finger: 7, x: 410, y: 265, s_viewport, sink: _recorder);
        _touch.Advance(1449, s_viewport, sink: _recorder);
        Assert.Equal("move 200,100", _recorder.Take());
        _touch.Advance(1450, s_viewport, sink: _recorder);
        _touch.Advance(1480, s_viewport, sink: _recorder);
        Assert.Equal("down Right 200,100", _recorder.Take());
        _touch.Up(finger: 7, milliseconds: 2000, s_viewport, sink: _recorder);
        _touch.Advance(2030, s_viewport, sink: _recorder);
        Assert.Equal("up Right 200,100", _recorder.Take());
    }

    [Fact]
    public void DragPressesLeftWhereTheFingerStarted()
    {
        _touch.Down(finger: 7, milliseconds: 1000, x: 401, y: 261, s_viewport, sink: _recorder);
        _touch.Move(finger: 7, x: 601, y: 361, s_viewport, sink: _recorder);
        _touch.Advance(3000, s_viewport, sink: _recorder);
        _touch.Up(finger: 7, milliseconds: 3100, s_viewport, sink: _recorder);
        Assert.Equal("move 200,100|down Left 200,100|move 300,150|up Left 300,150", _recorder.Take());
    }

    [Fact]
    public void TwoNearbyTapsAreADoubleClick()
    {
        Tap(1000);
        _touch.Advance(1090, s_viewport, sink: _recorder);
        _ = _recorder.Take();
        Tap(1300, x: 440, y: 290);
        Assert.Equal("move 200,100|double|down Left 200,100", _recorder.Take());
        _touch.Advance(1390, s_viewport, sink: _recorder);
        _ = _recorder.Take();
        Tap(2500, x: 440, y: 290);
        Assert.Equal("move 220,115|down Left 220,115", _recorder.Take());
    }

    [Fact]
    public void FingerHeldAtTheEdgeScrollsAndItsLiftEndsTheScroll()
    {
        _touch.Down(finger: 7, milliseconds: 1000, x: 0, y: 500, s_viewport, sink: _recorder);
        _touch.Advance(3000, s_viewport, sink: _recorder);
        Assert.Equal("move 0,220", _recorder.Take());
        Assert.Equal((0f, 500f), _touch.Pointer);
        _touch.Up(finger: 7, milliseconds: 3100, s_viewport, sink: _recorder);
        _touch.Advance(3130, s_viewport, sink: _recorder);
        Assert.Equal("move -1,-1", _recorder.Take());
        Assert.Null(_touch.Pointer);
    }

    [Fact]
    public void SecondFingerAndACancelledTouchClickNothing()
    {
        _touch.Down(finger: 7, milliseconds: 1000, x: 401, y: 261, s_viewport, sink: _recorder);
        _touch.Down(finger: 8, milliseconds: 1010, x: 900, y: 600, s_viewport, sink: _recorder);
        _touch.Up(finger: 8, milliseconds: 1020, s_viewport, sink: _recorder);
        _touch.Cancel(finger: 7, milliseconds: 1030, s_viewport, sink: _recorder);
        _touch.Advance(3000, s_viewport, sink: _recorder);
        Assert.Equal("move 200,100", _recorder.Take());
    }

    [Fact]
    public void AFingerOnTheMapMovesItAndPressesNothing()
    {
        _recorder.Drag = new FingerDrag(FingerDragTarget.Map);
        _touch.Down(finger: 7, milliseconds: 1000, x: 401, y: 261, s_viewport, sink: _recorder);
        // Within the tolerance of a tap.
        _touch.Move(finger: 7, x: 405, y: 261, s_viewport, sink: _recorder);
        Assert.Equal("move 200,100", _recorder.Take());
        _touch.Move(finger: 7, x: 501, y: 262, s_viewport, sink: _recorder);
        _touch.Move(finger: 7, x: 501, y: 263, s_viewport, sink: _recorder);
        // A finger that scrolls to the edge does not start the scroll at the edge too.
        _touch.Move(finger: 7, x: 0, y: 263, s_viewport, sink: _recorder);
        Assert.True(_touch.IsActive);
        Assert.Null(_touch.Pointer);
        _touch.Advance(5000, s_viewport, sink: _recorder);
        _touch.Up(finger: 7, milliseconds: 5100, s_viewport, sink: _recorder);
        _touch.Advance(5130, s_viewport, sink: _recorder);
        Assert.Equal("at 200,100|move -1,-1|pan 50,0|pan 0,1|pan -250,0", _recorder.Take());
    }

    [Fact]
    public void AFingerOnAListRollsTheWheelOneStepForEachRow()
    {
        _recorder.Drag = new FingerDrag(FingerDragTarget.List, StepHeight: 20);
        _touch.Down(finger: 7, milliseconds: 1000, x: 401, y: 261, s_viewport, sink: _recorder);
        _touch.Move(finger: 7, x: 401, y: 221, s_viewport, sink: _recorder);
        _touch.Move(finger: 7, x: 700, y: 200, s_viewport, sink: _recorder);
        _touch.Move(finger: 7, x: 700, y: 181, s_viewport, sink: _recorder);
        _touch.Move(finger: 7, x: 700, y: 301, s_viewport, sink: _recorder);
        _touch.Up(finger: 7, milliseconds: 2000, s_viewport, sink: _recorder);
        // Every step goes to the list where the finger started.
        Assert.Equal("move 200,100|at 200,100|move -1,-1|wheel -1 200,100|wheel -1 200,100|wheel 3 200,100", _recorder.Take());
    }

    // Another application takes the screen in the middle of a gesture, so the finger never lifts for this one.
    [Theory]
    [InlineData(true, "up Left -1,-1")]
    [InlineData(false, "up Right -1,-1")]
    public void TheLossOfTheFocusReleasesTheHeldButtonOnce(bool drags, string released)
    {
        InputMapper input = new();
        TouchGestures touch = new(input, isPhone: true);
        touch.Down(finger: 7, milliseconds: 1000, x: 401, y: 261, s_viewport, sink: _recorder);
        if (drags)
        {
            touch.Move(finger: 7, x: 601, y: 361, s_viewport, sink: _recorder);
        }

        touch.Advance(2000, s_viewport, sink: _recorder);
        _ = _recorder.Take();
        input.ReleaseButtons(_recorder);
        input.Reset();
        touch.Reset();
        Assert.Equal(released, _recorder.Take());
        input.ReleaseButtons(_recorder);
        touch.Up(finger: 7, milliseconds: 2100, s_viewport, sink: _recorder);
        touch.Advance(2130, s_viewport, sink: _recorder);
        Assert.Equal("", _recorder.Take());
    }

    [Fact]
    public void TheLossOfTheFocusReleasesBothButtonsOfTheMouse()
    {
        InputMapper input = new();
        input.Button(1, down: true, milliseconds: 1000, 401, 261, s_viewport, sink: _recorder);
        input.Button(3, down: true, milliseconds: 1010, 401, 261, s_viewport, sink: _recorder);
        _ = _recorder.Take();
        input.ReleaseButtons(_recorder);
        Assert.Equal("up Left -1,-1|up Right -1,-1", _recorder.Take());
    }

    [Fact]
    public void ASecondFingerTurnsAScrollIntoAPinch()
    {
        _recorder.Drag = new FingerDrag(FingerDragTarget.Map);
        _touch.Down(finger: 7, milliseconds: 1000, x: 401, y: 261, s_viewport, sink: _recorder);
        _touch.Move(finger: 7, x: 501, y: 261, s_viewport, sink: _recorder);
        Assert.True(_touch.CanYield);
        _touch.Yield(s_viewport, sink: _recorder);
        _ = _recorder.Take();
        _touch.Move(finger: 7, x: 601, y: 261, s_viewport, sink: _recorder);
        _touch.Up(finger: 7, milliseconds: 1500, s_viewport, sink: _recorder);
        Assert.Equal("", _recorder.Take());
    }

    [Fact]
    public void APhoneShowsNoPointerBeforeTheFirstTouch()
    {
        TouchGestures phone = new(new InputMapper(), isPhone: true);
        Assert.True(phone.IsActive);
        Assert.Null(phone.Pointer);
        phone.MouseUsed();
        Assert.False(phone.IsActive);
        phone.Reset();
        Assert.True(phone.IsActive);
        Assert.False(_touch.IsActive);
    }

    [Fact]
    public void AMouseThatIsGoneLeavesThePhoneToTheFinger()
    {
        TouchGestures phone = new(new InputMapper(), isPhone: true);
        phone.MouseUsed();
        phone.MouseRemoved();
        Assert.True(phone.IsActive);
        Assert.Null(phone.Pointer);
        _touch.MouseRemoved();
        Assert.False(_touch.IsActive);
    }

    private void Tap(ulong milliseconds, float x = 401, float y = 261)
    {
        _touch.Down(finger: 7, milliseconds: milliseconds, x, y, s_viewport, sink: _recorder);
        _touch.Up(finger: 7, milliseconds: milliseconds + 60, s_viewport, sink: _recorder);
    }

    private sealed class Recorder : IDisplayEvents
    {
        private readonly List<string> _calls = [];

        public void MouseDown(MouseButton button, ShiftStates shift, int x, int y) => _calls.Add($"down {button} {x},{y}");

        public void MouseUp(MouseButton button, ShiftStates shift, int x, int y) => _calls.Add($"up {button} {x},{y}");

        public void MouseMove(ShiftStates shift, int x, int y) => _calls.Add($"move {x},{y}");

        public void DoubleClick() => _calls.Add("double");

        public FingerDrag Drag { get; set; }

        public FingerDrag DragAt(int x, int y)
        {
            if (Drag.Target != FingerDragTarget.Mouse)
            {
                _calls.Add($"at {x},{y}");
            }

            return Drag;
        }

        public void Pan(int x, int y) => _calls.Add($"pan {x},{y}");

        public void MouseWheel(int steps, ShiftStates shift, int x, int y) => _calls.Add($"wheel {steps} {x},{y}");

        public string Take()
        {
            string calls = string.Join('|', values: _calls);
            _calls.Clear();
            return calls;
        }
    }
}
