namespace Aow.Game.World.Map;

// The stored game-over events flush when the count reaches zero.
public sealed class GameOverEventLock : HeldLock
{
    internal GameOverEventLock(StrategicMap map) : base("game over lock", release: map.ReleaseGameOverEventLock)
    {
    }
}
