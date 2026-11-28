using Aow.Engine.Nodes;
using Aow.Game.AI.Groups;
using Aow.Game.Magic.Abilities;
using Aow.Game.Units;

namespace Aow.Game.Invariants.Rules;

/// <summary>
/// A unit and its AI group agree. A registered unit's group is a live group that holds it, as a
/// member or as the transporter, under the group's id, and every member of a group names that
/// group (AIGroup.pas:365 and 401).
/// </summary>
public sealed class AIGroupMembershipRule : InvariantRule
{
    public override string Name => "ai-group-membership";

    public override bool IsCheap => true;

    public override IEnumerable<InvariantViolation> Check(InvariantWorld world)
    {
        KeyedReferenceSet<int, AIGroup> groups = new();
        foreach (AIGroup group in world.Groups)
        {
            _ = groups.Add(group.GroupId, value: group);
        }

        if (world.UnitControl is UnitControl control)
        {
            for (int i = 0; i < control.Units.Count; i++)
            {
                if (control.Units[i] is not Troop troop)
                {
                    continue;
                }

                if (troop.Group is not AIGroup group)
                {
                    if (troop.GroupId != 0)
                    {
                        yield return Violation(world, key: $"stale-id:u{troop.UnitId}", subject: troop, message: $"has no group and still holds the group id {troop.GroupId}");
                    }

                    continue;
                }

                if (group.IsDisposed)
                {
                    yield return Violation(world, key: $"disposed-group:u{troop.UnitId}", subject: troop, message: $"names the disposed group {group}");
                }
                else if (!groups.Contains(group.GroupId, value: group))
                {
                    yield return Violation(world, key: $"missing-group:u{troop.UnitId}", subject: troop, message: $"names the group {group}, which the group manager does not hold");
                }
                else if (group.IndexOfChild(troop) == -1 && !ReferenceEquals(group.Transporter, troop))
                {
                    yield return Violation(world, key: $"not-in-group:u{troop.UnitId}", subject: troop, message: $"names the group {group}, which does not hold it");
                }
                else if (troop.GroupId != group.GroupId)
                {
                    yield return Violation(world, key: $"id-mismatch:u{troop.UnitId}", subject: troop, message: $"has the group id {troop.GroupId} and is in the group {group} of id {group.GroupId}");
                }
            }
        }

        if (world.GroupManager is AIGroupManager manager)
        {
            int count = manager.GetCount();
            for (int i = 0; i < count; i++)
            {
                EngineObject? child = manager.GetChild(i);
                if (child is not AIGroup)
                {
                    yield return Violation(world, key: $"manager-slot:i{i}", subject: manager, message: $"holds {child?.GetType().Name ?? "nothing"} in slot {i} instead of an AI group");
                }
            }
        }

        foreach (AIGroup group in world.Groups)
        {
            if (group.IsDisposed)
            {
                yield return Violation(world, key: $"disposed:g{group.GroupId}", subject: group, message: "is disposed while still in the group manager");
                continue;
            }

            int count = group.GetCount();
            for (int i = 0; i < count; i++)
            {
                EngineObject? child = group.GetChild(i);
                if (child is not Troop troop)
                {
                    yield return Violation(world, key: $"child:g{group.GroupId}:i{i}", subject: group, message: $"holds {child?.GetType().Name ?? "nothing"} in slot {i} instead of a troop");
                }
                else if (!ReferenceEquals(troop.Group, group))
                {
                    yield return Violation(world, key: $"backlink:u{troop.UnitId}:g{group.GroupId}", subject: troop, message: $"is in the group {group} and names the group {troop.Group?.ToString() ?? "(none)"}");
                }
            }
        }
    }
}
