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

    // The exception that is thrown now, 0 without one. It stays the current one in the whole body of its catch
    // block, so code that runs there compares it with the one at its start.
    internal static nint CurrentException() => Marshal.GetExceptionPointers();

    // True while a throw is still walking its finally blocks, and in the body of a catch block. The exception that
    // was current at the start of a scope does not count. A release that runs after the catch sees false, so its
    // own throw becomes the failure of that call.
    internal static bool ExceptionInFlight(nint outerException = 0)
        => CurrentException() is var current && current != 0 && current != outerException;

    // A flush that throws while another exception is in flight is logged. The in-flight
    // exception continues. A flush that throws on its own leaves.
    internal static void RunRelease(string name, Action release, nint outerException = 0)
    {
        bool inFlight = ExceptionInFlight(outerException);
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
