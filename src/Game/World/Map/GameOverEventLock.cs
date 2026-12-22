namespace Aow.Game.World.Map;

// The first Dispose gives the lock back. Every later Dispose does nothing.
// The stored game-over events flush when the count reaches zero. A flush that
// throws while another exception is in flight is logged and that exception
// continues. A flush that throws on its own leaves.
public sealed class GameOverEventLock : IDisposable
{
    private StrategicMap? _map;

    internal GameOverEventLock(StrategicMap map) => _map = map;

    public void Dispose()
    {
        StrategicMap? stored = _map;
        if (stored is null)
        {
            return;
        }

        _map = null;
        stored.ReleaseGameOverEventLock();
    }
}
