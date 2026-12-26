using Aow.Game.Host;

namespace Aow.Game.AI;

public sealed partial class AIExecutor
{
    // AI.pas:612. The callback records the source work charge.
    public void UseProcessTime(int time)
    {
        HeadlessHooks.ProcessCost?.Invoke(time, _processTimeUsed);
        if (Status.Contains(AIExecutorStatuses.Executing))
        {
            _processTimeUsed += time;
        }
    }
}
