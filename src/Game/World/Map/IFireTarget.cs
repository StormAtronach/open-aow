// Map field fire damage notification (#349 group M4: 0x1105).
using Aow.Game.World.Terrain;

namespace Aow.Game.World.Map;

/// <summary>
/// A sprite on a map field that reacts to fire damage during a <see cref="MapField"/> walk.
/// Topmost implementers declare <c>Burn</c> as <c>public virtual</c> and subclasses override it.
/// </summary>
public interface IFireTarget
{
    /// <summary>Applies fire damage from <paramref name="fire"/> on <paramref name="visit"/>.</summary>
    void Burn(Fire fire, MapFieldVisit visit) { }
}
