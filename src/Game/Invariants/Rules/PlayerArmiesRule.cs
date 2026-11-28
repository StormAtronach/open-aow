using Aow.Engine.Nodes;
using Aow.Game.Session;
using Aow.Game.Units;

namespace Aow.Game.Invariants.Rules;

/// <summary>
/// Each entry in a player's army list is a distinct live activated army belonging to that player
/// (Army.PAS:870, 1186 and 1298). <see cref="ArmyRegistrationRule"/> checks the reverse direction
/// against map and site armies at turn end.
/// </summary>
public sealed class PlayerArmiesRule : InvariantRule
{
    public override string Name => "player-armies";

    public override bool IsCheap => true;

    public override IEnumerable<InvariantViolation> Check(InvariantWorld world)
    {
        KeyedReferenceSet<ArmyKey, Army> listed = new();
        for (int slot = 0; slot < world.Players.Count; slot++)
        {
            Player player = world.Players[slot];
            PlayerId id = PlayerId.FromInt32(slot);
            ArmyList list = player.Armies.Holder;
            if (list.IsDisposed)
            {
                yield return Violation(world, key: $"disposed-list:p{slot}", subject: player, message: "has a disposed army list");
                continue;
            }

            int count = list.GetCount();
            for (int i = 0; i < count; i++)
            {
                EngineObject? child = list.GetChild(i);
                if (child is not Army army)
                {
                    string description = child is null ? "no army" : $"a {child.GetType().Name}";
                    yield return Violation(world, key: $"slot:p{slot}:i{i}", subject: player, message: $"holds {description} in slot {i} of its army list");
                }
                else if (army.IsDisposed)
                {
                    yield return Violation(world, key: $"disposed:{ArmyKeyPart(army, listSlot: slot, listIndex: i)}", subject: Describe(army), message: $"is in the army list of player {slot} and is disposed");
                }
                else if (!listed.Add(ArmyKey.Of(army), value: army))
                {
                    yield return Violation(world, key: $"dup:{ArmyKeyPart(army, listSlot: slot, listIndex: i)}", subject: Describe(army), message: $"is in the army list of player {slot} twice or in a second army list");
                }
                else if (army.Player != id)
                {
                    yield return Violation(world, key: $"player:{ArmyKeyPart(army, listSlot: slot, listIndex: i)}", subject: Describe(army), message: $"is in the army list of player {slot}");
                }
                else if (!army.Status.Contains(ArmyStatuses.Activated))
                {
                    yield return Violation(world, key: $"inactive:{ArmyKeyPart(army, listSlot: slot, listIndex: i)}", subject: Describe(army), message: $"is in the army list of player {slot} and is not activated");
                }
            }
        }
    }
}
