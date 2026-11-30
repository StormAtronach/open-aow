// Map field army presence notifications (#349 group M3: 0x1102, 0x1103, 0x1124, 0x1140, 0x1142).
using Aow.Game.Draw;

namespace Aow.Game.World.Map;

/// <summary>
/// A sprite on a map field that observes army placement, removal, updates, departure, and
/// arrival during a <see cref="MapField"/> walk. Topmost implementers declare handled members
/// <c>public virtual</c> and subclasses override them.
/// </summary>
public interface IArmyPresenceObserver
{
    /// <summary>Notifies this sprite that <paramref name="sprite"/> was placed on <paramref name="visit"/>.</summary>
    void ArmyPlaced(ArmyHexSprite sprite, MapFieldVisit visit) { }

    /// <summary>Notifies this sprite that <paramref name="sprite"/> was removed from <paramref name="visit"/>.</summary>
    void ArmyRemoved(ArmyHexSprite sprite, MapFieldVisit visit) { }

    /// <summary>Notifies this sprite that <paramref name="sprite"/> changed on <paramref name="visit"/>.</summary>
    void ArmyChanged(ArmyHexSprite sprite, MapFieldVisit visit) { }

    /// <summary>Notifies this sprite that <paramref name="sprite"/> is moving to <paramref name="destination"/> from <paramref name="visit"/>.</summary>
    void ArmyMoving(ArmyHexSprite sprite, MapField destination, MapFieldVisit visit) { }

    /// <summary>Notifies this sprite that <paramref name="sprite"/> arrived on <paramref name="visit"/>.</summary>
    void ArmyArrived(ArmyHexSprite sprite, MapFieldVisit visit) { }
}
