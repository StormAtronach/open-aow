// Map field sight and player-change interface (#349 group M5: 0x110A, 0x110B, 0x110D).
using Aow.Game.Session;

namespace Aow.Game.World.Map;

/// <summary>
/// A sprite on a map field that contributes player sight, true sight, or reacts to nearby
/// player changes during a <see cref="MapField"/> walk. Topmost implementers declare handled
/// members <c>public virtual</c> and subclasses override them.
/// </summary>
public interface IFieldViewer
{
    /// <summary>Returns true when this sprite sees <paramref name="visit"/> for <paramref name="player"/> within <paramref name="radius"/>, or null to continue the walk.</summary>
    bool? SeesFor(PlayerId? player, int radius, MapFieldVisit visit) => null;

    /// <summary>Returns true when this sprite has true sight of <paramref name="visit"/> for <paramref name="player"/> within <paramref name="radius"/>, or null to continue the walk.</summary>
    bool? TrueSightFor(PlayerId? player, int radius, MapFieldVisit visit) => null;

    /// <summary>Notifies this sprite that a player changed at distance <paramref name="radius"/> from <paramref name="visit"/>.</summary>
    void PlayerChanged(int radius, MapFieldVisit visit) { }
}
