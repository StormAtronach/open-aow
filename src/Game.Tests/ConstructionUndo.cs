namespace Aow.Game.Tests;

// Records an undo immediately after a constructor write. Dispose runs the undos newest first.
// A throw in the constructor disposes the recorded undos and then rethrows.
internal sealed class ConstructionUndo : IDisposable
{
    private readonly Stack<Action> _undos = new();
    private bool _disposed;

    internal void Keep(Action undo) => _undos.Push(undo);

    // A half-built scope can throw while it releases objects. The original failure stays the result.
    internal static void Call(Action restore)
    {
        try
        {
            restore();
        }
        catch (Exception)
        {
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Exception? first = null;
        while (_undos.Count > 0)
        {
            try
            {
                _undos.Pop()();
            }
            catch (Exception exception)
            {
                first ??= exception;
            }
        }

        if (first is not null)
        {
            throw first;
        }
    }
}
