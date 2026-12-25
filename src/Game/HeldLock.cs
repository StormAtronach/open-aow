namespace Aow.Game;

/// <summary>
/// A count or a flag that a method raised. The first Dispose gives it back, and every later Dispose does nothing
/// (docs/specs/deviations.md section 270). A release that throws while an exception ends the scope is logged,
/// and that exception continues. A release that throws on its own leaves, also in a scope inside a catch block.
/// </summary>
public class HeldLock : IDisposable
{
    private readonly string _name;
    private readonly nint _outerException = TeardownSequence.CurrentException();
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
        TeardownSequence.RunRelease(_name, release: release, outerException: _outerException);
    }

    /// <summary>The count, or the value that the holder gives back after a failure, stays. Another method lowers the count, or it ends with its object.</summary>
    public void KeepRaised() => _release = null;
}
