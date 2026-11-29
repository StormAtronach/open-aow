using Aow.Engine.Nodes;
using Aow.Game.World.Structures;

namespace Aow.Game.Invariants.Rules;

/// <summary>The structure registry holds each structure once, under an id no other structure has (Structur.PAS:3281).</summary>
public sealed class StructureIdsRule : InvariantRule
{
    public override string Name => "structure-ids";

    public override bool IsCheap => true;

    public override IEnumerable<InvariantViolation> Check(InvariantWorld world)
    {
        if (world.StructureControl is not StructureControl control)
        {
            yield break;
        }

        Dictionary<int, Structure> byId = [];
        KeyedReferenceSet<int, Structure> registered = new();
        for (int i = 0; i < control.GetCount(); i++)
        {
            EngineObject? child = control.GetRawChild(i);
            if (child is not Structure structure)
            {
                string description = child is null ? "no structure" : $"a {child.GetType().Name}";
                yield return Violation(world, key: $"slot:i{i}", subject: control, message: $"holds {description} in slot {i}");
            }
            else if (!registered.Add(structure.StructureId, value: structure))
            {
                yield return Violation(world, key: $"dup:s{structure.StructureId}", subject: structure, message: "is registered twice");
            }
            else if (!byId.TryAdd(structure.StructureId, value: structure))
            {
                yield return Violation(world, key: $"id:s{structure.StructureId}:i{i}", subject: structure, message: $"has the id {structure.StructureId} of {byId[structure.StructureId]}");
            }
        }
    }
}
