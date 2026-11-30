// Map field hazard query (#349 group M4: 0x1120).
using Aow.Game.Draw;

namespace Aow.Game.World.Map;

/// <summary>
/// A sprite on a map field that reports whether it endangers an army during a
/// <see cref="MapField"/> walk. Topmost implementers declare <c>Endangers</c> as
/// <c>public virtual</c> and subclasses override it.
/// </summary>
public interface IFieldHazard
{
    /// <summary>Returns true when this hazard harms <paramref name="sprite"/> on <paramref name="visit"/>, or null to continue the walk.</summary>
    bool? Endangers(ArmyHexSprite sprite, MapFieldVisit visit) => null;
}
