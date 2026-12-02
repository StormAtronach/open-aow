// Map field battle strength query (#349 group M6: 0x1108).
using Aow.Game.Combat;

namespace Aow.Game.World.Map;

/// <summary>
/// A sprite on a map field that contributes friendly and enemy strength to a
/// <see cref="BattleFieldInfo"/> query during a <see cref="MapField"/> walk. Topmost
/// implementers declare <c>GetBattleFieldStrength</c> as <c>public virtual</c> and subclasses
/// override it.
/// </summary>
public interface IBattleFieldInfoSource
{
    /// <summary>Returns this sprite's strength contribution for <paramref name="info"/> on <paramref name="visit"/>.</summary>
    BattleFieldStrength GetBattleFieldStrength(in BattleFieldInfo info, MapFieldVisit visit) => default;
}
