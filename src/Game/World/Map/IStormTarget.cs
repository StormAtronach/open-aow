// Map field storm notification (#349 group M4: 0x1150).
using Aow.Game.Magic.Spells;
using Aow.Game.Session;

namespace Aow.Game.World.Map;

/// <summary>
/// A sprite on a map field that reacts to a storm during a <see cref="MapField"/> walk.
/// Topmost implementers declare <c>TakeStorm</c> as <c>public virtual</c> and subclasses override it.
/// </summary>
public interface IStormTarget
{
    /// <summary>Applies <paramref name="storm"/> at <paramref name="distance"/> cast by <paramref name="player"/> on <paramref name="visit"/>.</summary>
    void TakeStorm(StormType storm, int distance, PlayerId? player, MapFieldVisit visit) { }
}
