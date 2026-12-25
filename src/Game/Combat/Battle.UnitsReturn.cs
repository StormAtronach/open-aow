// Port addition (issue 685, docs/specs/deviations.md section 260).
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Game.Combat;

// What a battle that failed leaves behind. Each step reads the state and not the failure, so it does nothing after
// a battle that ends well. The steps change the map, so they run for the battle on the map only and never for the
// copies in the window of a battle.
public partial class Battle
{
    // A death that failed halfway leaves a unit that is dead and still in an army, or one without hit points that
    // nobody counts as dead. The death ends here, and the items of a hero are not lost.
    private void FinishDeaths()
    {
        if (GateSwitches.EmulateOriginalBugs)
        {
            return;
        }

        TeardownSequence deaths = new();
        for (int i = CombatData.GetCount() - 1; i >= 0; i--)
        {
            if (CombatData.GetObjects(i) is CombatUnit { CombatOrNull: not null, TroopOrNull: { IsRetired: false, IsDisposed: false } troop } unit)
            {
                deaths.Step("finish a death", step: () => FinishDeath(unit, troop: troop));
            }
        }

        deaths.Finish();
    }

    private void FinishDeath(CombatUnit unit, Troop troop)
    {
        TeardownSequence death = new();
        if (!unit.Status.Contains(CombatObjectStatuses.Destroyed))
        {
            // Decay ends its unit when the battle is over.
            if (unit.HitPoints != 0 && (Status.Contains(CombatStatuses.Executing) || !troop.GetAbilityEnabled(AbilityId.Decay)))
            {
                return;
            }

            death.Step("destroy the unit", step: unit.DestroyObject);
            if (!unit.Status.Contains(CombatObjectStatuses.Destroyed))
            {
                // It came back to life.
                death.Finish();
                return;
            }
        }

        if (troop is Leader && !CombatData.DefeatedLeaders.Contains((byte)unit.CombatPlayer))
        {
            CombatData.DefeatedLeaders.Add((byte)unit.CombatPlayer);
        }

        if (!HasDied(troop))
        {
            death.Step("kill the unit", step: unit.KillUnit);
        }

        if (troop is Hero hero)
        {
            foreach (Item item in ItemsOf(hero))
            {
                death.Step("leave an item", step: () => LeaveItem(item));
            }
        }

        if (troop is { IsDisposed: false, Owner: not null })
        {
            death.Step("leave the army", step: () => troop.SetOwner(null));
        }

        death.Finish();
    }

    // Troop.Killed marks the unit first and takes its player last. A hero is dead when Hero.Killed came to its end, and
    // a leader keeps its player.
    private static bool HasDied(Troop troop)
        => troop.UnitStatus.Contains(UnitStatuses.Killed) && troop.Owner is null && troop switch
        {
            Hero hero => hero.HeroStatus.Contains(HeroStatuses.Died),
            _ => troop.Player is null,
        };

    private static List<Item> ItemsOf(Hero hero)
    {
        List<Item> items = [];
        Collect(hero.Inventory.Items);
        Collect(hero.HeroItems.Items);
        return items;

        void Collect(ItemCollection collection)
        {
            for (int i = collection.Count - 1; i >= 0; i--)
            {
                if (collection.GetItem(i) is { } item)
                {
                    items.Add(item);
                }
            }
        }
    }

    // A unit that already stands in an army on the map keeps its place: the battle failed before it took the unit,
    // or after it gave the unit back.
    private void FinalizeObject(CombatObject combatObject, FinalizeMode mode)
    {
        if (combatObject is CombatUnit { TroopOrNull: { } troop } && IsOnMap(troop))
        {
            combatObject.Dispose();
        }
        else
        {
            combatObject.Finalize(mode);
        }
    }

    private bool IsOnMap(Troop troop)
        => troop is { IsDisposed: false, IsRetired: false, Owner: Army { IsDisposed: false } army }
            && army.FindChildIndex(troop) != -1
            && FindField(army.Location)?.GetArmyHexSprite()?.ArmyOrNull == army;

    private MapField? FindField(MapCoordinate location)
    {
        MapContainer container = GetEngine().StrategicMap.MapContainer;
        return location.X >= 0 && location.Y >= 0 && location.MapLevel >= 0 && location.X < container.Width && location.Y < container.Height && location.MapLevel < container.LevelCount
            ? container.GetField(location.X, location.Y, location.MapLevel)
            : null;
    }

    // Every living unit that the steps before this one left without an army on the map.
    private void ReturnUnits()
    {
        TeardownSequence returning = new();
        for (int i = CombatData.GetCount() - 1; i >= 0; i--)
        {
            if (CombatData.GetObjects(i) is CombatUnit { CombatOrNull: not null, TroopOrNull: { IsRetired: false, IsDisposed: false } troop } unit
                && !unit.Status.Contains(CombatObjectStatuses.Destroyed)
                && !IsOnMap(troop)
                && !WaitsForSite(unit)
                && !EndsWithBattle(troop))
            {
                returning.Step("return a unit", step: () => ReturnUnit(unit, troop: troop));
            }
        }

        returning.Finish();
    }

