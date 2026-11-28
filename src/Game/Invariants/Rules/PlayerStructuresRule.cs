using Aow.Engine.Nodes;
using Aow.Game.Session;
using Aow.Game.World;
using Aow.Game.World.Structures;

namespace Aow.Game.Invariants.Rules;

/// <summary>
/// A player's structure list holds each structure of the player once and nothing else, and every
/// activated structure with a player is in that player's list (Structur.PAS:2130 and 2285).
/// </summary>
public sealed class PlayerStructuresRule : InvariantRule
{
    public override string Name => "player-structures";

    public override bool IsCheap => true;

    public override IEnumerable<InvariantViolation> Check(InvariantWorld world)
    {
        KeyedReferenceSet<int, PlayerStructure>? registered = null;
        if (world.StructureControl is StructureControl registry)
        {
            registered = new();
            for (int i = 0; i < registry.GetCount(); i++)
            {
                if (registry.GetRawChild(i) is PlayerStructure structure)
                {
                    _ = registered.Add(structure.StructureId, value: structure);
                }
            }
        }

        KeyedReferenceSet<int, PlayerStructure> listed = new();
        for (int slot = 0; slot < world.Players.Count; slot++)
        {
            Player player = world.Players[slot];
            PlayerStructureList structures = player.Structures;
            if (structures.IsDisposed)
            {
                yield return Violation(world, key: $"disposed-list:p{slot}", subject: player, message: "has a disposed structure list");
                continue;
            }

            int count = structures.GetCount();
            for (int i = 0; i < count; i++)
            {
                EngineObject? child = structures.GetChild(i);
                if (child is not PlayerStructure structure)
                {
                    string description = child is null ? "no structure" : $"a {child.GetType().Name}";
                    yield return Violation(world, key: $"slot:p{slot}:i{i}", subject: player, message: $"holds {description} in slot {i} of its structure list");
                }
                else if (!listed.Add(structure.StructureId, value: structure))
                {
                    yield return Violation(world, key: $"dup:s{structure.StructureId}", subject: structure, message: $"is in the structure list of player {slot} twice or in a second structure list");
                }
                else if (structure.Player != PlayerId.FromInt32(slot))
                {
                    yield return Violation(world, key: $"player:s{structure.StructureId}", subject: structure, message: $"belongs to player {Describe(structure.Player)} and is in the structure list of player {slot}");
                }
                else if (registered is not null && !registered.Contains(structure.StructureId, value: structure))
                {
                    yield return Violation(world, key: $"unregistered:s{structure.StructureId}", subject: structure, message: $"is in the structure list of player {slot} and is not registered in the structure registry");
                }
            }
        }

        if (world.StructureControl is not StructureControl control)
        {
            yield break;
        }

        for (int i = 0; i < control.GetCount(); i++)
        {
            if (control.GetRawChild(i) is PlayerStructure structure && structure.Status.Contains(MapObjectStatuses.Activated)
                && structure.Player is PlayerId player && player.Index < world.Players.Count && !listed.Contains(structure.StructureId, value: structure))
            {
                yield return Violation(world, key: $"missing:s{structure.StructureId}", subject: structure, message: $"is activated and not in the structure list of player {player}");
            }
        }
    }
}
