// Map field AI target query (#349 group M8: 0x1200).
using Aow.Game.AI;

namespace Aow.Game.World.Map;

/// <summary>
/// A sprite on a map field that updates an <see cref="AITargetQuery"/> during a
/// <see cref="MapField"/> walk. Topmost implementers declare handled members
/// <c>public virtual</c> and subclasses override them.
/// </summary>
public interface IAITarget
{
    /// <summary>Updates <paramref name="query"/> on <paramref name="visit"/>, returning true to stop the walk when priority drops below zero.</summary>
    bool? UpdateAITarget(AITargetQuery query, MapFieldVisit visit) => null;
}
