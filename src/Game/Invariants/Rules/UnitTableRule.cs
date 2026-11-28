using Aow.Game.Magic.Abilities;
using Aow.Game.Units;

namespace Aow.Game.Invariants.Rules;

/// <summary>
/// The unit registry agrees with itself: every listed unit is registered once under its own id,
/// and every id names a listed unit. Two live units never share an id (Unit.PAS:48 to 100).
/// </summary>
public sealed class UnitTableRule : InvariantRule
{
    public override string Name => "unit-table";

    public override bool IsCheap => true;

    public override IEnumerable<InvariantViolation> Check(InvariantWorld world)
    {
        if (world.UnitControl is not UnitControl control)
        {
            yield break;
        }

        KeyedReferenceSet<int, Troop> listed = new();
        for (int i = 0; i < control.Units.Count; i++)
        {
            if (control.Units[i] is not Troop troop)
            {
                yield return Violation(world, key: $"null-slot:{i}", subject: control, message: $"holds no unit in slot {i}");
                continue;
            }

            if (!listed.Add(troop.UnitId, value: troop))
            {
                yield return Violation(world, key: $"dup:u{troop.UnitId}", subject: troop, message: "is in the unit list twice");
                continue;
            }

            if (!troop.UnitStatus.Contains(UnitStatuses.Registered))
            {
                yield return Violation(world, key: $"unregistered:u{troop.UnitId}", subject: troop, message: "is in the unit list without the registered status");
            }

            if (!control.UnitTable.TryGetValue(troop.UnitId, out Troop? stored) || !ReferenceEquals(stored, troop))
            {
                yield return Violation(world, key: $"table-mismatch:u{troop.UnitId}", subject: troop, message: $"is in the unit list, and the unit table holds {stored?.ToString() ?? "nothing"} at its id {troop.UnitId}");
            }
        }

        foreach ((int id, Troop? troop) in control.UnitTable)
        {
            if (troop is null)
            {
                yield return Violation(world, key: $"table-null:u{id}", subject: control, message: $"holds no unit at id {id}");
            }
            else if (troop.UnitId != id)
            {
                yield return Violation(world, key: $"table-id:u{id}:u{troop.UnitId}", subject: troop, message: $"is in the unit table at id {id}");
            }
            else if (!listed.Contains(id, value: troop))
            {
                yield return Violation(world, key: $"not-listed:u{id}", subject: troop, message: "is in the unit table and not in the unit list");
            }
        }
    }
}
