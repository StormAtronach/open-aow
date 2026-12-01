// Map field clear-terrain notification (#349 group M1: 0x10).

namespace Aow.Game.World.Map;

/// <summary>
/// A sprite on a map field that reacts when terrain is cleared during a <see cref="MapField"/>
/// walk. Topmost implementers declare <c>ClearTerrain</c> as <c>public virtual</c> and
/// subclasses override it.
/// </summary>
public interface IClearableSprite
{
    /// <summary>Clears or updates this sprite on <paramref name="visit"/>.</summary>
    void ClearTerrain(MapFieldVisit visit) { }
}
