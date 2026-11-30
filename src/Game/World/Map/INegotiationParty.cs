// Map field negotiation queries (#349 group M7: 0x110E, 0x110F, 0x1125).
using Aow.Game.Commands;
using Aow.Game.Events;

namespace Aow.Game.World.Map;

/// <summary>
/// A sprite on a map field that participates in negotiation requests, offers, and
/// independent-relation queries during a <see cref="MapField"/> walk. Topmost implementers
/// declare handled members <c>public virtual</c> and subclasses override them.
/// </summary>
public interface INegotiationParty
{
    /// <summary>Handles an incoming negotiate request on <paramref name="visit"/> and returns true when accepted.</summary>
    bool IncomingNegotiateRequest(NegotiateRequestEventLog request, MapFieldVisit visit) => false;

    /// <summary>Handles an incoming negotiate offer on <paramref name="visit"/>, returning true to stop the walk or null to continue.</summary>
    bool? IncomingNegotiateOffer(NegotiateTokenEvent offer, MapFieldVisit visit) => null;

    /// <summary>Returns the independent relation on <paramref name="visit"/>, or null to continue the walk.</summary>
    sbyte? GetIndependentRelation(MapFieldVisit visit) => null;
}
