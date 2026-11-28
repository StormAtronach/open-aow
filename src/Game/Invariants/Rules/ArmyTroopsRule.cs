using Aow.Engine.Nodes;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;

namespace Aow.Game.Invariants.Rules;

/// <summary>
/// The units of a map army or a site army (exploration site defenders or dungeon prisoners) have
/// that army as their holder and its player as theirs (Army.PAS:1298 hands a new player to every
/// unit), and an activated army holds activated units only (Army.PAS:870).
/// </summary>
public sealed class ArmyTroopsRule : InvariantRule
{
    public override string Name => "army-troops";

    public override IEnumerable<InvariantViolation> Check(InvariantWorld world)
    {
        foreach ((MapField field, ArmyHexSprite sprite) in world.ArmySprites)
        {
            if (sprite.Army is not Army army)
            {
                continue;
            }

            foreach (InvariantViolation violation in CheckArmy(world, army: army, site: null, field: field))
            {
                yield return violation;
            }
        }

        foreach ((Structure site, Army army) in world.SiteArmies)
        {
            foreach (InvariantViolation violation in CheckArmy(world, army: army, site: site, field: null))
            {
                yield return violation;
            }
        }
    }

    private IEnumerable<InvariantViolation> CheckArmy(InvariantWorld world, Army army, Structure? site, MapField? field)
    {
        if (army.IsDisposed)
        {
            yield return Violation(world, key: $"disposed:{ArmyKeyPart(army, site: site, field: field)}", subject: Describe(army), message: site is not null ? $"is disposed while still at {site}" : "is disposed while still on the map");
            yield break;
        }

        bool isActivated = army.Status.Contains(ArmyStatuses.Activated);
        int count = army.Count;
        for (int i = 0; i < count; i++)
        {
            EngineObject? child = army.GetChild(i);
            if (child is not Troop troop)
            {
                yield return Violation(world, key: $"child:{ArmyKeyPart(army, site: site, field: field)}:i{i}", subject: Describe(army), message: $"holds {child?.GetType().Name ?? "nothing"} in slot {i} instead of a troop");
                continue;
            }

            if (!ReferenceEquals(troop.Owner, army))
            {
                yield return Violation(world, key: $"holder:u{troop.UnitId}", subject: troop, message: $"is in {Describe(army)} and has the holder {troop.Owner?.ToString() ?? "(none)"}");
            }

            if (troop.Player != army.Player)
            {
                yield return Violation(world, key: $"player:u{troop.UnitId}", subject: troop, message: $"is in {Describe(army)} and belongs to player {Describe(troop.Player)}");
            }

            if (isActivated && !troop.UnitStatus.Contains(UnitStatuses.Activated))
            {
                yield return Violation(world, key: $"activated:u{troop.UnitId}", subject: troop, message: $"is in the activated {Describe(army)} and is not activated");
            }
        }
    }
}
