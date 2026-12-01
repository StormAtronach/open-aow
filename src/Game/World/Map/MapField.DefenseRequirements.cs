
using Aow.Game.AI;
using Aow.Game.AI.Groups;
using Aow.Game.Session;
using Aow.Game.World.Structures;

namespace Aow.Game.World.Map;

public partial class MapField
{
    public bool GetAITarget(AIGroupControl control, in AITargetInfo info, out AITargetData data)
    {
        AITargetQuery query = new() { Info = info };
        try
        {
            _ = Ask<IAITarget, bool>((target, visit) => target.UpdateAITarget(query, visit: visit));
        }
        finally
        {
            data = query.Data;
        }
        return data.Priority != 0;
    }

    public void GetDefenseRequirements(PlayerId? player, out DefenseRequirements requirements)
    {
        PlayerId? normalizedPlayer = player.NormalizeOptional();
        DefenseRequirements running = default;
        _ = Ask<Structure, bool>((structure, visit) =>
            structure.GetDefenseRequirements(normalizedPlayer, requirements: ref running, visit: visit) ? true : null);
        requirements = running;
    }
}
