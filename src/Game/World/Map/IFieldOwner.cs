// Map field owner queries (#349 group M2: 0x1100, 0x1101, 0x1130).
using Aow.Game.Session;
using Aow.Game.World.Movement;

namespace Aow.Game.World.Map;

/// <summary>
/// A sprite on a map field that answers owner, move-action, and player-seen queries during a
/// <see cref="MapField"/> walk. Topmost implementers declare handled members
/// <c>public virtual</c> and subclasses override them.
/// </summary>
public interface IFieldOwner
{
    /// <summary>Returns the owning player on <paramref name="visit"/>, or null to continue the walk.</summary>
    PlayerId? GetFieldPlayer(MapFieldVisit visit) => null;

    /// <summary>Returns the updated move action for <paramref name="player"/> on <paramref name="visit"/>.</summary>
    MoveAction GetMoveAction(PlayerId? player, MoveAction currentAction, MapFieldVisit visit) => currentAction;

    /// <summary>
    /// Returns the player seen on <paramref name="visit"/>, or null to continue the walk.
    /// When <paramref name="seenAlways"/> is true, concealed armies report their player.
    /// </summary>
    PlayerId? GetPlayerSeen(MapFieldVisit visit, bool seenAlways) => null;
}
