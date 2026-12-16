using Aow.Engine.Nodes;

namespace Aow.Game.Combat;

// Runs the work that follows construction of a refcounted object. The object starts at
// refcount 1. A throw releases that reference and the original exception continues, unless
// the work handed the object to an owner that releases it. The construct function returns
// the object before any later call, so a throw inside an object initializer is outside this
// helper and the caller keeps that work in the initialize action.
internal static class RefCountedInitialization
{
    // The delegate is the only thread-static value. It does not keep a game object alive after Run returns.
    [ThreadStatic]
    private static Action<object>? s_observe;

    // A test watches each object as Run receives it. Nested Run calls name each object in order.
    // The scope restores the previous delegate.
    internal static IDisposable Observe(Action<object> observe)
    {
        Action<object>? previous = s_observe;
        s_observe = observe;
        return new ObserveScope(previous);
    }

    internal static void ReleaseOnFailure(IRefCounted built)
    {
        try
        {
            _ = built.Release();
        }
        catch (Exception releaseError)
        {
            _ = releaseError;
        }
    }

    // Runs the handoff of a built object to its receivers and then ends the creator reference,
    // in a finally, so a throw anywhere in the handoff ends it too. Each receiver takes its own
    // reference before any later step of the handoff can throw, so a stored object keeps the
    // receiver's reference and loses only the creator's. A Release that throws after a throw in
    // the handoff is discarded and the handoff's exception continues. After a handoff that
    // returns, a throwing Release leaves as the creator's own Release did. A null object runs the
    // handoff and releases nothing.
    internal static void HandOffAndRelease<T>(T? built, Action handOff)
        where T : class, IRefCounted
    {
        bool handedOff = false;
        try
        {
            handOff();
            handedOff = true;
        }
        finally
        {
            if (built is not null)
            {
                if (handedOff)
                {
                    _ = built.Release();
                }
                else
                {
                    ReleaseOnFailure(built);
                }
            }
        }
    }

    // The same handoff for a site whose original released the object before later work of the
    // same scope. The handoff ends the creator reference itself through the action it receives,
    // at the point the original released it, and the later work stays in the handoff. A throw
    // before that point ends the reference in the finally. A throw after it releases nothing more.
    internal static void HandOffAndRelease<T>(T? built, Action<Action> handOff)
        where T : class, IRefCounted
    {
        bool released = false;
        bool handedOff = false;
        try
        {
            handOff(() =>
            {
                if (!released)
                {
                    released = true;
                    _ = built?.Release();
                }
            });
            handedOff = true;
        }
        finally
        {
            if (!released && built is not null)
            {
                if (handedOff)
                {
                    _ = built.Release();
                }
                else
                {
                    ReleaseOnFailure(built);
                }
            }
        }
    }

    internal static T Run<T>(T built, Action initialize)
        where T : class, IRefCounted
        => Run(() => built, initialize: (builtValue, hold) =>
        {
            _ = builtValue;
            _ = hold;
            initialize();
        });

    internal static T Run<T>(T built, Action<Hold> initialize)
        where T : class, IRefCounted
        => Run(() => built, initialize: (_, hold) => initialize(hold));

    internal static T Run<T>(Func<T> construct, Action<T> initialize)
        where T : class, IRefCounted
        => Run(construct, initialize: (built, hold) =>
        {
            _ = hold;
            initialize(built);
        });

    internal static T Run<T>(Func<T> construct, Action<T, Hold> initialize)
        where T : class, IRefCounted
    {
        T built = construct();
        Hold hold = new();
        try
        {
            s_observe?.Invoke(built);
            initialize(built, hold);
            return built;
        }
        catch
        {
            if (!hold.HandedOff)
            {
                ReleaseOnFailure(built);
            }

            throw;
        }
    }

    private sealed class ObserveScope(Action<object>? previous) : IDisposable
    {
        public void Dispose() => s_observe = previous;
    }

    internal sealed class Hold
    {
        public bool HandedOff { get; private set; }

        public void HandOff() => HandedOff = true;
    }
}
