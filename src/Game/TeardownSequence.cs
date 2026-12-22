using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Aow.Rtl;

namespace Aow.Game;

// A teardown runs every step. A throw is kept and the later steps still run.
// The first exception reaches the caller. Each later exception is logged with the step name.
internal ref struct TeardownSequence
{
    private ExceptionDispatchInfo? _first;

    public void Step(string name, Action step)
    {
        try
        {
            step();
        }
        catch (Exception error)
        {
            if (_first is null)
            {
                _first = ExceptionDispatchInfo.Capture(error);
            }
            else
            {
                HostLog.Fallback(RtlHost.Logger, error: error, location: name);
            }
        }
    }

    public readonly void Finish() => _first?.Throw();

    // True while a throw is still walking its finally blocks. A release that runs
    // after the catch sees false, so its own throw becomes the failure of that call.
    internal static bool ExceptionInFlight() => Marshal.GetExceptionPointers() != IntPtr.Zero;

    // A flush that throws while another exception is in flight is logged. The in-flight
    // exception continues. A flush that throws on its own leaves.
    internal static void RunRelease(string name, Action release)
    {
        bool inFlight = ExceptionInFlight();
        try
        {
            release();
        }
        catch (Exception error) when (inFlight)
        {
            HostLog.Fallback(RtlHost.Logger, error: error, location: name);
        }
    }

    public override readonly bool Equals(object? obj)
        => throw new NotSupportedException("TeardownSequence does not support value equality or identity hashing (issue 417).");

    public override readonly int GetHashCode()
        => throw new NotSupportedException("TeardownSequence does not support identity hashing on the game thread (issue 417).");
}
