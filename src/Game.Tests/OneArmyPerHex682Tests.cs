using System.Reflection;
using Aow.Formats;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Host;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Game.World.Terrain;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 682, point 1. An army that wins a battle and does not fit on the hex of the battle beside a unit
/// that changed sides stays where it was, and no hex ever holds two armies (deviations.md section 220).
/// The battles run on the installed data.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class OneArmyPerHex682Tests(ITestOutputHelper output)
{
    // Eight winners and a defender that one of them seduced. The tactical battle never put both on the hex.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void WinnersThatDoNotFitBesideATakenUnitStay(bool isTactical)
    {
        using Board board = new(isTactical);
        _ = AttackUntilTaken(board, attackerCount: 8);
        AssertBothArmies(board);
        board.SaveAndLoad();
        output.WriteLine($"loaded: {board.Describe()}");
        AssertBothArmies(board);

        static void AssertBothArmies(Board board)
        {
            Assert.Equal(8, Assert.Single(board.ArmiesOn(board.From)).Army.Units.Count);
            ArmyHexSprite taken = Assert.Single(board.ArmiesOn(board.Target));
            Assert.Equal(PlayerId.Player1, taken.Army.Player);
            Assert.All(taken.Army.Units, static unit => Assert.Equal("Human Swordsman", unit.GetName()));
            Assert.False(taken.Army.Mode.Contains(ArmyModes.Moving));
        }
    }

    // The army comes from farther away. It stays beside the hex of the battle and does not go back to its start
    // (deviations.md section 220). It pays for the way and not for a step on the hex of the battle.
    [InstalledManifestFact(playedSave: true)]
    public void WinnersThatDoNotFitStayBesideTheBattleAndNotAtTheirStart()
    {
        using Board board = new(isTactical: false);
        int moveCost = AttackUntilTaken(board, attackerCount: 8, isFromStart: true);
        AssertArmies();
        List<string> units = Describe();
        output.WriteLine($"way {moveCost}: {string.Join(", ", values: units)}");
        Assert.All(Assert.Single(board.ArmiesOn(board.From)).Army.Units, unit => Assert.Equal(unit.Moves - moveCost, unit.GetMovePoints()));
        board.SaveAndLoad();
        output.WriteLine($"loaded: {board.Describe()}");
        AssertArmies();
        Assert.Equal(units, Describe());

        void AssertArmies()
        {
            Assert.Empty(board.ArmiesOn(board.Start));
            Army winners = Assert.Single(board.ArmiesOn(board.From)).Army;
            Assert.Equal((PlayerId.Player1, 8), (winners.Player, winners.Units.Count));
            Army taken = Assert.Single(board.ArmiesOn(board.Target)).Army;
            Assert.Equal(PlayerId.Player1, taken.Player);
            Assert.All(taken.Units, static unit => Assert.Equal("Human Swordsman", unit.GetName()));
        }

        List<string> Describe() => [.. new[] { board.From, board.Target }.SelectMany(board.ArmiesOn).SelectMany(static army => army.Army.Units).Select(static unit => $"{unit.UnitId} {unit.GetName()} {unit.GetHitPoints()}/{unit.GetMovePoints()}")];
    }

    [InstalledManifestFact(playedSave: true)]
    public void WinnersThatFitJoinTheTakenUnit()
    {
        using Board board = new(isTactical: false);
        _ = AttackUntilTaken(board, attackerCount: 6);
        Assert.Empty(board.ArmiesOn(board.From));
        Assert.InRange(Assert.Single(board.ArmiesOn(board.Target)).Army.Units.Count, low: 7, high: 8);
    }

    // The emulation makes the save of an older version. The original drops the taken units at the load.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void ASaveWithTwoArmiesOnOneHexLoadsBothOnTwoHexes(bool loadsAsOriginal)
    {
        using Board board = new(isTactical: false);
        int takenCount;
        using (EmulatedOriginalBugs emulation = new(isOn: true))
        {
            _ = AttackUntilTaken(board, attackerCount: 8);
            Assert.Empty(board.ArmiesOn(board.From));
            Assert.Equal(2, board.ArmiesOn(board.Target).Count);
            takenCount = board.ArmiesOn(board.Target).Sum(static army => army.Army.Units.Count) - 8;
        }

        using (EmulatedOriginalBugs emulation = new(loadsAsOriginal))
        {
            board.SaveAndLoad();
        }

        output.WriteLine($"loaded: {board.Describe()}");
        Army shown = Assert.Single(board.ArmiesOn(board.Target)).Army;
        List<Army> beside = [.. board.FieldsBeside(board.Target).SelectMany(board.ArmiesOn).Select(static army => army.Army).Where(static army => army.Player == PlayerId.Player1)];
        if (loadsAsOriginal)
        {
            Assert.Empty(beside);
            return;
        }

        Army moved = Assert.Single(beside);
        Assert.Equal([takenCount, 8], new[] { shown.Units.Count, moved.Units.Count }.Order());
        Assert.False(shown.Mode.Contains(ArmyModes.Moving));
        Assert.False(moved.Mode.Contains(ArmyModes.Moving));
        int shownCount = shown.Units.Count;
        // The next save keeps the two hexes.
        board.SaveAndLoad();
        Assert.Equal(shownCount, actual: Assert.Single(board.ArmiesOn(board.Target)).Army.Units.Count);
    }

    // An ally of the attacker takes the last defender, and its unit stands on the hex of the battle.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void WinnersStayWhenTheUnitOfAnAllyStandsOnTheHex(bool isTactical)
    {
        using Board board = new(isTactical);
        for (int seed = 1; seed <= 40; seed++)
        {
            board.Prepare([board.NewUnit("Battering Ram")], defenders: [board.NewUnit("Human Swordsman"), board.NewUnit("Human Swordsman")]);
            board.PlaceAlly([.. Enumerable.Range(0, count: 7).Select(_ => board.NewUnit(IsSeducer))]);
            string result = board.Attack(seed);
            output.WriteLine($"seed {seed}: {result}");
            if (board.ArmiesOn(board.Target).Any(static army => army.Army.Player == PlayerId.Player3))
            {
                ArmyHexSprite taken = Assert.Single(board.ArmiesOn(board.Target));
                Assert.All(taken.Army.Units, static unit => Assert.Equal("Human Swordsman", unit.GetName()));
                Army winners = Assert.Single(board.ArmiesOn(board.From)).Army;
                Assert.Equal(PlayerId.Player1, winners.Player);
                Assert.Equal("Battering Ram", Assert.Single(winners.Units).GetName());
                return;
            }
        }

        Assert.Fail("The ally took no unit.");
    }

    // The end of a move is the one place where an army joins another one. It asks for the player and for the room.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(StandingArmy.Own, 6)]
    [InlineData(StandingArmy.Ally, 1)]
    public void AnArmyThatCannotJoinAtTheEndOfItsMoveStandsBeside(StandingArmy standing, int standingCount)
    {
        using Board board = new(isTactical: false);
        board.Prepare([.. Enumerable.Range(0, count: 5).Select(_ => board.NewUnit("Human Swordsman"))], defenders: [.. Enumerable.Range(0, count: standingCount).Select(_ => board.NewUnit("Human Archer"))]);
        PlayerId standingPlayer = standing == StandingArmy.Own ? PlayerId.Player1 : PlayerId.Player3;
        Assert.Single(board.ArmiesOn(board.Target)).Army.SetPlayer(standingPlayer);
        ArmyHexSprite arriving = Assert.Single(board.ArmiesOn(board.From));
        MovePath path = [];
        _ = path.AddMapCoordinate(board.Target.X, board.Target.Y, mapLevel: board.Target.MapLevel);
        _ = path.AddMapCoordinate(board.From.X, board.From.Y, mapLevel: board.From.MapLevel);
        MoveArmyTokenEvent move = ArmyHexSprite.CreateArmyMoveTokenEvent(arriving, selection: 255, path: path, action: MoveAction.Normal, mode: ArmyMoveModes.None)!;
        board.Map.SynchronizeBegin();
        _ = arriving.MoveTo(board.Field(board.Target), moveCost: 0);
        Assert.Equal(2, board.ArmiesOn(board.Target).Count);
        move.FinishMove();
        board.Map.SynchronizeEnd();
        _ = move.Release();
        output.WriteLine(board.Describe());
        Army stands = Assert.Single(board.ArmiesOn(board.Target)).Army;
        Assert.Equal(standingPlayer, stands.Player);
        Assert.Equal(standingCount, stands.Units.Count);
        Army beside = Assert.Single(board.FieldsBeside(board.Target).SelectMany(board.ArmiesOn)).Army;
        Assert.Equal(PlayerId.Player1, beside.Player);
        Assert.Equal(5, beside.Units.Count);
    }

    public enum StandingArmy
    {
        Own,
        Ally,
    }

    // A part of an army goes through the gate to a hex where an army of the same player stands.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(0b011, false)]
    [InlineData(0b111, false)]
    [InlineData(0b011, true)]
    public void TownGateJoinsTheArmyAtTheTarget(int selection, bool emulatesOriginalBugs)
    {
        using Board board = new(isTactical: false);
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        Hero hero = board.TakeHero();
        board.Prepare([hero, board.NewUnit("Human Swordsman"), board.NewUnit("Human Swordsman")], defenders: [board.NewUnit("Human Archer")]);
        ArmyHexSprite source = Assert.Single(board.ArmiesOn(board.From));
        Assert.Single(board.ArmiesOn(board.Target)).Army.SetPlayer(PlayerId.Player1);
        TownGate gate = board.Map.GetEngine().GamePack.SpellControl.GetSpell<TownGate>(SpellId.TownGate);
        Assert.True(gate.ValidTeleportLocation(source, selection, board.Target.X, board.Target.Y, mapLevel: board.Target.MapLevel));
        using TownGateTokenEvent token = gate.CreateTokenEvent();
        token.ArmyId = source.Army.CreateId(selection);
        token.TeleportLocation = board.Target;
        board.Map.SynchronizeBegin();
        _ = typeof(TownGate).GetMethod("ExecuteTokenEvent", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(gate, parameters: [token, hero, 0]);
        board.Map.SynchronizeEnd();
        output.WriteLine(board.Describe());
        int movedCount = int.PopCount(selection);
        int leftCount = board.ArmiesOn(board.From).Sum(static army => army.Army.Units.Count);
        Assert.Equal(3 - movedCount, leftCount);
        // The original loses the units that went through the gate.
        Assert.Equal(emulatesOriginalBugs ? 1 : 1 + movedCount, Assert.Single(board.ArmiesOn(board.Target)).Army.Units.Count);
    }

    // An army crosses the hex of an ally. The message of the ground shows the army that it hurts and not its neighbour.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void AMessageOfDamageShowsTheArmyThatIsHurt(bool isFire)
    {
        using Board board = new(isTactical: false);
        // The own army has one unit and the army of the ally two.
        board.Prepare([board.NewUnit(IsHurt)], defenders: [board.NewUnit(IsHurt), board.NewUnit(IsHurt)]);
        PlayerId ally = PlayerId.Player3;
        Assert.Single(board.ArmiesOn(board.Target)).Army.SetPlayer(ally);
        UnholyGround ground = board.Map.GetEngine().GamePack.MapObjectResourceList.FindChild<UnholyGround.Resource>(UnholyGround.Resource.ClassId)!.CreateResourceUser<UnholyGround>();
        // Beside the armies, so that only the calls below hurt them. The spell clears the hex first too.
        Assert.Contains(board.FieldsBeside(board.Target).Where(place => place != board.From), place =>
        {
            board.Map.ClearTerrain(place.X, place.Y, L: place.MapLevel, radius: 0, terrainType: -1);
            return board.Map.PlaceHex(ground, place.X, place.Y, L: place.MapLevel);
        });
        _ = Assert.Single(board.ArmiesOn(board.From)).MoveTo(board.Field(board.Target), moveCost: 0);
        Assert.Equal(2, board.ArmiesOn(board.Target).Count);
        EventLogbook book = board.Map.Players.GetPlayers(PlayerId.Player1).EventLogbook;
        List<(PlayerId? Player, int Count)> shown = [];
        List<ArmyHexSprite> armies = [.. board.ArmiesOn(board.Target).OrderBy(static army => army.Army.Units.Count)];
        foreach (ArmyHexSprite army in armies)
        {
            int count = book.GetCount();
            for (int i = 0; i < 200 && book.GetCount() == count; i++)
            {
                foreach (Troop unit in army.Army.Units)
                {
                    unit.SetHitPoints((sbyte)unit.GetHits());
                }

                // The map has random numbers and takes messages only in such a block.
                board.Map.SynchronizeBegin();
                if (isFire)
                {
                    army.Army.TriggerFireDamage();
                }
                else
                {
                    ground.TriggerArmyDamage(army);
                }

                board.Map.SynchronizeEnd();
            }

            ArmyEventLog log = Assert.IsType<ArmyEventLog>(book[book.GetCount() - 1]);
            shown.Add((log.Player, log.ArmyView.Units.Count));
            output.WriteLine($"{army.Army.Units.Count} units of player {army.Army.Player} are hurt, the message shows {log.ArmyView.Units.Count} units of player {log.Player}");
        }

        Assert.Equal([(PlayerId.Player1, 1), (ally, 2)], shown);

        // Unholy ground hurts good units that walk. One roll takes up to 4 hit points, so the unit lives.
        static bool IsHurt(Unit unit) => unit.GetHits() > 4 && unit.GetAlignment() != Alignment.Unaligned && AlignmentTables.PureGoodAlignments.Contains(unit.GetAlignment().ToFlag()) && !unit.GetAbilityEnabled(AbilityId.Flying) && !unit.GetTransporter() && !unit.GetImmunityTypes().Contains(DamageTypes.Fire) && !unit.GetImmunityTypes().Contains(DamageTypes.Death) && unit.GetMoveTypes() == MoveTypes.Walking;
    }

    // The test before the join counts places only, so the army on land refuses the ship. The ship leaves the game,
    // and the log says so.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void AUnitThatAnArmyRefusesIsInTheLog(bool isSelection)
    {
        using Board board = new(isTactical: false);
        board.Prepare([board.NewUnit("Human Swordsman")], defenders: [board.NewUnit("Human Archer")]);
        Army army = Assert.Single(board.ArmiesOn(board.From)).Army;
        Unit ship = board.NewUnit(unit => unit.GetTransporter() && !CanStand(board, unit));
        ArmyHexSprite source = new(null) { Holder = board.Map.GetEngine() };
        source.Army.SetPlayer(PlayerId.Player1);
        Assert.True(source.Army.AddUnit(ship));
        string name = ship.GetName();
        int unitId = ship.UnitId;
        List<string> warnings = ReadWarnings(() => _ = isSelection ? army.AddUnitSelection(source.Army.Units, selection: 255) == AddUnitsResult.Ok : army.AddUnits(source.Army.Units));
        AssertNames(Assert.Single(warnings), name: name, unitId: unitId, unitCount: 1, place: board.From);
        _ = Assert.Single(army.Units);
    }

    private static bool CanStand(Board board, Unit unit)
    {
        MapField field = board.Field(board.From);
        return unit.ValidTerrain(terrainType: field.TerrainNumber, overlayType: field.OverlayType.ToOriginal());
    }

    // The list of the join has a unit of the water behind the ship.
    [InstalledManifestFact(playedSave: true)]
    public void EveryUnitThatAnArmyRefusesIsInTheLog()
    {
        using Board board = new(isTactical: false);
        board.Prepare([board.NewUnit("Human Swordsman")], defenders: [board.NewUnit("Human Archer")]);
        Army army = Assert.Single(board.ArmiesOn(board.From)).Army;
        Unit swimmer = board.NewUnit(unit => !unit.GetTransporter() && !CanStand(board, unit));
        Unit ship = board.NewUnit(unit => unit.GetTransporter() && !CanStand(board, unit));
        ArmyHexSprite source = new(null) { Holder = board.Map.GetEngine() };
        source.Army.SetPlayer(PlayerId.Player1);
        Assert.True(source.Army.AddUnit(ship));
        Assert.True(source.Army.AddUnit(swimmer));
        string[] names = [ship.GetName(), swimmer.GetName()];
        List<string> warnings = ReadWarnings(() => _ = army.AddUnitSelection(source.Army.Units, selection: 255));
        output.WriteLine($"{string.Join(", ", values: names)} join, the army has {string.Join(", ", values: army.Units.Select(static unit => unit.GetName()))}");
        Assert.Equal(2, warnings.Count);
        Assert.Contains(names[0], warnings[0], comparisonType: StringComparison.Ordinal);
        Assert.Contains(names[1], warnings[1], comparisonType: StringComparison.Ordinal);
        _ = Assert.Single(army.Units);
    }

    // No order brings two armies of eleven units on the hex of an attack. The test does.
    [InstalledManifestFact(playedSave: true)]
    public void AUnitThatAnAttackerRefusesIsInTheLog()
    {
        using Board board = new(isTactical: false);
        board.Prepare([.. Enumerable.Range(0, count: 5).Select(_ => board.NewUnit("Human Swordsman"))], defenders: [.. Enumerable.Range(0, count: 6).Select(_ => board.NewUnit("Human Archer"))]);
        ArmyHexSprite other = Assert.Single(board.ArmiesOn(board.Target));
        other.Army.SetPlayer(PlayerId.Player1);
        _ = other.MoveTo(board.Field(board.From), moveCost: 0);
        _ = board.Place(PlayerId.Player2, location: board.Target, units: [board.NewUnit("Human Archer")]);
        List<string> warnings = ReadWarnings(() => output.WriteLine(board.AttackAtOnce()));
        Assert.Equal(3, warnings.Count);
        Assert.All(warnings, static warning => Assert.Contains("Human ", warning, comparisonType: StringComparison.Ordinal));
    }

    private void AssertNames(string warning, string name, int unitId, int unitCount, MapCoordinate place)
    {
        Assert.Contains(name, warning, comparisonType: StringComparison.Ordinal);
        Assert.Contains($"#{unitId}", warning, comparisonType: StringComparison.Ordinal);
        Assert.Contains($"army of {unitCount} units", warning, comparisonType: StringComparison.Ordinal);
        Assert.Contains("player 1", warning, comparisonType: StringComparison.Ordinal);
        Assert.Contains($"{place.X},{place.Y} level {place.MapLevel}", warning, comparisonType: StringComparison.Ordinal);
    }

    private List<string> ReadWarnings(Action action)
    {
        TokenEventFailureTests.ErrorList logs = new(LogLevel.Warning);
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.AddProvider(logs));
        using (RtlHost.IsolateLoggerFactory(factory))
        {
            action();
        }

        foreach (TokenEventFailureTests.ErrorList.Entry entry in logs.Entries)
        {
            output.WriteLine($"{entry.Level} {entry.EventId}: {entry.Message}");
        }

        return [.. logs.Entries.Where(static entry => entry.EventId == 35523).Select(static entry => entry.Message)];
    }

    private static bool IsSeducer(Unit unit) => unit.GetAbilityEnabled(AbilityId.Seduce);

    // The seed decides whether a defender changes sides. The result is the price of the way to From.
    private int AttackUntilTaken(Board board, int attackerCount, bool isFromStart = false)
    {
        for (int seed = 1; seed <= 40; seed++)
        {
            board.Prepare([.. Enumerable.Range(0, count: attackerCount).Select(_ => board.NewUnit(IsSeducer))], defenders: [board.NewUnit("Human Swordsman"), board.NewUnit("Human Swordsman")]);
            int moveCost = isFromStart ? board.StartBehind() : 0;
            string result = board.Attack(seed, moveCost);
            output.WriteLine($"seed {seed}: {result}");
            List<Troop> units = [.. new[] { board.From, board.Target }.SelectMany(board.ArmiesOn).Where(static army => army.Army.Player == PlayerId.Player1).SelectMany(static army => army.Army.Units)];
            if (units.Exists(static unit => unit.GetName() == "Human Swordsman") && units.Count(static unit => unit.GetName() != "Human Swordsman") == attackerCount)
            {
                return moveCost;
            }
        }

        throw new InvalidOperationException("No defender changed sides.");
    }

    internal static Unit NewUnit(StrategicMap map, string name)
    {
        UnitResourceList resources = map.GetEngine().GamePack.UnitResources;
        for (int i = 0; i < resources.Count; i++)
        {
            if (resources.GetUnitResource(i) is { } resource)
            {
                Unit unit = new(null) { Holder = map.GetEngine() };
                unit.SetUnitResource(resource);
                if (unit.GetName() == name)
                {
                    return unit;
                }
            }
        }

        throw new InvalidOperationException($"The game has no unit named {name}.");
    }

    internal sealed class Board : IDisposable
    {
        private ArmyHexSprite? _attacker;
        private readonly SiegeBattleTests.Siege _siege = new();
        private readonly bool _wasSuppressingAI = HeadlessHooks.SuppressAI;

        public Board(bool isTactical, TerrainType? ground = null)
        {
            HeadlessHooks.Tactical = isTactical;
            HeadlessHooks.SuppressAI = !isTactical;
            Map = _siege.Map;
            (From, Target) = FindOpenPair(Map, ground: ground ?? TerrainType.Grass);
            foreach (PlayerId player in new[] { PlayerId.Player1, PlayerId.Player2 })
            {
                Map.Players.GetPlayers(player).Status = PlayerStatus.Playing;
            }

            Map.Players.SetDiplomaticRelation(PlayerId.Player1, otherPlayer: PlayerId.Player2, relation: DiplomaticRelation.War);
            Map.VictoryMode = 0;
            Map.ConnectionType = PlayerConnectionType.Local;
            Map.RequestCombatType = true;
            Map.SeatedPlayer = PlayerId.Player1;
            Map.GetEngine().Registry.SetCombatResolveMode(GameSettings.CombatResolveMode.AlwaysFastBattle);
        }

        public StrategicMap Map { get; private set; }

        public MapCoordinate From { get; }

        public MapCoordinate Target { get; }

        // The hex behind From, for an attack with a way.
        public MapCoordinate Start => From with { Y = (sbyte)(From.Y + 1) };

        // The hex on the other side of the target.
        public MapCoordinate Behind => Target with { Y = (sbyte)(Target.Y - 1) };

        public void Dispose()
        {
            HeadlessHooks.SuppressAI = _wasSuppressingAI;
            _siege.Dispose();
        }

        public MapField Field(MapCoordinate location) => Map.MapContainer.GetField(location.X, location.Y, location.MapLevel);

        public List<ArmyHexSprite> ArmiesOn(MapCoordinate location)
        {
            MapField field = Field(location);
            return [.. field.HexSpriteList.OfType<ArmyHexSprite>().Where(army => army.Owner == field).Distinct()];
        }

        public IEnumerable<MapCoordinate> FieldsBeside(MapCoordinate location)
        {
            for (int direction = 1; direction <= 6; direction++)
            {
                int x = 0;
                int y = 0;
                HexGeometry.CenterHexNumberToHex(location.X, location.Y, hexNumber: direction, ref x, ref y);
                yield return new MapCoordinate((sbyte)x, (sbyte)y, location.MapLevel);
            }
        }

        public string Describe()
        {
            return $"from [{Join(From)}] target [{Join(Target)}]";

            string Join(MapCoordinate location) => string.Join(" + ", values: ArmiesOn(location).Select(static army => $"player {army.Army.Player} {string.Join(",", values: army.Army.Units.Select(static unit => unit.GetName()))} mode {army.Army.Mode}"));
        }

        // Player 1 with the attackers beside player 2 with the defenders, and nobody else beside them.
        public void Prepare(IReadOnlyList<Troop> attackers, IReadOnlyList<Troop> defenders)
        {
            foreach (ArmyHexSprite army in new[] { From, Target }.Concat(FieldsBeside(Target)).SelectMany(ArmiesOn).Distinct().ToList())
            {
                army.Army.Kill(255);
            }

            _attacker = Place(PlayerId.Player1, location: From, units: attackers);
            _ = Place(PlayerId.Player2, location: Target, units: defenders);
        }

        // An army of player 3, an ally of player 1, beside the hex of the battle.
        public void PlaceAlly(IReadOnlyList<Troop> units)
        {
            Map.Players.GetPlayers(PlayerId.Player3).Status = PlayerStatus.Playing;
            Map.Players.SetDiplomaticRelation(PlayerId.Player3, otherPlayer: PlayerId.Player1, relation: DiplomaticRelation.Alliance);
            Map.Players.SetDiplomaticRelation(PlayerId.Player3, otherPlayer: PlayerId.Player2, relation: DiplomaticRelation.War);
            _ = Place(PlayerId.Player3, location: Behind, units: units);
        }

        // Puts the attacker one hex back and gives the price of the step to From.
        public int StartBehind()
        {
            ArmyHexSprite attacker = _attacker ?? throw new InvalidOperationException("No army is placed.");
            _ = attacker.MoveTo(Field(Start), moveCost: 0);
            MoveControlSettings settings = new(null) { Holder = Map, MovePointsMax = 100 };
            settings.SetupArmy(attacker, selection: 255);
            settings.Mode |= MoveModes.AI;
            Map.MoveControl.ProcessMove(settings);
            return settings.GetMovePoints(From.X, From.Y, From.MapLevel);
        }

        // A cost makes the attacker come over From. The step to Target has the same price.
        public string Attack(int seed, int moveCost = 0, Action<Battle>? beforeBattleFrames = null)
        {
            ArmyHexSprite attacker = _attacker ?? throw new InvalidOperationException("No army is placed.");
            MovePath path = [];
            _ = path.Add(new PathStep(Location: Target, MoveCost: (sbyte)moveCost));
            _ = path.Add(new PathStep(Location: From, MoveCost: (sbyte)moveCost));
            if (moveCost != 0)
            {
                _ = path.AddMapCoordinate(Start.X, Start.Y, mapLevel: Start.MapLevel);
            }

            Map.DefendersSeed = seed;
            ArmyCombatMoveTokenEvent move = ArmyHexSprite.CreateArmyCombatMoveTokenEvent(attacker, selection: 255, path: path, mode: ArmyMoveModes.None)!;
            try
            {
                return $"{Run(move, beforeBattleFrames: beforeBattleFrames)} frames, {Describe()}";
            }
            finally
            {
                _ = move.Release();
            }
        }

        // The battle without the test of the order.
        public string AttackAtOnce()
        {
            ArmyHexSprite attacker = _attacker ?? throw new InvalidOperationException("No army is placed.");
            MovePath path = [];
            _ = path.AddMapCoordinate(Target.X, Target.Y, mapLevel: Target.MapLevel);
            _ = path.AddMapCoordinate(From.X, From.Y, mapLevel: From.MapLevel);
            ArmyCombatMoveTokenEvent move = ArmyHexSprite.CreateArmyCombatMoveTokenEvent(attacker, selection: 255, path: path, mode: ArmyMoveModes.None)!;
            MemberNames.Field(typeof(ArmyCombatMoveTokenEvent), name: "_combatType")!.SetValue(move, value: CombatType.Fast);
            Map.SynchronizeBegin();
            move.ExecuteCombat();
            Map.SynchronizeEnd();
            _ = move.Release();
            return Describe();
        }

        // The event in the queue of player 1, as after a click on the map. The action runs once, when the
        // battlefield is there and none of its frames ran.
        public int Run(TokenEvent tokenEvent, Action<Battle>? beforeBattleFrames = null)
        {
            Map.CurrentPlayer = PlayerId.Player1;
            Map.TokenManager.TokenExecutor.ActivateTokenControl(PlayerIdExtensions.ToOriginal(PlayerId.Player1));
            Map.TokenManager.GetTokenControl(PlayerId.Player1).AddEvent(tokenEvent);
            int frames = 0;
            for (; frames < 30_000 && (frames < 200 || Map.CombatMap is not null || !Map.TokenManager.PlayerReady(PlayerId.Player1)); frames++)
            {
                Map.NewFrame();
                if (beforeBattleFrames is not null && Map is { CombatMap: not null, Combat: { } battle })
                {
                    beforeBattleFrames(battle);
                    beforeBattleFrames = null;
                }
            }

            return frames;
        }

        public void SaveAndLoad()
        {
            GameEngine engine = Map.GetEngine();
            string saved = Path.Combine(InstalledSave.Root, "Save", $"hex682{FileBoundary.WriteExtension(DocumentKind.Save)}");
            engine.SaveHsm(saved, progress: null, profile: GameProfile.WorldMap);
            engine.LoadHsm(saved, edit: false, progress: null!, profile: GameProfile.WorldMap);
            Map = (StrategicMap)engine.HexSpriteMap!;
            Map.Activate();
        }

        // A hero of the save that waits for an offer.
        public Hero TakeHero()
        {
            Hero hero = Enumerable.Range(0, count: Map.HeroControl.GetCount()).Select(index => Map.HeroControl[index]).First(static hero => hero is not Leader && hero.Owner is null && !hero.HeroStatus.Contains(HeroStatuses.Died));
            hero.UpdateSettings();
            hero.SetHitPoints((sbyte)hero.GetHits());
            return hero;
        }

        public Unit NewUnit(string name) => OneArmyPerHex682Tests.NewUnit(Map, name);

        public Unit NewUnit(Func<Unit, bool> isWanted) => _siege.NewUnit(isWanted, preference: static (first, second) => second.GetHits() - first.GetHits());

        public ArmyHexSprite Place(PlayerId player, MapCoordinate location, IReadOnlyList<Troop> units)
        {
            ArmyHexSprite sprite = new(null) { Holder = Map.GetEngine() };
            sprite.Army.SetPlayer(player);
            foreach (Troop unit in units)
            {
                Assert.True(sprite.Army.AddUnit(unit));
                unit.SetMovePoints(unit.Moves);
            }

            Assert.True(Map.PlaceHex(sprite, location.X, location.Y, L: location.MapLevel));
            return sprite;
        }

        // Two neighbouring hexes of the ground with no army and no structure near them.
        private static (MapCoordinate From, MapCoordinate Target) FindOpenPair(StrategicMap map, TerrainType ground)
        {
            MapLevel level = map.MapContainer.GetMapLevel(0);
            for (int y = 8; y < level.Height - 8; y++)
            {
                for (int x = 8; x < level.Width - 8; x++)
                {
                    bool isOpen = true;
                    for (int dy = -3; dy <= 3 && isOpen; dy++)
                    {
                        for (int dx = -3; dx <= 3 && isOpen; dx++)
                        {
                            MapField field = level.GetField(x + dx, y + dy);
                            isOpen = field.GetArmyHexSprite() is null && field.GetPlayer() is null && field.TryGetTerrain(out TerrainType terrain) && terrain == ground && field.FindNoneTransparentHexSprite<Structure>() is null;
                        }
                    }

                    if (isOpen)
                    {
                        return (new MapCoordinate((sbyte)x, (sbyte)y, 0), new MapCoordinate((sbyte)x, (sbyte)(y - 1), 0));
                    }
                }
            }

            throw new InvalidOperationException("The map has no open pair.");
        }
    }
}
