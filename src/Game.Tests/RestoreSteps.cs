using System.Runtime.ExceptionServices;

namespace Aow.Game.Tests;

// Runs named restore steps in order, each in its own try. The run finishes, then the first
// failure is rethrown. The hook runs ahead of each step, so a fact can make one step throw.
internal static class RestoreSteps
{
    internal static void Run(Action<string> hook, params ReadOnlySpan<(string Name, Action Restore)> steps)
    {
        ExceptionDispatchInfo? first = null;
        foreach ((string name, Action restore) in steps)
        {
            try
            {
                hook(name);
                restore();
            }
            catch (Exception exception)
            {
                first ??= ExceptionDispatchInfo.Capture(exception);
            }
        }

        first?.Throw();
    }
}
