using Aow.Game.Host;
using Aow.Platform;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 528. The headless host and a test host leave a throwing input handler uncaught, so a
/// defect still fails the run. The playable SDL host is the only host that catches.
/// </summary>
public sealed class InputDispatchFailFastTests
{
    [Fact]
    public void AHeadlessWheelLeavesAThrowingHandlerUncaught()
    {
        using IDisposable isolation = InputFault.IsolateForTests();
        string directory = Path.Combine(AppContext.BaseDirectory, "probe-temp", Guid.NewGuid().ToString("N"));
        HeadlessDisplayHost host = new(directory);
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => host.Wheel(y: 1, direction: 0, x: 0, yPosition: 0, sink: new ThrowingSink()));
        Assert.Equal("wheel", error.Message);
        Assert.False(InputFault.StateUnknown);
    }

    private sealed class ThrowingSink : IDisplayEvents
    {
        public void MouseWheel(int steps, ShiftStates shift, int x, int y) => throw new InvalidOperationException("wheel");
    }
}
