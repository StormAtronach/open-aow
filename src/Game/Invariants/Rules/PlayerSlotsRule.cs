using Aow.Game.Session;

namespace Aow.Game.Invariants.Rules;

/// <summary>
/// Every player knows its own slot, and the turn order names each player slot at most once, the
/// independent player first (AoWHSMap.PAS:2723).
/// </summary>
public sealed class PlayerSlotsRule : InvariantRule
{
    public override string Name => "player-slots";

    public override bool IsCheap => true;

    public override IEnumerable<InvariantViolation> Check(InvariantWorld world)
    {
        for (int slot = 0; slot < world.Players.Count; slot++)
        {
            Player player = world.Players[slot];
            if (player.PlayerIndex != PlayerId.FromInt32(slot))
            {
                yield return Violation(world, key: $"index:p{slot}", subject: player, message: $"is in slot {slot} and has the index {Describe(player.PlayerIndex)}");
            }
        }

        if (world.TurnOrder.Count > 0 && world.TurnOrder[0] != 0)
        {
            yield return Violation(world, key: "turn-order:first", subject: $"turn order {string.Join(separator: ",", values: world.TurnOrder)}", message: $"starts with slot {world.TurnOrder[0]} instead of the independent player 0");
        }

        HashSet<int> ordered = [];
        foreach (byte slot in world.TurnOrder)
        {
            if (slot >= world.Players.Count)
            {
                yield return Violation(world, key: $"turn-order:range:p{slot}", subject: $"turn order {string.Join(separator: ",", values: world.TurnOrder)}", message: $"names the slot {slot}, which holds no player");
            }
            else if (!ordered.Add(slot))
            {
                yield return Violation(world, key: $"turn-order:dup:p{slot}", subject: $"turn order {string.Join(separator: ",", values: world.TurnOrder)}", message: $"names the slot {slot} twice");
            }
        }
    }
}
