using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Host;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Xunit.Abstractions;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 681. Three rules of a battle with an ally or in an e-mail game (deviations.md sections 222 to 224).
/// The battles run on the installed data.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class BattleRules681Tests(ITestOutputHelper output)
{
    [InstalledManifestFact(playedSave: true)]
    public void TheStayOfAnAlliedShooterEndsAfterThreeRoundsWithoutDamage()
    {
        Unit? defender = null;
        Unit? shooter = null;
        int lastRound = 0;
        int shooterLeft = 0;
        using SiegeBattleTests.Siege siege = new()
        {
            BeforeFrame = map =>
            {
                // The defender heals as fast as the shooter hits.
                for (int i = 0; i < map.Combat.CombatData.GetCount(); i++)
                {
                    if (map.Combat.CombatData.GetObjects(i) is TacticalBattleUnit unit)
                    {
                        if (unit.Troop == defender)
                        {
                            unit.SetHitPoints(defender.GetHits());
                        }
                        else if (unit.Troop == shooter && shooterLeft == 0 && unit.Status.Contains(CombatObjectStatuses.Fled))
                        {
                            shooterLeft = map.Combat.CombatData.Round;
                        }
                    }
                }

                if (map.Combat.CombatData.Round != lastRound)
                {
                    lastRound = map.Combat.CombatData.Round;
                    output.WriteLine($"battle round {lastRound}, counter of the map {map.Round}, player {map.CurrentCombatPlayer}");
                }

                if (lastRound == 20)
                {
                    map.EndCombat();
                }
            },
        };
        defender = siege.NewUnit(static unit => IsMeleeOnly(unit), preference: static (first, second) => second.GetDefense() - first.GetDefense());
        shooter = siege.NewUnit(static unit => unit.GetName().EndsWith("Archer", comparisonType: StringComparison.Ordinal), preference: static (first, second) => first.GetHits() - second.GetHits());
        Unit melee = siege.NewUnit(static unit => IsMeleeOnly(unit), preference: static (first, second) => first.GetHits() - second.GetHits());
        SiegeBattleTests.SiegeOutcome outcome = siege.Attack([melee], defender, melee: melee, shooter: null, afterPlacing: () => PlaceAlly(siege.Map, troop: shooter, ally: PlayerId.Player1, enemy: PlayerId.Player2));
        output.WriteLine($"defender {defender.GetName()}, shooter {shooter.GetName()}, melee {melee.GetName()}: shooter left in round {shooterLeft}, {outcome}");
        Assert.True(outcome.HasMeleeFled);
        // Three rounds to walk into range, and the third round without damage ends the stay.
        Assert.Equal(6, shooterLeft);
    }

    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAllyOfTheDefenderThatEndsAMoveOnAFleeHexStays(bool emulatesOriginalBugs)
    {
        Unit? ally = null;
        bool? hasFled = null;
        bool isMoved = false;
        using SiegeBattleTests.Siege siege = new()
        {
            BeforeFrame = map =>
            {
                if (isMoved)
                {
                    map.EndCombat();
                    return;
                }

                isMoved = true;
                TacticalBattleUnit unit = Enumerable.Range(0, count: map.Combat.CombatData.GetCount()).Select(map.Combat.CombatData.GetObjects).OfType<TacticalBattleUnit>().Single(unit => unit.Troop == ally);
                output.WriteLine($"ally side {unit.Side}, player {unit.CombatPlayer}, defender {map.Combat.CombatData.DefenderPlayer}, flee hexes {map.FleeLocations.Count}");
                foreach (FleeLocation location in map.FleeLocations)
                {
                    for (int direction = 1; direction <= 6; direction++)
                    {
                        int x = 0;
                        int y = 0;
                        HexGeometry.CenterHexNumberToHex(location.HexX, location.HexY, hexNumber: direction, ref x, ref y);
                        if (x < 1 || y < 1 || x >= map.MapContainer.Width - 1 || y >= map.MapContainer.Height - 1)
                        {
                            continue;
                        }

                        MapField field = map.MapContainer.GetField(x, y, 0);
                        if (field.FindChild(FleeLocation.ClassId) is null && field.FindChild(TacticalBattleUnitHexSprite.ClassId) is null)
                        {
                            _ = unit.UnitHexSprite.MoveTo(field, moveCost: 0);
                            unit.MovePoints = 40;
                            MovePath path = [];
                            _ = path.AddMapCoordinate(location.HexX, location.HexY, mapLevel: 0);
                            _ = path.AddMapCoordinate(x, y, mapLevel: 0);
                            CombatMoveTokenEvent move = TacticalBattleUnit.CreateCombatMoveTokenEvent(unit, path)!;
                            Assert.True(move.Validate());
                            move.InitializeMove();
                            // The original refuses this siege, so only the move runs under emulation.
                            using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
                            MoveStatus status = move.ExecuteDefaultMove();
                            output.WriteLine($"from {x},{y} to {location.HexX},{location.HexY}: {status}, status {unit.Status}, sprite {unit.UnitHexSpriteOrNull is not null}");
                            Assert.Equal(CombatSideIndex.Defender, unit.Side);
                            hasFled = unit.Status.Contains(CombatObjectStatuses.Fled);
                            Assert.Equal(hasFled, actual: unit.UnitHexSpriteOrNull is null);
                            return;
                        }
                    }
                }
            },
        };
        Unit defender = siege.NewUnit(static unit => IsMeleeOnly(unit), preference: static (first, second) => second.GetDefense() - first.GetDefense());
        ally = siege.NewUnit(static unit => IsMeleeOnly(unit), preference: static (first, second) => second.GetDefense() - first.GetDefense());
        Unit melee = siege.NewUnit(static unit => IsMeleeOnly(unit), preference: static (first, second) => first.GetHits() - second.GetHits());
        SiegeBattleTests.SiegeOutcome outcome = siege.Attack([melee], defender, melee: melee, shooter: null, afterPlacing: () => PlaceAlly(siege.Map, troop: ally, ally: PlayerId.Player2, enemy: PlayerId.Player1));
        output.WriteLine($"{outcome}");
        Assert.Equal(emulatesOriginalBugs, actual: hasFled);
    }

    // The flee hexes light up for a unit that can leave there.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void FleeHexesLightUpForTheAttackerOnly(bool emulatesOriginalBugs)
    {
        Unit? ally = null;
        List<string> results = [];
        using SiegeBattleTests.Siege siege = new()
        {
            BeforeFrame = map =>
            {
                if (results.Count == 0)
                {
                    sbyte seated = map.SeatedCombatPlayer;
                    FleeLocation location = map.FleeLocations[0];
                    foreach (TacticalBattleUnit unit in Enumerable.Range(0, count: map.Combat.CombatData.GetCount()).Select(map.Combat.CombatData.GetObjects).OfType<TacticalBattleUnit>().Where(static unit => unit.UnitHexSpriteOrNull is not null).ToList())
                    {
                        // Its player sits at the screen and selects it.
                        map.SetSeatedCombatPlayer(unit.CombatPlayer);
                        map.UnitSelection.Select(unit.UnitHexSprite);
                        Assert.Same(unit.UnitHexSprite, map.UnitSelection.TacticalBattleUnitHexSprite);
                        using (EmulatedOriginalBugs emulation = new(emulatesOriginalBugs))
                        {
                            location.NewFrame(map, EventArgs.Empty);
                        }

                        bool isHighlighted = (bool)MemberNames.Field(typeof(FleeLocation), name: "_highlighted")!.GetValue(location)!;
                        results.Add($"{(unit.Troop == ally ? "ally of the defender" : unit.Side)} {isHighlighted}");
                        map.UnitSelection.Unselect();
                    }

                    map.SetSeatedCombatPlayer(seated);
                }

                map.EndCombat();
            },
        };
        Unit defender = siege.NewUnit(static unit => IsMeleeOnly(unit), preference: static (first, second) => second.GetDefense() - first.GetDefense());
        ally = siege.NewUnit(static unit => IsMeleeOnly(unit), preference: static (first, second) => second.GetDefense() - first.GetDefense());
        Unit melee = siege.NewUnit(static unit => IsMeleeOnly(unit), preference: static (first, second) => first.GetHits() - second.GetHits());
        _ = siege.Attack([melee], defender, melee: melee, shooter: null, afterPlacing: () => PlaceAlly(siege.Map, troop: ally, ally: PlayerId.Player2, enemy: PlayerId.Player1));
        output.WriteLine(string.Join(", ", values: results));
        Assert.Equal(new[] { "Attacker True", "Defender False", $"ally of the defender {emulatesOriginalBugs}" }.Order(StringComparer.Ordinal), results.Distinct().Order(StringComparer.Ordinal));
    }

    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void ACaptureWithoutDefendersOpensNoBattleWindowForTheOwner(bool emulatesOriginalBugs)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using SiegeBattleTests.Siege siege = new();
        HeadlessHooks.Tactical = false;
        StrategicMap map = siege.Map;
        (City city, MapCoordinate from) = siege.FindQuietCity();
        foreach (PlayerId player in new[] { PlayerId.Player1, PlayerId.Player2 })
        {
            map.Players.GetPlayers(player).Status = PlayerStatus.Playing;
            map.Players.GetPlayers(player).PlayerType = PlayerType.Human;
        }

        map.Players.SetDiplomaticRelation(PlayerId.Player1, otherPlayer: PlayerId.Player2, relation: DiplomaticRelation.War);
        city.SetPlayer(PlayerId.Player2);
        ArmyHexSprite attacker = new(null) { Holder = map.GetEngine() };
        attacker.Army.SetPlayer(PlayerId.Player1);
        Unit unit = OneArmyPerHex682Tests.NewUnit(map, name: "Human Swordsman");
        Assert.True(attacker.Army.AddUnit(unit));
        unit.SetMovePoints(unit.Moves);
        Assert.True(map.PlaceHex(attacker, from.X, from.Y, L: from.MapLevel));
        MovePath path = [];
        _ = path.AddMapCoordinate(city.MapCoordinate.X, city.MapCoordinate.Y, mapLevel: city.MapCoordinate.MapLevel);
        _ = path.AddMapCoordinate(from.X, from.Y, mapLevel: from.MapLevel);
        ArmyCombatMoveTokenEvent move = ArmyHexSprite.CreateArmyCombatMoveTokenEvent(attacker, selection: 1, path: path, mode: ArmyMoveModes.None)!;
        MemberNames.Field(typeof(ArmyCombatMoveTokenEvent), name: "_combatType")!.SetValue(move, value: CombatType.Fast);
        map.SynchronizeBegin();
        move.ExecuteCombat();
        for (int i = 0; i < 500 && !map.TokenManager.PlayerReady(PlayerId.Player1); i++)
        {
            map.TokenManager.Process();
        }

        map.SynchronizeEnd();
        EventLogbook book = map.Players.GetPlayers(PlayerId.Player2).EventLogbook;
        CombatEventLog log = Enumerable.Range(0, count: book.GetCount()).Select(index => book[index]).OfType<CombatEventLog>().Last();
        Assert.Equal(PlayerId.Player1, city.Player);
        Assert.Equal((int)CombatResult.NoDefenders, log.Logbook.FinalData.CombatResult);
        map.SeatedPlayer = PlayerId.Player2;
        foreach (bool asks in new[] { false, true })
        {
            foreach (PlayerConnectionType connection in Enum.GetValues<PlayerConnectionType>())
            {
                map.RequestCombatType = asks;
                map.ConnectionType = connection;
                bool opensWindow = log.Execute(immediate: false, trigger: ExecuteTrigger.NewTurn, done: null);
                output.WriteLine($"ask {asks}, {connection}: window {opensWindow}");
                Assert.Equal(emulatesOriginalBugs && asks && connection == PlayerConnectionType.Email, actual: opensWindow);
            }
        }
    }

    private static bool IsMeleeOnly(Unit unit) => SiegeBattleTests.IsMeleeOnly(unit);

    // An army of a third player beside the attacked city, on the side of its ally.
    private static void PlaceAlly(StrategicMap map, Unit troop, PlayerId ally, PlayerId enemy)
    {
        PlayerId third = PlayerId.Player3;
        map.Players.GetPlayers(third).Status = PlayerStatus.Playing;
        map.Players.SetDiplomaticRelation(third, otherPlayer: ally, relation: DiplomaticRelation.Alliance);
        map.Players.SetDiplomaticRelation(third, otherPlayer: enemy, relation: DiplomaticRelation.War);
        City city = map.Players.GetPlayers(PlayerId.Player2).Structures.OfType<City>().Single(city => city.Owner?.GetArmyHexSprite() is { } army && army.Army.Units.Count == 1 && city.WallType == (int)WallType.Wood && HasNeighbour(city));
        ArmyHexSprite sprite = new(null) { Holder = map.GetEngine() };
        sprite.Army.SetPlayer(third);
        Assert.True(sprite.Army.AddUnit(troop));
        troop.SetMovePoints(troop.Moves);
        for (int direction = 1; direction <= 6; direction++)
        {
            int x = 0;
            int y = 0;
            HexGeometry.CenterHexNumberToHex(city.MapCoordinate.X, city.MapCoordinate.Y, hexNumber: direction, ref x, ref y);
            if (map.PlaceHex(sprite, x, y, L: city.MapCoordinate.MapLevel))
            {
                return;
            }
        }

        throw new InvalidOperationException("No hex beside the city takes the ally.");

        bool HasNeighbour(City city)
        {
            for (int direction = 1; direction <= 6; direction++)
            {
                int x = 0;
                int y = 0;
                HexGeometry.CenterHexNumberToHex(city.MapCoordinate.X, city.MapCoordinate.Y, hexNumber: direction, ref x, ref y);
                if (map.MapContainer.GetField(x, y, city.MapCoordinate.MapLevel).GetArmyHexSprite() is not null)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
