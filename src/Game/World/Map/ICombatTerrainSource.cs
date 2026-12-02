// Map field combat terrain tag query (#349 group M6: 0x1122).

namespace Aow.Game.World.Map;

/// <summary>
/// A sprite on a map field that supplies a combat terrain tag during a <see cref="MapField"/>
/// walk. Topmost implementers declare <c>GetCombatTerrainTag</c> as <c>public virtual</c> and
/// subclasses override it.
/// </summary>
public interface ICombatTerrainSource
{
    /// <summary>Returns this sprite's combat terrain tag on <paramref name="visit"/>, or null to continue the walk.</summary>
    int? GetCombatTerrainTag(MapFieldVisit visit) => null;
}
