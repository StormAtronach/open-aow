using System.Globalization;
using System.Runtime.ExceptionServices;
using Aow.Game.Combat;
using Aow.Game.Combat.Actions;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Host;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Game.World.Terrain;
using Xunit.Abstractions;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 683. The dice of a battle over the network, the length of a web, and possession (deviations.md
/// sections 230 to 234). Each test runs its rules in one tactical battle on the installed data.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class BattleRules683Tests(ITestOutputHelper output)
{
    private const string SpellHero = "a hero who casts spells";
    private const int TurnLimit = 10;

    // What one machine has on its own when the same event starts: the seed of its pictures and of its global
    // generator, and the pictures of the last event. On a noisy one the global generator changes in each frame.
    private sealed record Machine(string Name, int Seed = 1, int LeftoverFrames = 0, int GapFrames = 0, bool IsNoisy = false);

    // What an attack leaves on a unit.
    private static readonly AbilityId[] s_states =
    [
        AbilityId.Burning, AbilityId.Frozen, AbilityId.Stunned, AbilityId.Webbed, AbilityId.Entangled, AbilityId.Decay, AbilityId.Poisoned, AbilityId.Cursed,
        AbilityId.Vertigo, AbilityId.Slow, AbilityId.Panicked, AbilityId.Charmed, AbilityId.Seduced, AbilityId.Dominated, AbilityId.TurnedUndead, AbilityId.HighPrayerBlessing,
    ];

    private static readonly Machine s_quiet = new("quiet");
    private static readonly Machine[] s_machines = [s_quiet, new("again"), new("leftover", Seed: 5, LeftoverFrames: 400), new("noisy", Seed: 77, IsNoisy: true)];

    // Two events on a machine that starts the second at once, and on one that starts it when the pictures of
    // the first are gone.
    private static readonly Machine[] s_gaps = [new("at once"), new("later", Seed: 5, GapFrames: 100)];

    // The same after more pauses, and on machines whose pictures draw.
    private static readonly Machine[] s_pauses =
    [
        new("at once"), new("1", Seed: 2, GapFrames: 1), new("2", Seed: 3, GapFrames: 2), new("3", Seed: 4, GapFrames: 3), new("5", Seed: 5, GapFrames: 5), new("8", Seed: 6, GapFrames: 8),
        new("13", Seed: 7, GapFrames: 13), new("100", Seed: 8, GapFrames: 100), new("noisy at once", Seed: 77, IsNoisy: true), new("noisy 5", Seed: 77, GapFrames: 5, IsNoisy: true),
    ];

    // Every ranged ability and every spell of a battle, cast from one state at a target in reach: on four
    // machines, and after a strike of another unit with ten pauses. Each start takes the attacks in another order.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false, 12_345, 0)]
    [InlineData(false, 1, 11)]
    [InlineData(true, 12_345, 0)]
    public void ARangedAttackDrawsTheSameOnEveryMachine(bool emulatesOriginalBugs, int start, int first)
    {
        List<string> different = [];
        InBattle(attackers: [SpellHero, "Red Dragon"], defenders: ["Titan", "Undead Bone Horror", "Elephant"], body: map =>
        {
            GamePack pack = map.GetEngine().GamePack;
            TacticalBattleUnit caster = Units(map).Single(static unit => unit.Troop is Hero);
            TacticalBattleUnit striker = Find(map, name: "Red Dragon");
            TacticalBattleUnit target = Find(map, name: "Titan");
            MapField center = Arena(map);
            MapField targetField = Neighbour(map, field: center, direction: 1);
            PlaceAt(caster, field: center);
            PlaceAt(target, field: targetField);
            PlaceAt(Find(map, name: "Undead Bone Horror"), field: Neighbour(map, field: targetField, direction: 1));
            PlaceAt(Find(map, name: "Elephant"), field: Neighbour(map, field: targetField, direction: 2));
            PlaceAt(striker, field: Neighbour(map, field: targetField, direction: 6));
            List<(string Name, AbilityId Ability, int Spell)> attacks = [];
            for (int i = 0; i < TacticalTables.AbilityTypes.Length; i++)
            {
                if (TacticalTables.AbilityTypes[i] is not BattleEffectType.None and not BattleEffectType.Touch && pack.AbilityControl.FindAbility(AbilityId.FromInt32(i)) is RangedAttackAbility ability)
                {
                    attacks.Add(($"ability {i} {ability.AbilityName} ({TacticalTables.AbilityTypes[i]})", AbilityId.FromInt32(i), 0));
                }
            }

            for (int i = 0; i < TacticalTables.SpellTypes.Length; i++)
            {
                // The picture of Sacred Wrath never ends, and the game takes the spell out of its lists.
                if (TacticalTables.SpellTypes[i] is not BattleEffectType.None and not BattleEffectType.SacredWrath && SpellId.FromRawOrNull(i) is { } spell)
                {
                    attacks.Add(($"spell {i} {pack.SpellControl[spell].SpellName} ({TacticalTables.SpellTypes[i]})", AbilityId.SpellCasting, i));
                }
            }

            foreach ((_, AbilityId ability, _) in attacks)
            {
                caster.SetAbilityEnabled(ability, enabled: true);
            }

            using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
            Placement placement = new(map);
            int unitCount = Units(map).Count(static unit => unit.GetEnabled());
            for (int i = 0; i < attacks.Count; i++)
            {
                (string name, AbilityId ability, int spell) = attacks[(first + i) % attacks.Count];
                Compare(placement, name: name, different: different, start: start, events: [() => Ranged(caster, target: target, ability: ability, spell: spell)]);
                Compare(placement, name: $"after a strike, {name}", different: different, machines: s_pauses, start: start, events:
                [
                    () => Strike(striker, target: target),
                    () => Ranged(caster, target: target, ability: ability, spell: spell),
                ]);
                Assert.True(unitCount == Units(map).Count(static unit => unit.GetEnabled()), userMessage: $"{name} took a unit out of the battle.");
            }
        });
        Report(different, isExpected: emulatesOriginalBugs);
    }

    // The strikes and touches, with the same four machines.
    [InstalledManifestFact(playedSave: true)]
    public void AStrikeOrATouchDrawsTheSameOnEveryMachine()
    {
        List<string> different = [];
        InBattle(attackers: ["Salamander", "Titan"], defenders: ["Red Dragon", "Undead Bone Horror"], body: map =>
        {
            TacticalBattleUnit source = Find(map, name: "Titan");
            TacticalBattleUnit striker = Find(map, name: "Salamander");
            TacticalBattleUnit target = Find(map, name: "Undead Bone Horror");
            MapField center = Arena(map);
            PlaceAt(source, field: center);
            PlaceAt(target, field: Neighbour(map, field: center, direction: 1));
            PlaceAt(striker, field: Neighbour(map, field: target.UnitHexSprite.Owner, direction: 2));
            PlaceAt(Find(map, name: "Red Dragon"), field: Neighbour(map, field: center, direction: 4));
            Placement placement = new(map);
            Compare(placement, name: "strike", different: different, events: [() => Strike(striker, target: target)]);
            foreach (AbilityId ability in new[] { AbilityId.Web, AbilityId.Dominate, AbilityId.Seduce, AbilityId.Charm, AbilityId.TurnUndead, AbilityId.Entangle, AbilityId.Healing, AbilityId.DispelMagic, AbilityId.RoundAttack })
            {
                source.SetAbilityEnabled(ability, enabled: true);
                Compare(placement, name: $"ability {ability.Value} {map.GetEngine().GamePack.AbilityControl[ability].AbilityName}", different: different, events: [() => Touch(source, target: target, ability: ability)]);
            }
        });
        Report(different, isExpected: false);
    }

    // A strike with fire, and a blow in return with an enchanted weapon, leave their effects behind. One player
    // casts at once, another one later.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void ASpellDrawsTheSameHoweverSoonItFollowsAStrike(bool emulatesOriginalBugs)
    {
        List<string> different = [];
        InBattle(attackers: [SpellHero, "Salamander"], defenders: ["Red Dragon"], body: map =>
        {
            TacticalBattleUnit caster = Units(map).Single(static unit => unit.Troop is Hero);
            TacticalBattleUnit striker = Find(map, name: "Salamander");
            TacticalBattleUnit target = Find(map, name: "Red Dragon");
            MapField center = Arena(map);
            PlaceAt(striker, field: center);
            PlaceAt(target, field: Neighbour(map, field: center, direction: 1));
            using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
            _ = Run(map, machine: s_quiet, events: [() => Ranged(caster, target: target, ability: AbilityId.SpellCasting, spell: SpellId.EnchantWeapon.Value)], start: 12_345);
            Assert.True(target.GetAbilityEnabled(AbilityId.EnchantedWeapon));
            Placement placement = new(map);
            foreach (int start in new[] { 12_345, 1, 683, 99_991 })
            {
                foreach (SpellId spell in new[] { SpellId.Haste, SpellId.Entangle, SpellId.DeathRay, SpellId.IceShards })
                {
                    Compare(placement, name: $"{start} spell {spell.Value} {map.GetEngine().GamePack.SpellControl[spell].SpellName}", different: different, machines: s_gaps, start: start, events:
                    [
                        () => Strike(striker, target: target),
                        () => Ranged(caster, target: target, ability: AbilityId.SpellCasting, spell: spell.Value),
                    ]);
                }
            }
        });
        Report(different, isExpected: emulatesOriginalBugs);
    }

    // The event of a thrown attack ends while the struck unit still plays the hit. The next unit walks past it.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void AFreeStrikeFallsHoweverSoonTheMoveFollowsAnAttack(bool emulatesOriginalBugs)
    {
        List<string> different = [];
        InBattle(attackers: ["Titan", "Elephant"], defenders: ["Undead Bone Horror"], body: map =>
        {
            TacticalBattleUnit source = Find(map, name: "Titan");
            TacticalBattleUnit walker = Find(map, name: "Elephant");
            TacticalBattleUnit target = Find(map, name: "Undead Bone Horror");
            using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
            MapField center = Arena(map);
            AbilityId[] abilities = [AbilityId.CallFlames, AbilityId.HurlBoulder, AbilityId.FireCannon, AbilityId.FireBreath, AbilityId.RoundAttack];
            foreach (AbilityId ability in abilities)
            {
                source.SetAbilityEnabled(ability, enabled: true);
            }

            for (int i = 0; i < 40; i++)
            {
                int direction = (i % 6) + 1;
                MapField targetField = Neighbour(map, field: center, direction: direction);
                PlaceAt(source, field: center);
                PlaceAt(target, field: targetField);
                PlaceAt(walker, field: Neighbour(map, field: targetField, direction: (direction % 6) + 1));
                MapField next = Neighbour(map, field: targetField, direction: direction);
                Placement placement = new(map);
                AbilityId ability = abilities[i % abilities.Length];
                Compare(placement, name: $"{map.GetEngine().GamePack.AbilityControl[ability].AbilityName} {i}", different: different, machines: s_gaps, start: 12_345 + (i * 7_919), events:
                [
                    () => ability == AbilityId.RoundAttack ? Touch(source, target: target, ability: ability) : Ranged(source, target: target, ability: ability, spell: 0),
                    () => Walk(walker, to: next),
                ]);
            }
        });
        Report(different, isExpected: emulatesOriginalBugs);
    }

    // The turns that a unit loses in a web or in vines, by the side that holds it.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false, false, 3)]
    [InlineData(true, false, 3)]
    [InlineData(false, true, 3)]
    [InlineData(true, true, 2)]
    public void AWebOfTheDefenderHoldsAsLongAsOneOfTheAttacker(bool emulatesOriginalBugs, bool isWebOfTheDefender, int turnsLost)
    {
        InBattle(attackers: ["Black Spider"], defenders: ["Undead Bone Horror"], body: map =>
        {
            using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
            TacticalBattleUnit attacker = Find(map, name: "Black Spider");
            TacticalBattleUnit defender = Find(map, name: "Undead Bone Horror");
            (TacticalBattleUnit source, TacticalBattleUnit target) = isWebOfTheDefender ? (defender, attacker) : (attacker, defender);
            foreach (bool isWeb in new[] { false, true })
            {
                EndTurnUntil(map, player: source.CombatPlayer);
                Hold(map, source: source, target: target, isWeb: isWeb);
                int count = LostTurns(map, unit: target);
                output.WriteLine($"web {isWeb}: {count} turns lost");
                Assert.Equal(isWeb ? turnsLost : 3, actual: count);
            }
        });
    }

    // The units of the player who holds a unit are gone, and an ally of that player fights on.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public void AHoldEndsWhenItsPlayerHasNoUnitLeft(bool emulatesOriginalBugs, bool isWeb)
    {
        InBattle(attackers: ["Titan"], defenders: ["Undead Bone Horror"], ally: "Elephant", body: map =>
        {
            using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
            TacticalBattleUnit target = Find(map, name: "Titan");
            TacticalBattleUnit source = Find(map, name: "Undead Bone Horror");
            TacticalBattleUnit ally = Find(map, name: "Elephant");
            Assert.Equal(source.Side, actual: ally.Side);
            Assert.NotEqual(source.CombatPlayer, actual: ally.CombatPlayer);
            EndTurnUntil(map, player: source.CombatPlayer);
            Hold(map, source: source, target: target, isWeb: isWeb);
            Kill(source);
            Assert.False(source.GetEnabled());
            int count = LostTurns(map, unit: target);
            output.WriteLine($"{count} turns lost");
            Assert.Equal(emulatesOriginalBugs ? TurnLimit : 3, actual: count);
        });
    }

    // A fire on the wall burns at each turn of the player who lit it, spreads and goes out. The units of that
    // player are gone, and an ally fights on. Each machine has the same fires and the same seed after each turn.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void AFireBurnsOnWhenItsPlayerHasNoUnitLeft(bool emulatesOriginalBugs, bool isPlayerGone)
    {
        List<string> results = [];
        foreach (Machine machine in s_machines)
        {
            List<string> turns = [];
            InBattle(attackers: ["Titan"], defenders: ["Undead Bone Horror"], ally: "Elephant", body: map =>
            {
                using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
                TacticalBattleUnit source = Find(map, name: "Undead Bone Horror");
                EndTurnUntil(map, player: source.CombatPlayer);
                MapField field = map.Walls[map.Walls.Count / 2].Owner;
                CombatFire fire = new(null) { Holder = map.GetEngine() };
                Assert.True(map.PlaceHex(fire, field.HexX, field.HexY, L: 0));
                if (isPlayerGone)
                {
                    Kill(source);
                }

                Clear(map);
                EngineFixture.Engine.Random.Seed = machine.Seed;
                AddLeftover(map, machine: machine);
                turns.Add(Fires());
                for (int i = 0; i < TurnLimit; i++)
                {
                    EndTurn(map);
                    turns.Add($"{map.CurrentCombatPlayer}: {Fires()}, wall {map.Walls.Sum(static wall => wall.HitPoints)}, seed {map.GetEngine().StrategicMap.DefendersSeed:X8}");
                    map.NewFrame();
                    if (machine.IsNoisy)
                    {
                        EngineFixture.Engine.Random.Seed = i * 7_919;
                    }
                }

                string Fires()
                {
                    List<string> places = [];
                    for (int x = 0; x < map.MapContainer.Width; x++)
                    {
                        for (int y = 0; y < map.MapContainer.Height; y++)
                        {
                            if (map.MapContainer.GetField(x, y, 0).FindOwnedChild<CombatFire>(CombatFire.ClassId) is not null)
                            {
                                places.Add($"({x},{y})");
                            }
                        }
                    }

                    return $"fires {string.Join(" ", values: places)}";
                }
            });
            results.Add(string.Join(Environment.NewLine, values: turns));
            bool isStill = turns.Skip(1).All(turn => turn.Contains($"{turns[0]},", comparisonType: StringComparison.Ordinal));
            Assert.Equal(emulatesOriginalBugs && isPlayerGone, actual: isStill);
        }

        output.WriteLine(results[0]);
        _ = Assert.Single(results.Distinct());
    }

    // The last units of a battle burn, and the fire kills them in the turn of a player who is gone. That turn
    // comes once.
    [InstalledManifestFact(playedSave: true)]
    public void NobodyGetsATurnWhenTheLastUnitDiesInAPassedTurn()
    {
        InBattle(attackers: ["Titan"], defenders: ["Undead Bone Horror"], ally: "Elephant", body: map =>
        {
            using EmulatedOriginalBugs emulation = new(false);
            TacticalBattleUnit source = Find(map, name: "Titan");
            TacticalBattleUnit last = Find(map, name: "Elephant");
            EndTurnUntil(map, player: last.CombatPlayer);
            Kill(Find(map, name: "Undead Bone Horror"));
            Kill(source);
            Assert.Equal(0, actual: source.CombatPlayer);
            _ = map.GetEngine().GamePack.AbilityControl[AbilityId.Decay].Expand(last.Troop);
            last.SetHitPoints(1);
            List<int> turns = [];
            map.TurnChanged += (_, e) => turns.Add(e.PlayerIndex);
            int before = TurnActions();
            EndTurn(map);
            output.WriteLine($"alive {last.GetEnabled()}, turns {string.Join(",", values: turns)}, {TurnActions() - before} turn actions");
            Assert.False(last.GetEnabled());
            Assert.Empty(turns);
            Assert.Equal(1, actual: TurnActions() - before);

            int TurnActions() => map.Combat.Logbook.Actions.OfType<NewCombatTurnCombatAction>().Count();
        });
    }

    // Mind Decay takes a unit that has a will of its own. A possessed body has none.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void MindDecayDoesNotTakeAPossessedBody(bool emulatesOriginalBugs)
    {
        InBattle(attackers: ["Incarnate"], defenders: ["Elephant", "Titan", "Undead Bone Horror"], body: map =>
        {
            using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
            TacticalBattleUnit spirit = Find(map, name: "Incarnate");
            TacticalBattleUnit body = Find(map, name: "Elephant");
            TacticalBattleUnit caster = Find(map, name: "Titan");
            int player = spirit.CombatPlayer;
            Assert.NotEmpty(Successes(body));
            Assert.NotEmpty(Successes(spirit));
            Assert.Empty(Successes(Find(map, name: "Undead Bone Horror")));
            Possess(map, source: spirit, target: body);
            Assert.Equal("Elephant", actual: spirit.Troop.GetName());
            List<MindDecayCombatAction> successes = Successes(spirit);
            output.WriteLine($"{successes.Count} of 200 casts take the body");
            Assert.Equal(emulatesOriginalBugs, actual: successes.Count != 0);
            if (emulatesOriginalBugs)
            {
                // The spirit leaves the dead body on the side of the caster and stays there.
                map.Combat.ExecuteCombatAction(successes[0]);
                Assert.Equal(caster.CombatPlayer, actual: spirit.CombatPlayer);
                Kill(spirit);
                Assert.Equal("Incarnate", actual: spirit.Troop.GetName());
                Assert.Equal(caster.CombatPlayer, actual: spirit.CombatPlayer);
                Assert.NotEqual(player, actual: spirit.CombatPlayer);
            }

            List<MindDecayCombatAction> Successes(TacticalBattleUnit target)
            {
                List<MindDecayCombatAction> actions = [];
                for (int i = 0; i < 200; i++)
                {
                    EngineFixture.Engine.Random.Seed = i * 7_919;
                    actions.Add((MindDecayCombatAction)map.GetEngine().GamePack.SpellControl[SpellId.MindDecay].CreateCombatAction(caster, target: target, chargeMana: false)!);
                }

                return actions.FindAll(static action => action.Succeeded);
            }
        });
    }

    // A unit that a possessed body took is free again when that body dies, or when the spirit leaves it for
    // another body.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AUnitTakenByAPossessedBodyReturnsWithTheBody(bool emulatesOriginalBugs, bool isLeftForAnother)
    {
        List<string> kept = [];
        InBattle(attackers: ["Incarnate"], defenders: ["Nymph", "Yaka Avatar", "Satyr", "Human Swordsman", "Elephant"], body: map =>
        {
            using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
            if (emulatesOriginalBugs)
            {
                // Behind a wall the original fails before it comes this far (ASideChangesBehindAWallAfterAPossession).
                map.Combat.CombatData.WallType = 0;
            }

            TacticalBattleUnit spirit = Find(map, name: "Incarnate");
            TacticalBattleUnit taken = Find(map, name: "Human Swordsman");
            byte player = (byte)taken.CombatPlayer;
            (string Name, AbilityId Ability)[] bodies = [("Nymph", AbilityId.Seduce), ("Yaka Avatar", AbilityId.Dominate), ("Satyr", AbilityId.Charm)];
            for (int i = 0; i < bodies.Length; i++)
            {
                (string name, AbilityId ability) = bodies[i];
                if (i == 0 || !isLeftForAnother)
                {
                    Possess(map, source: spirit, target: Find(map, name: name));
                }

                Assert.Equal(name, actual: spirit.Troop.GetName());
                Assert.True(spirit.GetAbilityEnabled(ability));
                Command(map, ability: ability, source: spirit, target: taken);
                Assert.Equal(spirit.CombatPlayer, actual: taken.CombatPlayer);
                if (isLeftForAnother)
                {
                    Possess(map, source: spirit, target: Find(map, name: i + 1 < bodies.Length ? bodies[i + 1].Name : "Elephant"));
                }
                else
                {
                    Kill(spirit);
                    Assert.Equal("Incarnate", actual: spirit.Troop.GetName());
                }

                bool isKept = taken.CombatPlayer != player;
                output.WriteLine($"{name}: {(isKept ? "kept" : "returned")}");
                if (isKept)
                {
                    kept.Add(name);
                    taken.SetCombatPlayer(player);
                }
            }
        });
        Assert.Equal(!emulatesOriginalBugs ? [] : isLeftForAnother ? ["Nymph", "Yaka Avatar", "Satyr"] : ["Nymph", "Yaka Avatar"], actual: kept);
    }

    // A possessed unit leaves an entry without a unit in the battle. In a walled city each side change asks
    // every entry of the other side for its value.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void ASideChangesBehindAWallAfterAPossession(bool emulatesOriginalBugs)
    {
        InBattle(attackers: ["Incarnate", "Titan"], defenders: ["Elephant", "Human Swordsman"], body: map =>
        {
            using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
            Assert.NotEqual(0, actual: map.Combat.CombatData.WallType);
            TacticalBattleUnit taken = Find(map, name: "Human Swordsman");
            TacticalBattleUnit source = Find(map, name: "Titan");
            int player = taken.CombatPlayer;
            source.SetAbilityEnabled(AbilityId.Dominate, enabled: true);
            Possess(map, source: Find(map, name: "Incarnate"), target: Find(map, name: "Elephant"));
            Exception? failure = Record.Exception(() => Command(map, ability: AbilityId.Dominate, source: source, target: taken));
            Assert.Equal(emulatesOriginalBugs, actual: failure is not null);
            Assert.Equal(source.CombatPlayer, actual: taken.CombatPlayer);
            Kill(source);
            output.WriteLine($"player {taken.CombatPlayer}, own {player}, {failure?.GetType().Name}");
            Assert.Equal(emulatesOriginalBugs, actual: taken.CombatPlayer != player);
        });
    }

    // The command holds the mind of the spirit. It goes with the spirit into a body and out of it, and it ends
    // with the commander.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false, AbilityId.Values.Dominate, false)]
    [InlineData(false, AbilityId.Values.Dominate, true)]
    [InlineData(false, AbilityId.Values.Seduce, false)]
    [InlineData(false, AbilityId.Values.Seduce, true)]
    [InlineData(false, AbilityId.Values.Charm, false)]
    [InlineData(false, AbilityId.Values.Charm, true)]
    [InlineData(true, AbilityId.Values.Dominate, false)]
    [InlineData(true, AbilityId.Values.Dominate, true)]
    public void ACommandedSpiritReturnsWhenItsCommanderDies(bool emulatesOriginalBugs, int abilityNumber, bool isBodyDeadFirst)
    {
        AbilityId ability = AbilityId.FromInt32(abilityNumber);
        InBattle(attackers: ["Titan"], defenders: ["Incarnate", "Elephant"], body: map =>
        {
            using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
            TacticalBattleUnit commander = Find(map, name: "Titan");
            TacticalBattleUnit spirit = Find(map, name: "Incarnate");
            int player = spirit.CombatPlayer;
            commander.SetAbilityEnabled(ability, enabled: true);
            Command(map, ability: ability, source: commander, target: spirit);
            Assert.Equal(commander.CombatPlayer, actual: spirit.CombatPlayer);
            Possess(map, source: spirit, target: Find(map, name: "Elephant"));
            Assert.Equal("Elephant", actual: spirit.Troop.GetName());
            Assert.Equal(commander.CombatPlayer, actual: spirit.CombatPlayer);
            if (isBodyDeadFirst)
            {
                Kill(spirit);
                Assert.Equal("Incarnate", actual: spirit.Troop.GetName());
                Assert.True(spirit.GetEnabled());
                Assert.Equal(commander.CombatPlayer, actual: spirit.CombatPlayer);
            }

            Kill(commander);
            Assert.False(commander.GetEnabled());
            output.WriteLine($"player {spirit.CombatPlayer}, own {player}");
            Assert.Equal(emulatesOriginalBugs, actual: spirit.CombatPlayer != player);
        });
    }

    private void Compare(Placement placement, string name, List<string> different, Func<TokenEvent>[] events, Machine[]? machines = null, int start = 12_345)
    {
        List<string> results = [];
        foreach (Machine machine in machines ?? s_machines)
        {
            placement.Restore();
            results.Add(Run(placement.Map, machine: machine, events: events, start: start));
        }

        bool isSame = results.Select(static result => result[..result.IndexOf(';', comparisonType: StringComparison.Ordinal)]).Distinct().Count() == 1;
        output.WriteLine($"{(isSame ? "same" : "DIFFERENT")} {name}: {string.Join(" | ", values: results)}");
        if (!isSame)
        {
            different.Add(name);
        }
    }

    private void Report(List<string> different, bool isExpected)
    {
        output.WriteLine($"{different.Count} different: {string.Join(", ", values: different)}");
        Assert.True(different.Count != 0 == isExpected, userMessage: string.Join(Environment.NewLine, values: different));
    }

    // The whole tactical state that an attack changes, so that the next one starts from the same.
    private sealed class Placement(CombatMap map)
    {
        private readonly List<(TacticalBattleUnit Unit, MapField Field, byte Player, int Direction, int Experience, HashSet<AbilityId> Abilities)> _units = [.. Units(map).Select(static unit => (unit, unit.UnitHexSprite.Owner, (byte)unit.CombatPlayer, (int)unit.UnitHexSprite.Direction, unit.Experience, EnabledAbilities(unit).ToHashSet()))];
        private readonly List<(CityWall Wall, int HitPoints)> _walls = [.. map.Walls.Select(static wall => (wall, wall.HitPoints))];
        private readonly bool _isWallBreached = map.Combat.CombatData.WallBreached;

        public CombatMap Map { get; } = map;

        // What an attack leaves on a unit, a state or an enchantment, is an ability.
        private static IEnumerable<AbilityId> EnabledAbilities(TacticalBattleUnit unit)
            => Enumerable.Range(1, count: byte.MaxValue - 1).Select(AbilityId.FromInt32).Where(ability => unit.Troop.GetEngine().GamePack.AbilityControl.FindAbility(ability) is not null && unit.GetAbilityEnabled(ability));

        public void Restore()
        {
            foreach ((TacticalBattleUnit unit, MapField field, byte player, int direction, int experience, HashSet<AbilityId> abilities) in _units)
            {
                foreach (AbilityId ability in EnabledAbilities(unit).Except(abilities).ToList())
                {
                    _ = unit.Troop.RemoveAbility(ability);
                }

                if (unit.CombatPlayer != player)
                {
                    unit.SetCombatPlayer(player);
                }

                PlaceAt(unit, field: field);
                unit.SetExperience(experience);
                unit.SetHitPoints(unit.GetHits());
                unit.MovePoints = 40;
                unit.UnitHexSprite.SetAction(TacticalBattleUnitHexSprite.SpriteAction.Move);
                unit.UnitHexSprite.SetDirection((byte)direction);
                if (unit.Troop is Hero hero)
                {
                    hero.SetCastingPoints(hero.GetCastingPointsMax());
                }
            }

            for (int x = 0; x < Map.MapContainer.Width; x++)
            {
                for (int y = 0; y < Map.MapContainer.Height; y++)
                {
                    MapField field = Map.MapContainer.GetField(x, y, 0);
                    field.FindOwnedChild<CombatFire>(CombatFire.ClassId)?.Dispose();
                    while (field.FindOwnedChild<TacticalBattleBloodHexSprite>(TacticalBattleBloodHexSprite.ClassId) is { } blood)
                    {
                        blood.Dispose();
                    }
                }
            }

            // A thrown rock that misses breaks the wall behind its target, and the next one flies through the breach.
            foreach ((CityWall wall, int hitPoints) in _walls)
            {
                if (wall.HitPoints != hitPoints)
                {
                    wall.SetHitPoints(hitPoints);
                    wall.Owner.UpdateMapField();
                }
            }

            Map.Combat.CombatData.WallBreached = _isWallBreached;
        }
    }

    // Runs events of the token queue to their end, as every machine does, and tells the seed of the map
    // and the damage. The part behind the semicolon is this machine's own.
    private static string Run(CombatMap map, Machine machine, Func<TokenEvent>[] events, int start)
    {
        const int FrameLimit = 2_000;
        StrategicMap strategicMap = map.GetEngine().StrategicMap;
        Clear(map);
        PresentationRandom.Seed = machine.Seed;
        EngineFixture.Engine.Random.Seed = machine.Seed;
        strategicMap.DefendersSeed = start;
        AddLeftover(map, machine: machine);
        int frames = 0;
        Dictionary<TacticalBattleUnit, int> damage = [];
        foreach (Func<TokenEvent> newEvent in events)
        {
            for (int i = 0; frames != 0 && i < machine.GapFrames; i++)
            {
                NewFrame();
            }

            TokenEvent token = newEvent();
            ExecuteResult result = ExecuteResult.Retry;
            while (result == ExecuteResult.Retry && frames < FrameLimit)
            {
                result = token.Execute(strategicMap.TokenManager.TokenExecutor);
                foreach (TacticalBattleUnit unit in Units(map))
                {
                    int lost = unit.GetHits() - unit.HitPoints;
                    if (lost != 0 && unit.GetEnabled())
                    {
                        damage[unit] = damage.GetValueOrDefault(unit) + lost;
                        unit.SetHitPoints(unit.GetHits());
                    }
                }

                NewFrame();
            }

            Assert.Equal(ExecuteResult.Done, actual: result);
            _ = token.Release();
        }

        string lines = string.Join(",", values: Units(map).Select(unit => damage.GetValueOrDefault(unit).ToString(CultureInfo.InvariantCulture)));
        string states = string.Join(",", values: Units(map).Select(static unit => string.Join("+", values: s_states.Where(unit.GetAbilityEnabled).Select(static ability => ability.Value))));
        return $"seed {strategicMap.DefendersSeed:X8} damage {lines} states {states} wall {map.Walls.Sum(static wall => wall.HitPoints)}; {frames} frames";

        void NewFrame()
        {
            map.NewFrame();
            frames++;
            if (machine.IsNoisy)
            {
                EngineFixture.Engine.Random.Seed = frames * 7_919;
            }
        }
    }

    private static void AddLeftover(CombatMap map, Machine machine)
    {
        if (machine.LeftoverFrames != 0)
        {
            BattleEffectSprite leftover = map.AddEffect(BattleEffectType.Blood);
            leftover.EffectType = BattleEffectType.DamFire;
            for (int i = 0; i < machine.LeftoverFrames; i++)
            {
                leftover.Path.Add(new Point3D());
            }
        }
    }

    private static void Clear(CombatMap map)
    {
        while (map.Effects.Count != 0)
        {
            foreach (BattleEffectSprite effect in map.Effects)
            {
                effect.Done = true;
            }

            int count = map.Effects.Count;
            map.NewFrame();
            Assert.True(map.Effects.Count <= count);
        }
    }

    private static CombatAbilityRangedTokenEvent Ranged(TacticalBattleUnit source, TacticalBattleUnit target, AbilityId ability, int spell) => new(null)
    {
        Holder = source.GetEngine(),
        SourceX = source.UnitHexSprite.HexX,
        SourceY = source.UnitHexSprite.HexY,
        TargetX = target.UnitHexSprite.HexX,
        TargetY = target.UnitHexSprite.HexY,
        AbilityId = ability,
        SpellId = spell,
    };

    private static TacticalBattleMeleeMoveTokenEvent Strike(TacticalBattleUnit source, TacticalBattleUnit target)
    {
        TacticalBattleMeleeMoveTokenEvent token = new(null) { Holder = source.GetEngine() };
        _ = token.Setup(source, path: PathTo(source, to: target.UnitHexSprite.Owner));
        return token;
    }

    private static CombatAbilityTouchMoveTokenEvent Touch(TacticalBattleUnit source, TacticalBattleUnit target, AbilityId ability)
    {
        CombatAbilityTouchMoveTokenEvent token = new(null) { Holder = source.GetEngine() };
        _ = token.Setup(source, path: PathTo(source, to: target.UnitHexSprite.Owner));
        token.AbilityId = ability;
        return token;
    }

    private static CombatMoveTokenEvent Walk(TacticalBattleUnit source, MapField to) => TacticalBattleUnit.CreateCombatMoveTokenEvent(source, path: PathTo(source, to: to))!;

    private static MovePath PathTo(TacticalBattleUnit source, MapField to)
    {
        MovePath path = [];
        _ = path.AddMapCoordinate(to.HexX, to.HexY, mapLevel: 0);
        _ = path.AddMapCoordinate(source.UnitHexSprite.HexX, source.UnitHexSprite.HexY, mapLevel: 0);
        return path;
    }

    private static List<TacticalBattleUnit> Units(CombatMap map) => [.. Enumerable.Range(0, count: map.Combat.CombatData.GetCount()).Select(map.Combat.CombatData.GetObjects).OfType<TacticalBattleUnit>().Where(static unit => unit.UnitHexSpriteOrNull is not null)];

    private static TacticalBattleUnit Find(CombatMap map, string name) => Units(map).Single(unit => unit.GetEnabled() && unit.Troop.GetName() == name);

    // Open ground inside the battle map: grass with nothing on it, two hexes around.
    private static MapField Arena(CombatMap map)
    {
        for (int x = 12; x < 54; x++)
        {
            for (int y = 12; y < 46; y++)
            {
                bool isOpen = true;
                for (int i = 0; i <= 18 && isOpen; i++)
                {
                    int hexX = 0;
                    int hexY = 0;
                    HexGeometry.CenterHexNumberToHex(x, y, hexNumber: i, ref hexX, ref hexY);
                    MapField field = map.MapContainer.GetField(hexX, hexY, 0);
                    isOpen = field.OverlayType is null && field.TerrainNumber == TerrainType.Grass.ToOriginal() && field.FindChild(TacticalBattleUnitHexSprite.ClassId) is null && field.FindChild(CityWall.ClassId) is null;
                }

                if (isOpen)
                {
                    return map.MapContainer.GetField(x, y, 0);
                }
            }
        }

        throw new InvalidOperationException("The battle map has no open ground.");
    }

    private static MapField Neighbour(CombatMap map, MapField field, int direction)
    {
        int x = 0;
        int y = 0;
        HexGeometry.CenterHexNumberToHex(field.HexX, field.HexY, hexNumber: direction, ref x, ref y);
        return map.MapContainer.GetField(x, y, 0);
    }

    private static void PlaceAt(TacticalBattleUnit unit, MapField field)
    {
        if (unit.UnitHexSprite.Owner != field)
        {
            _ = unit.UnitHexSprite.MoveTo(field, moveCost: 0);
        }
    }

    private static void EndTurn(CombatMap map)
    {
        TacticalBattleEndTurnTokenEvent token = new(null) { Holder = map.GetEngine() };
        Assert.Equal(ExecuteResult.Done, actual: token.Execute(map.GetEngine().StrategicMap.TokenManager.TokenExecutor));
        _ = token.Release();
    }

    private static void EndTurnUntil(CombatMap map, int player)
    {
        for (int i = 0; map.CurrentCombatPlayer != player; i++)
        {
            Assert.True(i < TurnLimit);
            EndTurn(map);
        }
    }

    // Ends turns until the unit is free at the start of its own turn, and counts the turns it lost.
    private static int LostTurns(CombatMap map, TacticalBattleUnit unit)
    {
        for (int count = 0; ; count++)
        {
            EndTurn(map);
            EndTurnUntil(map, player: unit.CombatPlayer);
            if (count == TurnLimit || !unit.GetLocked())
            {
                return count;
            }
        }
    }

    private static void Kill(TacticalBattleUnit unit) => Assert.Equal(unit.HitPoints, actual: unit.ExecuteDamage(unit.HitPoints));

    private static void Execute(CombatMap map, CombatAction action)
    {
        map.Combat.ExecuteCombatAction(action);
        _ = action.Release();
    }

    private static void Hold(CombatMap map, TacticalBattleUnit source, TacticalBattleUnit target, bool isWeb)
    {
        if (isWeb)
        {
            WebCombatAction web = new(null) { Holder = map.GetEngine() };
            web.Initialize(source.Id, targetId: target.Id, successful: true);
            Execute(map, action: web);
        }
        else
        {
            EntangleCombatAction entangle = new(null) { Holder = map.GetEngine() };
            entangle.Initialize(source.Id, targetId: target.Id, successful: true);
            Execute(map, action: entangle);
        }

        Assert.True(target.GetLocked());
    }

    private static void Command(CombatMap map, AbilityId ability, TacticalBattleUnit source, TacticalBattleUnit target)
    {
        CommandCombatAction command = new(null) { Holder = map.GetEngine() };
        command.Initialize(source.Id, targetId: target.Id, successful: true);
        command.AbilityId = ability;
        Execute(map, action: command);
    }

    // As the touch event does it (CombatAbilityTouchMoveTokenEvent, step ExecuteStrike).
    private static void Possess(CombatMap map, TacticalBattleUnit source, TacticalBattleUnit target)
    {
        PossessCombatAction possess = new(null) { Holder = map.GetEngine() };
        possess.Initialize(source.Id, targetId: target.Id, successful: true);
        Execute(map, action: possess);
        source.UnitHexSprite.SetUnitGraphicsResourceIndex(source.Troop.UnitGraphicsResourceIndex);
        Assert.False(target.GetEnabled());
        target.UnitHexSpriteOrNull?.Dispose();
        target.UnitHexSprite = null;
    }

    // Opens a tactical battle, runs the body before its first frame, and ends it. The ally is an army of a
    // third player on the side of the defender.
    private static void InBattle(IReadOnlyList<string> attackers, IReadOnlyList<string> defenders, Action<CombatMap> body, string? ally = null)
    {
        bool isDone = false;
        ExceptionDispatchInfo? failure = null;
        bool wasSuppressed = HeadlessHooks.SuppressAI;
        try
        {
            using SiegeBattleTests.Siege siege = new()
            {
                BeforeFrame = map =>
                {
                    if (!isDone)
                    {
                        isDone = true;
                        HeadlessHooks.SuppressAI = true;
                        try
                        {
                            body(map);
                        }
                        catch (Exception error)
                        {
                            // The battle ends first, or the end of the session hides the failure.
                            failure = ExceptionDispatchInfo.Capture(error);
                        }
                    }

                    map.EndCombat();
                },
            };
            // The clock sets the generator of a new session, and the generator picks the map of the battle.
            siege.Map.DefendersSeed = 683;
            EngineFixture.Engine.Random.Seed = 683;
            Unit New(string name) => siege.NewUnit(unit => unit.GetName() == name, preference: static (_, _) => 0);
            List<Troop> attackingTroops = [.. attackers.Select(name => name == SpellHero ? (Troop)siege.SpellOnlyHero(mana: 100_000) : New(name))];
            Unit defender = New(defenders[0]);
            _ = siege.Attack(attackingTroops, defender, melee: null, shooter: null, afterPlacing: () =>
            {
                foreach (string name in defenders.Skip(1))
                {
                    Unit unit = New(name);
                    Assert.True(((Army)defender.Owner!).AddUnit(unit));
                    unit.SetMovePoints(unit.Moves);
                }

                if (ally is not null)
                {
                    PlaceAlly(siege.Map, troop: New(ally));
                }
            });
            Assert.True(isDone);
            failure?.Throw();
        }
        finally
        {
            HeadlessHooks.SuppressAI = wasSuppressed;
        }
    }

    // An army of a third player beside the attacked city, on the side of the defender.
    private static void PlaceAlly(StrategicMap map, Unit troop)
    {
        PlayerId third = PlayerId.Player3;
        map.Players.GetPlayers(third).Status = PlayerStatus.Playing;
        map.Players.SetDiplomaticRelation(third, otherPlayer: PlayerId.Player2, relation: DiplomaticRelation.Alliance);
        map.Players.SetDiplomaticRelation(third, otherPlayer: PlayerId.Player1, relation: DiplomaticRelation.War);
        ArmyHexSprite sprite = new(null) { Holder = map.GetEngine() };
        sprite.Army.SetPlayer(third);
        Assert.True(sprite.Army.AddUnit(troop));
        troop.SetMovePoints(troop.Moves);
        foreach (City city in map.Players.GetPlayers(PlayerId.Player2).Structures.OfType<City>().Where(static city => city.Owner?.GetArmyHexSprite() is { } army && army.Army.Units.Count == 1 && city.WallType == (int)WallType.Wood))
        {
            List<MapField> neighbours = [];
            for (int direction = 1; direction <= 6; direction++)
            {
                int x = 0;
                int y = 0;
                HexGeometry.CenterHexNumberToHex(city.MapCoordinate.X, city.MapCoordinate.Y, hexNumber: direction, ref x, ref y);
                neighbours.Add(map.MapContainer.GetField(x, y, city.MapCoordinate.MapLevel));
            }

            if (neighbours.Exists(static field => field.GetArmyHexSprite()?.Army.Player == PlayerId.Player1) && neighbours.Exists(field => map.PlaceHex(sprite, field.HexX, field.HexY, L: city.MapCoordinate.MapLevel)))
            {
                return;
            }
        }

        throw new InvalidOperationException("No hex beside the city takes the ally.");
    }
}
