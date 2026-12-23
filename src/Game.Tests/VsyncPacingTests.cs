using Aow.Game.Draw;
using Aow.Game.Host;

namespace Aow.Game.Tests;

public sealed class VsyncPacingTests
{
    [Fact]
    public void VsyncPresentationDoesNotAddASingleRefreshSlip()
    {
        IClock previousClock = RtlHost.Clock;
        SimulatedClock clock = new();
        VsyncHost host = new(clock);
        Display display = new(null!) { Host = host };
        SdlDisplayController controller = new(host);
        try
        {
            RtlHost.Clock = clock;
            display.SetUpdateFrameHandler((_, _, _) => { });
            Assert.Equal(DisplayControllerError.Ok, display.ActivateDisplayController(controller));
            const int frames = 130;
            for (int frame = 0; frame < frames; frame++)
            {
                display.UpdateFrame();
            }

            Assert.Equal(frames, host.PresentTimes.Count);
            double[] intervals = [.. host.PresentTimes.Skip(1).Select((time, index) => time - host.PresentTimes[index])];
            double[] slips = [.. intervals.Where(interval => interval > 40)];
            Assert.True(slips.Length == 0, userMessage: $"{slips.Length} single-refresh slips in {frames} frames: {string.Join(", ", values: slips.Select(interval => interval.ToString("F3")))} ms");
        }
        finally
        {
            display.Dispose();
            controller.Dispose();
            RtlHost.Clock = previousClock;
        }
    }

    private sealed class SimulatedClock : IClock
    {
        public DateTime Now => DateTime.UnixEpoch;
        public uint TickCount => (uint)ElapsedMilliseconds;
        public double ElapsedMilliseconds { get; private set; }

        public void WaitMilliseconds(int milliseconds) => ElapsedMilliseconds += milliseconds;

        public void WaitUntil(double deadline)
        {
            if (deadline > ElapsedMilliseconds)
            {
                ElapsedMilliseconds = deadline;
            }
        }

        public void Advance(double milliseconds) => ElapsedMilliseconds += milliseconds;
    }

    private sealed class VsyncHost(SimulatedClock clock) : IDisplayHost
    {
        private const double RefreshMilliseconds = 1_000.0 / 60;

        public List<double> PresentTimes { get; } = [];
        public (int Width, int Height) ClientSize => (640, 480);
        public bool Fullscreen { get; set; }
        public bool HasFocus => false;

        public void Present(in LockedSurface backSurface)
        {
            double nextRefresh = (Math.Floor(clock.ElapsedMilliseconds / RefreshMilliseconds) + 1) * RefreshMilliseconds;
            clock.WaitUntil(nextRefresh);
            clock.Advance(0.01);
            PresentTimes.Add(clock.ElapsedMilliseconds);
        }

        public (int X, int Y, bool Inside) PointerPosition() => (-1, -1, false);

        public void PumpEvents(IDisplayEvents sink) { }

        public void ShowSystemCursor(bool show) { }
    }
}