    // Animate Dead and Recall Spirit raise a unit for one battle, and Decay ends its unit after it
    // (CombatUnit.Finalize). A unit that fails when it is asked goes back: a living unit counts more.
    private static bool EndsWithBattle(Troop troop)
    {
        try
        {
            return troop.GetAbilityEnabled(AbilityId.CombatResurrected) || troop.GetAbilityEnabled(AbilityId.Decay);
        }
        catch (Exception error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            return false;
        }
    }

    private CombatParty? FindParty(CombatUnit unit) => (unit.Position & 0xF) <= 7 ? CombatData.Parties.GetParty((byte)(unit.Position >>> 4)) : null;

    // The defenders of an exploration site have no hex. The site takes them back when the battle is over.
    private bool WaitsForSite(CombatUnit unit) => FindParty(unit) is { Location.X: -1 } party && (sbyte)party.PlayerIndex == unit.CombatPlayer;

    private void ReturnUnit(CombatUnit unit, Troop troop)
    {
        PlayerId? player = unit.GetPlayer();
        if (player is not null && GetEngine().StrategicMap.Players.GetPlayers(player).GameOverStatus == GameOverStatus.Lost)
        {
            player = PlayerId.Independent;
        }

        CombatParty? party = FindParty(unit);
        bool isAtHome = party is not null && party.Location.X != -1 && (sbyte)party.PlayerIndex == unit.CombatPlayer;
        TeardownSequence returning = new();
        MapField field = FindPlace(isAtHome ? party!.Location : CombatData.Location, player: player, troop: troop, isAtHome: isAtHome)
            ?? throw new InvalidOperationException($"No hex near the battle takes {troop}.");
        if (field.GetArmyHexSprite() is { } standing)
        {
            returning.Step("take the unit back", step: () => standing.Army.TakeBack(troop));
        }
        else
        {
            ArmyHexSprite placed = new(null) { Holder = CreationHolder() };
            returning.Step("give the army its player", step: () => placed.Army.SetPlayer(player));
            returning.Step("take the unit into a new army", step: () => placed.Army.TakeBack(troop));
            returning.Step("place the new army", step: () => _ = placed.PlacePrivate(GetEngine().StrategicMap.MapContainer, field.HexX, field.HexY, hexLevel: field.HexLevel));
        }

        if (IsOnMap(troop))
        {
            returning.Step("release the unit", step: unit.Dispose);
        }

        returning.Finish();
    }

    // The hex of the nearest army of the player with room, or the nearest free hex. The hex that the unit came
    // from is not asked for its ground. A hex never gets a second army (deviations.md section 220).
    private MapField? FindPlace(MapCoordinate location, PlayerId? player, Troop troop, bool isAtHome)
    {
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, location.X, location.Y, radius: 0);
        MapContainer container = GetEngine().StrategicMap.MapContainer;
        int scanRadius = Math.Max(container.Width, container.Height);
        while (walk.Radius <= scanRadius)
        {
            if (FindField(new MapCoordinate(walk.X, walk.Y, location.MapLevel)) is { } field)
            {
                if (field.GetArmyHexSprite() is { } armyHexSprite)
                {
                    if (armyHexSprite.Army.Player == player && armyHexSprite.Army.Units.Count < 8)
                    {
                        return field;
                    }
                }
                else if ((walk.Radius == 0 && isAtHome) || ((field.GetPlayer() is not { } fieldPlayer || fieldPlayer == player) && IsGroundFor(troop, field)))
                {
                    return field;
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        return null;
    }

    // A unit that fails when it is asked for its ground stands on any ground inside the map.
    private static bool IsGroundFor(Troop troop, MapField field)
    {
        if (!field.TryGetTerrain(out TerrainType terrain) || terrain == TerrainType.Border)
        {
            return false;
        }

        try
        {
            return troop.ValidTerrain(terrainType: field.TerrainNumber, overlayType: field.OverlayType.ToOriginal());
        }
        catch (Exception error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            return true;
        }
    }

    private void RemoveEmptyArmies()
    {
        TeardownSequence removal = new();
        foreach (MapCoordinate location in CombatData.Parties.OfType<CombatParty>().Select(static party => party.Location).Append(CombatData.Location))
        {
            removal.Step("remove an empty army", step: () =>
            {
                MapField? field = FindField(location);
                // The list can name a sprite more than once. A disposed one has no army.
                foreach (ArmyHexSprite armyHexSprite in field?.HexSpriteList.OfType<ArmyHexSprite>().ToList() ?? [])
                {
                    if (armyHexSprite.ArmyOrNull is { Units.Count: 0 } && armyHexSprite.Owner == field)
                    {
                        armyHexSprite.Dispose();
                    }
                }
            });
        }

        removal.Finish();
    }
}
