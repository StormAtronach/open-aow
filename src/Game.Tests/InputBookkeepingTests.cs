using Aow.Game.Host;
using Aow.Platform;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 528. A handler that throws leaves the mapper's bookkeeping already updated, so the next
/// input is the one that follows the throw.
/// </summary>
public sealed class InputBookkeepingTests
{
    private static DisplayViewport Viewport() => new(100, 100, Scale: 1, Left: 0, Top: 0, OutputWidth: 100, OutputHeight: 100);

    [Fact]
    public void AThrowingLeaveStillMarksThePointerOutside()
    {
        InputMapper mapper = new();
        CountingSink sink = new() { ThrowOnLeave = true };
        DisplayViewport viewport = Viewport();
        mapper.Motion(10, y: 10, state: 0, viewport: viewport, sink: sink);
        _ = Assert.Throws<InvalidOperationException>(() => mapper.Motion(-1, y: -1, state: 0, viewport: viewport, sink: sink));
        Assert.Equal(1, sink.Leaves);
        sink.ThrowOnLeave = false;
        mapper.Motion(-1, y: -1, state: 0, viewport: viewport, sink: sink);
        Assert.Equal(1, sink.Leaves);
    }

    [Fact]
    public void AThrowingLeaveNoticeStillMarksThePointerOutside()
    {
        InputMapper mapper = new();
        CountingSink sink = new() { ThrowOnLeave = true };
        DisplayViewport viewport = Viewport();
        mapper.Motion(10, y: 10, state: 0, viewport: viewport, sink: sink);
        _ = Assert.Throws<InvalidOperationException>(() => mapper.Leave(sink));
        Assert.Equal(1, sink.Leaves);
        sink.ThrowOnLeave = false;
        mapper.Leave(sink);
        Assert.Equal(1, sink.Leaves);
    }

    [Fact]
    public void AThrowingDoubleClickStillDeliversThePress()
    {
        InputMapper mapper = new();
        CountingSink sink = new();
        DisplayViewport viewport = Viewport();
        mapper.Button(button: 1, down: true, milliseconds: 0, x: 10, y: 10, viewport: viewport, sink: sink);
        mapper.Button(button: 1, down: false, milliseconds: 10, x: 10, y: 10, viewport: viewport, sink: sink);
        sink.ThrowOnDouble = true;
        _ = Assert.Throws<InvalidOperationException>(() => mapper.Button(button: 1, down: true, milliseconds: 20, x: 10, y: 10, viewport: viewport, sink: sink));
        Assert.Equal(2, sink.Downs);
    }

    [Fact]
    public void AThrowingMouseUpClearsTheDoubleClickMark()
    {
        InputMapper mapper = new();
        CountingSink sink = new();
        DisplayViewport viewport = Viewport();
        mapper.Button(button: 1, down: true, milliseconds: 0, x: 10, y: 10, viewport: viewport, sink: sink);
        mapper.Button(button: 1, down: false, milliseconds: 10, x: 10, y: 10, viewport: viewport, sink: sink);
        mapper.Button(button: 1, down: true, milliseconds: 20, x: 10, y: 10, viewport: viewport, sink: sink);
        sink.ThrowOnUp = true;
        _ = Assert.Throws<InvalidOperationException>(() => mapper.Button(button: 1, down: false, milliseconds: 30, x: 10, y: 10, viewport: viewport, sink: sink));
        Assert.True(sink.UpDoubles[^1]);
        sink.ThrowOnUp = false;
        mapper.Button(button: 1, down: false, milliseconds: 40, x: 10, y: 10, viewport: viewport, sink: sink);
        Assert.False(sink.UpDoubles[^1]);
    }

    private sealed class CountingSink : IDisplayEvents
    {
        public int Leaves { get; private set; }
        public int Downs { get; private set; }
        public List<bool> UpDoubles { get; } = [];
        public bool ThrowOnLeave { get; set; }
        public bool ThrowOnDouble { get; set; }
        public bool ThrowOnUp { get; set; }

        public void MouseMove(ShiftStates shift, int x, int y)
        {
            if (x != -1)
            {
                return;
            }

            Leaves++;
            if (ThrowOnLeave)
            {
                throw new InvalidOperationException("leave");
            }
        }

        public void MouseDown(MouseButton button, ShiftStates shift, int x, int y) => Downs++;

        public void DoubleClick()
        {
            if (ThrowOnDouble)
            {
                throw new InvalidOperationException("double");
            }
        }

        public void MouseUp(MouseButton button, ShiftStates shift, int x, int y)
        {
            UpDoubles.Add(shift.Contains(ShiftStates.Double));
            if (ThrowOnUp)
            {
                throw new InvalidOperationException("up");
            }
        }
    }
}
