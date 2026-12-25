using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Host;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Game.World.Terrain;

namespace Aow.Game.Tests;

/// <summary>
/// A test mode asks for a tactical battle only when the probe finds a defender.
/// An empty walled city stays the fast capture the game already chooses (MoveT.PAS:2710).
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class ForcedTacticalCityTests
{
    private sealed class FixedTroop(CustomNode? owner, bool storesHitPoints = false) : Troop(owner)
    {
        private sbyte _hitPoints = 16;

        public override int Moves => 40;

        public override int GetMovePoints() => 40;

        // A stored value can fall to zero, so a fast battle against this unit can end. The constant
        // stands in for a unit record that the other boards never damage.
        public override int GetHitPoints() => storesHitPoints ? _hitPoints : 16;

        public override void SetHitPoints(sbyte value)
        {
            if (storesHitPoints)
            {
                _hitPoints = value;
            }

            base.SetHitPoints(value);
        }

        public override int GetHits() => 16;

        // A melee strike with these values damages the defender.
        public override int GetAttack() => 5;

        public override int GetDamage() => 5;

        // Ability 0 is unset, so the move-type scan never reads an empty ability slot. Walking keeps the unit on grass.
        public override MoveTypes GetMoveTypes() => MoveTypes.Walking;

        // The sight check reads ability 64. That slot is empty on this unit, and the range falls back to 4.
        public override int GetAbilityLevel(AbilityId abilityId) => 0;

        // The party army asks for morale while it adopts the unit. This unit has no race record.
        public override int GetUnitMoraleValue(PlayerId? player, int independentRelation) => 0;

        internal static FixedTroop With(AbilityId? ability, bool storesHitPoints = false)
        {
            FixedTroop troop = new(null, storesHitPoints: storesHitPoints) { Holder = EngineFixture.Engine };
            if (ability is { } set)
            {
                troop.SetAbilitySet(set, value: 1);
            }

            return troop;
        }
    }

    // A hero with the same fixed statistics.
    private sealed class FixedHero(CustomNode? owner) : Hero(owner)
    {
        public override int Moves => 40;

        public override int GetMovePoints() => 40;

        public override int GetHitPoints() => 16;

        public override int GetHits() => 16;

        public override int GetAttack() => 5;

        public override int GetDamage() => 5;

        public override MoveTypes GetMoveTypes() => MoveTypes.Walking;

        public override int GetAbilityLevel(AbilityId abilityId) => abilityId == AbilityId.SpellCasting ? 1 : 0;

        public override int GetUnitMoraleValue(PlayerId? player, int independentRelation) => 0;

        // No race record: the relation check falls back to the alignment.
        public override int GetRace() => -1;

        public override Alignment GetAlignment() => Alignment.Neutral;

        public override string GetName() => "hero";

        public override int UnitGraphicsResourceIndex => -1;
    }

    private sealed class Board : IDisposable
    {
        private readonly IDisposable _restore;
        private readonly SoundSystem? _sound;
        private readonly bool _tactical;
        private readonly int _tacticalBattles;
        private readonly int _tacticalSelections;
        private readonly int _tacticalExecutions;
        private readonly bool _fixtureTactical;
        private readonly bool _addedTacticalClass;

        internal StrategicMap Map { get; }

        internal City City { get; }

        internal MapField CityField { get; }

        internal ArmyHexSprite Attacker { get; }

        private Board(bool defender, bool tactical, bool fixtureTactical, int selections, Func<Troop>? attacker, bool mortalDefender)
        {
            Map = new StrategicMap(null, holder: EngineFixture.Engine);
            _restore = EngineFixture.UseMap(Map);
            _sound = AudioHost.SoundSystem;
            _tactical = HeadlessHooks.Tactical;
            _tacticalBattles = HeadlessHooks.TacticalBattles;
            _tacticalSelections = HeadlessHooks.TacticalSelections;
            _tacticalExecutions = HeadlessHooks.TacticalExecutions;
            _fixtureTactical = FrameFixtureInputs.Tactical;
            EngineClass tacticalClass = EngineClass.Of<TacticalBattle>();
            _addedTacticalClass = !EngineFixture.Engine.ClassTable.ContainsKey(tacticalClass.ClassId);
            try
            {
                AudioHost.SoundSystem = null;
                HeadlessHooks.Tactical = tactical;
                HeadlessHooks.TacticalBattles = 1;
                HeadlessHooks.TacticalSelections = selections;
                HeadlessHooks.TacticalExecutions = 0;
                FrameFixtureInputs.Tactical = fixtureTactical;
                if (_addedTacticalClass)
                {
                    EngineFixture.Engine.RegisterEngineClasses([tacticalClass]);
                }

                LocalPlayerCommunicationControl communication = new(EngineFixture.Engine);
                communication.Setup(Map.Players.Count);
                for (int i = 0; i < Map.Players.Count; i++)
                {
                    Player? seated = Map.Players.GetPlayers(i);
                    communication.SetConnectionMode(
                        mode: seated?.PlayerType == PlayerType.Human ? ConnectionMode.Local : ConnectionMode.Global,
                        index: PlayerId.FromInt32(i));
                }

                _ = Map.PlayerCommunicator.ActivatePlayerCommunicationControl(communication);
                communication.Release();
                Map.Players.GetPlayers(PlayerId.Player1)!.Status = PlayerStatus.Playing;
                Map.Players.GetPlayers(PlayerId.Player2)!.Status = PlayerStatus.Playing;
                Map.Players.GetPlayers(PlayerId.Player1)!.DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
                Map.Players.GetPlayers(PlayerId.Player2)!.DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);

                MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = Map };
                MapLevel level = new(container);
                level.CreateMapFieldList(3, 3);
                container.Width = 3;
                container.Height = 3;
                container.LevelCount = 1;
                Map.MapContainer = container;
                IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);
                for (int x = 0; x < 3; x++)
                {
                    for (int y = 0; y < 3; y++)
                    {
                        container.GetField(x, y, level: 0).SetTerrain(TerrainType.Grass);
                    }
                }

                Resource resource = new(null!) { Holder = EngineFixture.Engine };
                resource.TerrainList.SetTerrain(0, value: 1);
                IEngineAttachment.WalkAttachToEngine(resource, engine: EngineFixture.Engine);
                City = new City(null!, holder: EngineFixture.Engine);
                City.SetResource(resource);
                City.WallType = (int)WallType.Wood;
                // A structure answers its own terrain on the hexes its resource covers (Structur.PAS:1281). The
                // wall query and the battle's wall find the city only through that answer.
                typeof(ImageLibraryTerrainMapObject).GetProperty(nameof(ImageLibraryTerrainMapObject.TerrainType))!.SetValue(City, value: (int)TerrainType.Grass);
                MemberNames.Field(typeof(MultiHexMapObject), name: "StoredHexX")!.SetValue(City, value: 1);
                MemberNames.Field(typeof(MultiHexMapObject), name: "StoredHexY")!.SetValue(City, value: 1);
                CityField = container.GetField(1, 1, level: 0);
                City.SetOwnerWithoutNotify(CityField);
                _ = CityField.AddHexSprite(City, hexNumber: 0);
                CityField.UpdateMapField();
                City.SetPlayer(PlayerId.Player2);

                // A played turn is synchronized. The combat log refuses an event on a map that is not.
                Map.SynchronizeBegin();
                Troop attackingTroop = attacker?.Invoke() ?? FixedTroop.With(AbilityId.HurlBoulder);
                Attacker = Place(PlayerId.Player1, x: 2, y: 1, troop: attackingTroop);
                if (defender)
                {
                    _ = Place(player: PlayerId.Player2, x: 1, y: 1, troop: FixedTroop.With(ability: null, storesHitPoints: mortalDefender));
                }
            }
            catch
            {
                ConstructionUndo.Call(Dispose);
                throw;
            }
        }

        internal static Board Open(bool defender, bool tactical, bool fixtureTactical, int selections = 0, Func<Troop>? attacker = null, bool mortalDefender = false) => new(defender, tactical, fixtureTactical, selections, attacker, mortalDefender);

        internal ArmyCombatMoveTokenEvent Attack()
        {
            MovePath path = [];
            _ = path.AddMapCoordinate(1, 1, mapLevel: 0);
            _ = path.AddMapCoordinate(2, 1, mapLevel: 0);
            ArmyCombatMoveTokenEvent move = new(null) { Holder = EngineFixture.Engine };
            Assert.True(move.Setup(Attacker, selection: 1, path: path, mode: ArmyMoveModes.None));
            MemberNames.Field(typeof(ArmyCombatMoveTokenEvent), name: "_combatType")!.SetValue(move, value: CombatType.Fast);
            return move;
        }

        public void Dispose()
        {
            try
            {
                // A battle left open has no token control list entry. Clearing it keeps map disposal off ActivateTokenControl.
                Battle? combat = Map.Combat;
                MemberNames.Field(typeof(StrategicMap), name: "Combat")!.SetValue(Map, value: null);
                // An open tactical battle stays executing. Its finalize walks a move off this three-hex map.
                if (combat is not null && !combat.Status.Contains(CombatStatuses.Executing))
                {
                    combat.Dispose();
                }

                Map.Dispose();
            }
            finally
            {
                HeadlessHooks.Tactical = _tactical;
                HeadlessHooks.TacticalBattles = _tacticalBattles;
                HeadlessHooks.TacticalSelections = _tacticalSelections;
                HeadlessHooks.TacticalExecutions = _tacticalExecutions;
                FrameFixtureInputs.Tactical = _fixtureTactical;
                AudioHost.SoundSystem = _sound;
                if (_addedTacticalClass)
                {
                    EngineFixture.Engine.UnregisterEngineClasses([EngineClass.Of<TacticalBattle>()]);
                }

                _restore.Dispose();
            }
        }

        private static ArmyHexSprite Place(PlayerId player, int x, int y, Troop troop)
        {
            ArmyHexSprite sprite = new(null) { Holder = EngineFixture.Engine };
            Army army = sprite.Army ?? throw new InvalidOperationException("The army is missing.");
            army.SetPlayer(player);
            Assert.True(army.AddUnit(troop));
            MapContainer container = EngineFixture.Engine.StrategicMapOrNull?.MapContainer ?? throw new InvalidOperationException("The map has no container.");
            MapField field = container.GetField(x, y, level: 0);
            sprite.SetOwnerWithoutNotify(field);
            _ = field.AddHexSprite(sprite, hexNumber: 0);
            return sprite;
        }
    }

    // What the battle held right after its start. A failed battle leaves the map (deviations.md section 213).
    private sealed record StartedBattle(CombatResult Result, WallType Wall, WallType PartyWall);

    private static (Exception Error, StartedBattle Battle) ExecuteToTheFailure(Board board, ArmyCombatMoveTokenEvent move)
    {
        StartedBattle? started = null;
        Action? previous = FrameFixtureInputs.TacticalInitialized;
        FrameFixtureInputs.TacticalInitialized = () =>
        {
            Battle combat = board.Map.Combat ?? throw new InvalidOperationException("The battle is missing.");
            started = new StartedBattle(combat.CombatResult, Wall: (WallType)combat.CombatData.WallType, PartyWall: (WallType)combat.CombatData.Parties.GetParty(0)!.Wall);
        };
        try
        {
            Exception error = Assert.Throws<NullReferenceException>(move.ExecuteCombat);
            Assert.Null(board.Map.Combat);
            Assert.NotNull(started);
            return (error, started);
        }
        finally
        {
            FrameFixtureInputs.TacticalInitialized = previous;
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void AnEmptyWalledCityIsCapturedWithoutATacticalBattle(bool tactical, bool fixtureTactical)
    {
        using Board board = Board.Open(defender: false, tactical: tactical, fixtureTactical: fixtureTactical);
        Assert.Equal(PlayerId.Player2, board.CityField.GetPlayer());
        ArmyCombatMoveTokenEvent move = board.Attack();

        move.ExecuteCombat();

        Assert.Equal(PlayerId.Player1, board.City.Player);
        Assert.Equal(PlayerId.Player1, board.CityField.GetPlayer());
        Assert.Equal(0, HeadlessHooks.TacticalSelections);
        Assert.Equal(0, HeadlessHooks.TacticalExecutions);
        Assert.Equal(CombatType.Fast, (CombatType)MemberNames.Field(typeof(ArmyCombatMoveTokenEvent), name: "_combatType")!.GetValue(move)!);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void AWalledCityWithADefenderStillRunsTheForcedTacticalBattle(bool tactical, bool fixtureTactical)
    {
        using Board board = Board.Open(defender: true, tactical: tactical, fixtureTactical: fixtureTactical);
        Assert.Equal(PlayerId.Player2, board.CityField.GetPlayer());
        ArmyCombatMoveTokenEvent move = board.Attack();

        // The fixture has no tactical map. Execute starts, the load refuses, and the hold stays clear.
        // Teardown then stops in the strategic selection. The result is not CannotBreachWall, so the
        // defended city took the tactical path far enough to ask for a map.
        (Exception error, StartedBattle battle) = ExecuteToTheFailure(board, move: move);

        Assert.DoesNotContain("RandomBattleMapGenerator", error.ToString(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("SelectedArmy", error.ToString(), comparisonType: StringComparison.Ordinal);
        Assert.Equal(1, HeadlessHooks.TacticalSelections);
        Assert.Equal(1, HeadlessHooks.TacticalExecutions);
        Assert.Equal(PlayerId.Player2, board.City.Player);
        Assert.NotEqual(CombatResult.CannotBreachWall, battle.Result);
        TokenManager tokens = board.Map.TokenManager ?? throw new InvalidOperationException("The token manager is missing.");
        Assert.False(tokens.TokenExecutor.HoldTokenControl);
    }

    [Fact]
    public void ASpentBattleCapLeavesTheDefendedCityOnTheFastPath()
    {
        using Board board = Board.Open(
            defender: true,
            tactical: true,
            fixtureTactical: false,
            selections: 1,
            attacker: static () => FixedTroop.With(AbilityId.Archery),
            mortalDefender: true);
        ArmyCombatMoveTokenEvent move = board.Attack();

        // The spent cap keeps the defended city on the fast path. Archery reaches over the wall and
        // the defender's hit points fall, so the fast battle ends in a victory.
        move.ExecuteCombat();

        Assert.Equal(CombatResult.Victory, BattleResult(board.Map));
        Assert.Equal(1, HeadlessHooks.TacticalSelections);
        Assert.Equal(0, HeadlessHooks.TacticalExecutions);
        Assert.Equal(CombatType.Fast, (CombatType)MemberNames.Field(typeof(ArmyCombatMoveTokenEvent), name: "_combatType")!.GetValue(move)!);
    }

    // The fast battle records its result on the attacker's combat event, then releases the battle.
    private static CombatResult? BattleResult(StrategicMap map)
    {
        EventLogbook? events = map.Players.GetPlayers(PlayerId.Player1)?.EventLogbook;
        if (events is null)
        {
            return null;
        }

        for (int i = events.GetCount() - 1; i >= 0; i--)
        {
            if (events[i] is CombatEventLog { LogbookOrNull: { } combatLogbook })
            {
                return (CombatResult)combatLogbook.FinalData.CombatResult;
            }
        }

        return null;
    }

    // Issue 415: a tactical attack on a walled city runs without a unit that breaches or passes the
    // wall. The original refused it with CannotBreachWall (AoWTC.pas:5145 and 5162-5167). This board
    // has no tactical map, so the load refuses after Execute has started. The result is not
    // CannotBreachWall. Teardown stops in the strategic selection.
    private static void AssertTheSiegeBattleStarts(Func<Troop> attacker)
    {
        using Board board = Board.Open(defender: true, tactical: true, fixtureTactical: false, attacker: attacker);
        ArmyCombatMoveTokenEvent move = board.Attack();

        (Exception error, StartedBattle battle) = ExecuteToTheFailure(board, move: move);

        Assert.DoesNotContain("RandomBattleMapGenerator", error.ToString(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("SelectedArmy", error.ToString(), comparisonType: StringComparison.Ordinal);
        Assert.NotEqual(CombatResult.CannotBreachWall, battle.Result);
        Assert.Equal(1, HeadlessHooks.TacticalExecutions);
        TokenManager tokens = board.Map.TokenManager ?? throw new InvalidOperationException("The token manager is missing.");
        Assert.False(tokens.TokenExecutor.HoldTokenControl);
        Assert.Equal(PlayerId.Player2, board.City.Player);
        Assert.Equal(WallType.Wood, battle.Wall);
        Assert.Equal(WallType.Wood, battle.PartyWall);
    }

    // Under the gate's emulation switch the original refuses the battle with CannotBreachWall. The board's
    // fast finish then stops in the strategic selection (SelectedArmy), with no battle map built.
    [Fact]
    public void UnderEmulationARangedOnlyAttackOnAWalledCityCannotBreachTheWall()
    {
        using Board board = Board.Open(defender: true, tactical: true, fixtureTactical: false, attacker: static () => FixedTroop.With(AbilityId.Archery));
        using EmulatedOriginalBugs emulation = new(isOn: true);
        ArmyCombatMoveTokenEvent move = board.Attack();

        (Exception error, StartedBattle battle) = ExecuteToTheFailure(board, move: move);

        Assert.DoesNotContain("RandomBattleMapGenerator", error.ToString(), comparisonType: StringComparison.Ordinal);
        Assert.Equal(CombatResult.CannotBreachWall, battle.Result);
        Assert.Equal(PlayerId.Player2, board.City.Player);
    }

    [Fact]
    public void ARangedOnlyAttackOnAWalledCityStartsTheBattle() => AssertTheSiegeBattleStarts(static () => FixedTroop.With(AbilityId.Archery));

    [Fact]
    public void AMeleeOnlyAttackOnAWalledCityStartsTheBattle() => AssertTheSiegeBattleStarts(static () => FixedTroop.With(AbilityId.Strike));

    // The spell cheat makes every combat spell castable, the first test of
    // SpellCastingAbility.CanCastBreachWallSpell (AoWAb.PAS:4488). A hero who can cast a wall spell
    // carries WallBreaching (Combat.pas:1164-1175), so the original already started this battle.
    // Without the cheat the hero has no castable wall spell, and the original refused the battle.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AHeroOnlyAttackOnAWalledCityStartsTheBattle(bool canCastWallSpell)
    {
        AssertTheSiegeBattleStarts(() =>
        {
            StrategicMap map = EngineFixture.Engine.StrategicMapOrNull ?? throw new InvalidOperationException("The map is missing.");
            Player player = map.Players.GetPlayers(PlayerId.Player1) ?? throw new InvalidOperationException("Player 1 is missing.");
            player.PlayerType = PlayerType.Human;
            player.MagicControl.CheatEnabled = canCastWallSpell;
            // A blank resource: the hero's statistics read it, and the fixed members above stand in for the rest.
            FixedHero hero = new(null)
            {
                Holder = EngineFixture.Engine,
                Player = PlayerId.Player1,
                HeroResource = new HeroResource(null) { Holder = EngineFixture.Engine, HeroType = HeroType.Hero },
            };
            hero.SetAbilitySet(AbilityId.SpellCasting, value: 1);
            hero.SetAbilitySet(AbilityId.Strike, value: 1);
            return hero;
        });
    }
}
