using Aow.Game.Draw;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;

namespace Aow.Game.Invariants.Rules;

/// <summary>
/// The army lists and the map agree. An activated army on the map is in its player's army list
/// (Army.PAS:870), and every army in an army list stands on the map, defends a registered
/// exploration site (ExploreS.pas:293 and 339) or is the prisoners army of a registered dungeon
/// (Dungeon.pas:237).
/// </summary>
public sealed class ArmyRegistrationRule : InvariantRule
{
    public override string Name => "army-registration";

    public override IEnumerable<InvariantViolation> Check(InvariantWorld world)
    {
        KeyedReferenceSet<ArmyKey, Army> listed = new();
        foreach (Player player in world.Players)
        {
            ArmyList list = player.Armies.Holder;
            if (list.IsDisposed)
            {
                continue;
            }

            int count = list.GetCount();
            for (int i = 0; i < count; i++)
            {
                if (list.GetChild(i) is Army army)
                {
                    _ = listed.Add(ArmyKey.Of(army), value: army);
                }
            }
        }

        KeyedReferenceSet<ArmyKey, Army> placed = new();
        foreach ((MapField field, ArmyHexSprite sprite) in world.ArmySprites)
        {
            if (sprite.Army is not Army army)
            {
                continue;
            }

            ArmyKey key = ArmyKey.Of(army);
            _ = placed.Add(key, value: army);
            if (army.Status.Contains(ArmyStatuses.Activated) && army.Player is PlayerId player && player.Index < world.Players.Count && !listed.Contains(key, value: army))
            {
                yield return Violation(world, key: $"unlisted-map:{ArmyKeyPart(army, field: field)}", subject: Describe(army), message: $"is activated on the map and not in the army list of player {player}");
            }
        }

        KeyedReferenceSet<ArmyKey, Army> siteArmies = new();
        foreach ((Structure site, Army army) in world.SiteArmies)
        {
            ArmyKey key = ArmyKey.Of(army);
            _ = siteArmies.Add(key, value: army);
            if (army.Status.Contains(ArmyStatuses.Activated) && army.Player is PlayerId player && player.Index < world.Players.Count && !listed.Contains(key, value: army))
            {
                string role = army is PrisonersArmy ? $"is held as prisoners of {site}" : $"defends {site}";
                yield return Violation(world, key: $"unlisted-site:{ArmyKeyPart(army, site: site)}", subject: Describe(army), message: $"{role} and is not in the army list of player {player}");
            }
        }

        for (int slot = 0; slot < world.Players.Count; slot++)
        {
            Player player = world.Players[slot];
            ArmyList list = player.Armies.Holder;
            if (list.IsDisposed)
            {
                continue;
            }

            int count = list.GetCount();
            for (int i = 0; i < count; i++)
            {
                if (list.GetChild(i) is Army army)
                {
                    ArmyKey key = ArmyKey.Of(army);
                    if (!placed.Contains(key, value: army) && !siteArmies.Contains(key, value: army))
                    {
                        yield return Violation(world, key: $"off-map:{ArmyKeyPart(army, listSlot: slot, listIndex: i)}", subject: Describe(army), message: $"is in the army list of {player} and stands on no field");
                    }
                }
            }
        }
    }
}
