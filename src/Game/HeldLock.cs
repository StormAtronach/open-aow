namespace Aow.Game;

/// <summary>
/// A count that a method raised. The first Dispose gives it back, and every later Dispose does nothing
/// (docs/specs/deviations.md section 270). A release that throws while another exception is in flight is logged,
/// and that exception continues. A release that throws on its own leaves.
/// </summary>
public class HeldLock : IDisposable
{
    private readonly string _name;
    private Action? _release;

    internal HeldLock(string name, Action release)
    {
        _name = name;
        _release = release;
    }

    public void Dispose()
    {
        Action? release = _release;
        if (release is null)
        {
            return;
        }

        _release = null;
        TeardownSequence.RunRelease(_name, release: release);
    }
}
