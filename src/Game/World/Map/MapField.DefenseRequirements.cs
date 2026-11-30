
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

    public void GetDefenseRequirements(PlayerId? player, out DefenseRequirements requirements) => requirements = Ask<Structure, DefenseRequirements>((structure, visit) => structure.GetDefenseRequirements(player, visit: visit)) ?? default;
}
