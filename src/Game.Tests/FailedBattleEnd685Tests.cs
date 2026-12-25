using System.Globalization;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Invariants;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;
using NetworkWorld = Aow.Game.Tests.NetworkTroopHoldTests.NetworkWorld;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 685, docs/specs/deviations.md section 260: a battle fails with an exception at any place, once or again and
/// again. Every living unit is in an army of its player on the map, a dead unit stays dead, no item is lost, no hex has
/// two armies or an empty one, every lock is back, the player sees one failure at most, and the next battle runs.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class FailedBattleEnd685Tests(ITestOutputHelper output)
{
    private const int FirstItemId = 900_001;

    // One unit of one side fails at each question that a quick battle of two small armies asks it.
    [Theory]
    [InlineData(true, FailureMode.Once, false)]
    [InlineData(true, FailureMode.SameQuestion, false)]
    [InlineData(true, FailureMode.EveryQuestion, false)]
    [InlineData(false, FailureMode.Once, false)]
    [InlineData(false, FailureMode.SameQuestion, false)]
    [InlineData(false, FailureMode.EveryQuestion, false)]
    [InlineData(true, FailureMode.Once, true)]
    [InlineData(true, FailureMode.SameQuestion, true)]
    [InlineData(true, FailureMode.EveryQuestion, true)]
    [InlineData(false, FailureMode.Once, true)]
    [InlineData(false, FailureMode.SameQuestion, true)]
    [InlineData(false, FailureMode.EveryQuestion, true)]
    public void AFailureAnywhereInAQuickBattleLosesNoUnit(bool isAttackerFailing, FailureMode mode, bool hasDeadUnit)
    {
        FailurePlan calm = new(mode, From: int.MaxValue);
        AssertNone(RunSmallBattle(calm, isAttackerFailing: isAttackerFailing, hasDeadUnit: hasDeadUnit));
        Assert.InRange(calm.QuestionCount, low: 10, high: 250);
        List<string> broken = [];
        for (int from = 0; from < calm.QuestionCount; from++)
        {
            FailurePlan plan = new(mode, From: from);
            List<string> problems = RunSmallBattle(plan, isAttackerFailing: isAttackerFailing, hasDeadUnit: hasDeadUnit);
            Assert.NotEmpty(plan.Failures);
            broken.AddRange(problems.Select(problem => $"question {from} ({plan.Failures[0]}): {problem}"));
        }

        output.WriteLine($"{calm.QuestionCount} questions, {broken.Count} problems");
        AssertNone(broken);
    }

    // The end of a real battle on the installed map: a hero with items, a unit of the enemy that changed sides, and
    // units that are dead before the failure.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false, FailureMode.Once)]
    [InlineData(false, FailureMode.SameQuestion)]
    [InlineData(false, FailureMode.EveryQuestion)]
    [InlineData(true, FailureMode.Once)]
    [InlineData(true, FailureMode.SameQuestion)]
    [InlineData(true, FailureMode.EveryQuestion)]
    public void AFailureAtTheEndOfABattleOnTheMapLosesNothing(bool isTactical, FailureMode mode)
    {
        using OneArmyPerHex682Tests.Board board = new(isTactical);
        FailurePlan calm = new(mode, From: int.MaxValue) { IsEndOnly = true, IsOnBattlefield = isTactical };
        AssertNone(RunMapBattle(board, plan: calm));
        Assert.InRange(calm.QuestionCount, low: 3, high: 200);
        List<string> broken = [];
        for (int from = 0; from < calm.QuestionCount; from++)
        {
            FailurePlan plan = new(mode, From: from) { IsEndOnly = true, IsOnBattlefield = isTactical };
            List<string> problems = RunMapBattle(board, plan);
            Assert.NotEmpty(plan.Failures);
            broken.AddRange(problems.Select(problem => $"question {from} ({plan.Failures[0]}): {problem}"));
        }

        output.WriteLine($"{calm.QuestionCount} questions, {broken.Count} problems");
        AssertNone(broken);
    }

    // Animate Dead and Recall Spirit raise a unit for one battle, and Decay ends its unit after the battle. Such a unit
    // never stays on the map, whatever fails.
    [Theory]
    [InlineData(false, FailureMode.Once)]
    [InlineData(false, FailureMode.ThreeTimes)]
    [InlineData(true, FailureMode.Once)]
    [InlineData(true, FailureMode.ThreeTimes)]
    public void AUnitOfOneBattleDoesNotStay(bool hasDecay, FailureMode mode)
    {
        FailurePlan calm = new(mode, From: int.MaxValue) { IsAfterFightOnly = true };
        AssertNone(RunBattleOfOneUnit(calm, hasDecay: hasDecay));
        Assert.InRange(calm.QuestionCount, low: 5, high: 250);
        List<string> broken = [];
        for (int from = 0; from < calm.QuestionCount; from++)
        {
            FailurePlan plan = new(mode, From: from) { IsAfterFightOnly = true };
            List<string> problems = RunBattleOfOneUnit(plan, hasDecay: hasDecay);
            broken.AddRange(problems.Select(problem => $"question {from} ({plan.Failures[0]}): {problem}"));
        }

        output.WriteLine($"{calm.QuestionCount} questions, {broken.Count} problems");
        AssertNone(broken);
    }

    // A player whose leader dies at the end of the battle is out of the game: Decay ends the leader after the battle, or
    // the death of the leader failed in the fight and fails again.
    [Theory]
    [InlineData(true, FailureMode.Once)]
    [InlineData(false, FailureMode.Once)]
    [InlineData(false, FailureMode.Twice)]
    public void ALeaderThatDiesAtTheEndEndsTheGameOfItsPlayer(bool hasDecay, FailureMode mode)
    {
        FailurePlan calm = new(mode, From: int.MaxValue) { IsAfterFightOnly = true };
        AssertNone(RunBattleOfALeader(calm, hasDecay: hasDecay));
        Assert.InRange(calm.QuestionCount, low: 5, high: 500);
        List<string> broken = [];
        for (int from = 0; from < calm.QuestionCount; from++)
        {
            FailurePlan plan = new(mode, From: from) { IsAfterFightOnly = true };
            List<string> problems = RunBattleOfALeader(plan, hasDecay: hasDecay);
            broken.AddRange(problems.Select(problem => $"question {from} ({plan.Failures[0]}): {problem}"));
        }

        output.WriteLine($"{calm.QuestionCount} questions, {broken.Count} problems");
        AssertNone(broken);
    }

    // Nothing fails here. The original does not end the game of a player whose leader Decay ends after the battle.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void ALeaderThatDecayEndsAfterTheBattleEndsTheGameOfItsPlayer(bool isTactical, bool emulatesOriginalBugs)
    {
        using OneArmyPerHex682Tests.Board board = new(isTactical);
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        Leader leader = (Leader)BattleWindowCopies685Tests.NewVictim(board.Map, casualty: BattleWindowCopies685Tests.Casualty.Leader, player: PlayerId.Player2);
        leader.SetHitPoints((sbyte)leader.GetHits());
        _ = board.Map.GetEngine().GamePack.AbilityControl[AbilityId.Decay].Expand(leader);
        board.Prepare([board.NewUnit("Human Swordsman")], defenders: [leader, .. Enumerable.Range(0, count: 5).Select(_ => board.NewUnit("Red Dragon"))]);
        output.WriteLine(board.Attack(seed: 1));
        Assert.True(leader.HeroStatus.Contains(HeroStatuses.Died));
        Assert.Equal(emulatesOriginalBugs ? GameOverStatus.None : GameOverStatus.Lost, board.Map.Players.GetPlayers(PlayerId.Player2).GameOverStatus);
    }

    // The message of the assertion cuts the texts.
    private void AssertNone(List<string> problems)
    {
        problems.ForEach(output.WriteLine);
        Assert.Empty(problems);
    }

    private static List<string> RunSmallBattle(FailurePlan plan, bool isAttackerFailing, bool hasDeadUnit)
    {
        using NetworkWorld world = NewSmallWorld();
        StrategicMap map = world.Map;
        (Army attacker, Unit attackingUnit) = world.PlaceArmy(x: 2, y: 2, player: PlayerId.Player1);
        (Army defender, Unit defendingUnit) = world.PlaceArmy(x: 3, y: 2, player: PlayerId.Player2);
        Army failing = isAttackerFailing ? attacker : defender;
        FailingUnit unit = new(map, plan) { Holder = EngineFixture.Engine, UnitResource = attackingUnit.UnitResource, Player = failing.Player, UnitId = 9_000, MoraleValue = 50 };
        unit.SetHitPoints(16);
        unit.SetMovePoints(40);
        world.Join(failing, troop: unit);
        Unit enemy = isAttackerFailing ? defendingUnit : attackingUnit;
        Unit friend = isAttackerFailing ? attackingUnit : defendingUnit;
        plan.Fight = battle =>
        {
            if (hasDeadUnit)
            {
                FindUnit(battle, troop: enemy).DestroyObject();
            }
        };
        PlayerId failingPlayer = isAttackerFailing ? PlayerId.Player1 : PlayerId.Player2;
        PlayerId enemyPlayer = isAttackerFailing ? PlayerId.Player2 : PlayerId.Player1;
        List<string> problems = [];
        for (int battleCount = 1; battleCount <= 2 && problems.Count == 0; battleCount++)
        {
            MapCheck check = new(map, violations: []);
            TokenEventFailureTests.ErrorList errors = new(minimum: LogLevel.Debug);
            string? thrown;
            using (ILoggerFactory factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(errors)))
            using (RtlHost.IsolateLoggerFactory(factory))
            {
                thrown = AttackInSmallWorld(world);
            }

            plan.IsArmed = false;
            if (thrown is not null)
            {
                problems.Add($"battle {battleCount} threw {thrown}");
            }

            bool isEnemyDead = plan.HasFought && hasDeadUnit;
            problems.AddRange(check.Find([(unit, failingPlayer), (friend, failingPlayer), .. isEnemyDead ? Array.Empty<(Troop, PlayerId)>() : [(enemy, enemyPlayer)]], dead: isEnemyDead ? [enemy] : []));
            if (battleCount == 1)
            {
                problems.AddRange(FindReportProblems(errors, plan));
            }
            else if (errors.Entries.Find(static entry => entry.Error is not null) is { } entry)
            {
                problems.Add($"battle 2 logs {entry.Message} {entry.Error!.Message}");
            }

            if (isEnemyDead || world.Field(2, 2).GetArmyHexSprite() is null || world.Field(3, 2).GetArmyHexSprite() is null)
            {
                break;
            }
        }

        return problems;
    }

    private static List<string> RunBattleOfOneUnit(FailurePlan plan, bool hasDecay)
    {
        using NetworkWorld world = NewSmallWorld();
        (Army attacker, Unit attackingUnit) = world.PlaceArmy(x: 2, y: 2, player: PlayerId.Player1);
        (_, Unit defendingUnit) = world.PlaceArmy(x: 3, y: 2, player: PlayerId.Player2);
        FailingUnit unit = new(world.Map, plan) { Holder = EngineFixture.Engine, UnitResource = attackingUnit.UnitResource, Player = PlayerId.Player1, UnitId = 9_000, MoraleValue = 50 };
        unit.SetHitPoints(16);
        unit.SetMovePoints(40);
        world.Join(attacker, troop: unit);
        plan.Fight = _ => unit.OnlyAbility = hasDecay ? AbilityId.Decay : AbilityId.CombatResurrected;
        MapCheck check = new(world.Map, violations: []);
        string? thrown = AttackInSmallWorld(world);
        plan.IsArmed = false;
        Assert.True(plan.HasFought, userMessage: thrown);
        Assert.Null(plan.FightError);
        return [.. thrown is null ? Array.Empty<string>() : [$"the battle threw {thrown}"], .. check.Find([(attackingUnit, PlayerId.Player1), (defendingUnit, PlayerId.Player2)], dead: []), .. FindOnMap(world, troop: unit)];
    }

    private static List<string> RunBattleOfALeader(FailurePlan plan, bool hasDecay)
    {
        using NetworkWorld world = NewSmallWorld();
        (Army attacker, _) = world.PlaceArmy(x: 2, y: 2, player: PlayerId.Player1);
        _ = world.PlaceArmy(x: 3, y: 2, player: PlayerId.Player2);
        FailingLeader leader = new(world.Map, plan) { Holder = EngineFixture.Engine, Player = PlayerId.Player1, UnitId = 9_000, HeroName = "Leader 685", MoraleValue = 50 };
        leader.SetHeroResourceIndex(world.HeroResourceIndex);
        leader.SetLevel(1);
        leader.SetHitPoints(10);
        leader.SetMovePoints(40);
        world.Join(attacker, troop: leader);
        _ = world.Map.HeroControl.RegisterHero(leader);
        _ = world.Map.Players[PlayerId.Player1].Heroes.AddChild(leader);
        world.Map.Players[PlayerId.Player1].SetLeader(leader);
        Item item = new(null) { Holder = EngineFixture.Engine, ItemId = FirstItemId, Name = "Item of the leader" };
        item.SetArrayOwner(leader.Inventory, index: 0);
        // A game ends for a player only on a map that is active.
        world.Map.Status |= HexSpriteMapStatuses.Activated;
        plan.Fight = _ =>
        {
            if (hasDecay)
            {
                leader.OnlyAbility = AbilityId.Decay;
            }
            else
            {
                leader.SetHitPoints(0);
            }
        };
        List<string> problems = [];
        TokenEventFailureTests.ErrorList errors = new(minimum: LogLevel.Debug);
        string? thrown;
        using (ILoggerFactory factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(errors)))
        using (RtlHost.IsolateLoggerFactory(factory))
        {
            thrown = AttackInSmallWorld(world);
        }

        plan.IsArmed = false;
        Assert.True(plan.HasFought, userMessage: string.Join('\n', values: errors.Entries.Select(static entry => $"{entry.Message}: {entry.Error}")));
        Assert.Null(plan.FightError);
        if (thrown is not null)
        {
            problems.Add($"the battle threw {thrown}");
        }

        problems.AddRange(FindOnMap(world, troop: leader));
        if (!leader.HeroStatus.Contains(HeroStatuses.Died))
        {
            problems.Add("the leader is not dead");
        }

        if (world.Map.Players[PlayerId.Player1].GameOverStatus != GameOverStatus.Lost)
        {
            problems.Add($"the player without a leader has the state {world.Map.Players[PlayerId.Player1].GameOverStatus}");
        }

        if (world.Map.Combat is not null)
        {
            problems.Add("the battle is still on the map");
        }

        if (item.Owner is not ItemHSList)
        {
            problems.Add($"the item of the leader is in {item.Owner?.GetType().Name ?? "nothing"}");
        }

        return problems;
    }

    private static NetworkWorld NewSmallWorld()
    {
        NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1, currentPlayer: PlayerId.Player1);
        world.Map.VictoryMode = 2;
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);
        return world;
    }

    private static IEnumerable<string> FindOnMap(NetworkWorld world, Troop troop)
    {
        for (int y = 0; y < 5; y++)
        {
            for (int x = 0; x < 5; x++)
            {
                if (world.Field(x, y).HexSpriteList.OfType<ArmyHexSprite>().Any(army => army.Owner == world.Field(x, y) && army.ArmyOrNull is { } standing && standing.Units.Contains(troop)))
                {
                    yield return $"unit {troop.UnitId} stands on {x},{y}";
                }
            }
        }
    }

    // The log has the first failure of the unit, and the player sees one failure at most: the first one.
    private static IEnumerable<string> FindReportProblems(TokenEventFailureTests.ErrorList errors, FailurePlan plan)
    {
        if (plan.Failures.Count == 0)
        {
            yield break;
        }

        if (!errors.Entries.Exists(entry => entry.Error?.Message == plan.Failures[0]))
        {
            yield return $"the log does not have the first failure, it has {string.Join(" | ", values: errors.Entries.Where(static entry => entry.Error is not null).Select(static entry => $"{entry.Message}: {entry.Error!.Message}"))}";
        }

        List<TokenEventFailureTests.ErrorList.Entry> reported = errors.Entries.FindAll(static entry => entry.Message.StartsWith("Exception occured during", comparisonType: StringComparison.Ordinal));
        if (reported.Count > 1)
        {
            yield return $"the player sees {reported.Count} failures";
        }
        else if (reported.Count == 1 && !plan.Failures.Contains(reported[0].Error?.Message ?? ""))
        {
            yield return $"the player sees {reported[0].Error}";
        }
    }

    private static string? AttackInSmallWorld(NetworkWorld world)
    {
        MovePath path = [];
        _ = path.AddMapCoordinate(3, 2, mapLevel: 0);
        _ = path.AddMapCoordinate(2, 2, mapLevel: 0);
        ArmyCombatMoveTokenEvent move = new(null) { Holder = EngineFixture.Engine };
        Assert.True(move.Setup(world.Field(2, 2).GetArmyHexSprite()!, selection: 0xFF, path: path, mode: ArmyMoveModes.None));
        MemberNames.Field(typeof(ArmyCombatMoveTokenEvent), name: "_combatType")!.SetValue(move, value: CombatType.Fast);
        try
        {
            ExecuteResult result = ExecuteResult.Retry;
            for (int step = 0; step < 200 && result == ExecuteResult.Retry; step++)
            {
                result = world.Map.TokenManager.TokenExecutor.ExecuteTokenEvent(move);
            }

            return result == ExecuteResult.Retry ? "nothing and did not end" : null;
        }
        catch (Exception error)
        {
            return $"{error.GetType().Name}: {error.Message}";
        }
        finally
        {
            _ = move.Release();
        }
    }

    private static List<string> RunMapBattle(OneArmyPerHex682Tests.Board board, FailurePlan plan)
    {
        StrategicMap map = board.Map;
        FailingUnit unit = new(map, plan) { Holder = map.GetEngine(), IsRealUnit = true };
        unit.SetUnitResource(board.NewUnit("Red Dragon").UnitResource);
        Hero living = NewHero(board);
        Hero dying = NewHero(board);
        Unit dragon = board.NewUnit("Red Dragon");
        Unit taken = board.NewUnit("Red Dragon");
        Unit killed = board.NewUnit("Human Swordsman");
        Item[] kept = GiveItems(board, hero: living, firstItemId: FirstItemId);
        Item[] dropped = GiveItems(board, hero: dying, firstItemId: FirstItemId + 10);
        board.Prepare([unit, living, dying, dragon], defenders: [taken, killed]);
        plan.Fight = battle =>
        {
            CombatUnit source = FindUnit(battle, troop: dragon);
            FindUnit(battle, troop: dying).DestroyObject();
            FindUnit(battle, troop: taken).SetCombatPlayer((byte)source.CombatPlayer);
            FindUnit(battle, troop: killed).DestroyObject();
        };
        MapCheck check = new(map, violations: InvariantChecks.Check(InvariantWorld.Of(map)));
        TokenEventFailureTests.ErrorList errors = new(minimum: LogLevel.Debug);
        List<string> problems = [];
        using (ILoggerFactory factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(errors)))
        using (RtlHost.IsolateLoggerFactory(factory))
        {
            try
            {
                _ = board.Attack(seed: 1, beforeBattleFrames: battle =>
                {
                    plan.RunFight(battle);
                    battle.CheckTerminate();
                });
            }
            catch (Exception error)
            {
                problems.Add($"the battle threw {error.GetType().Name}: {error.Message}");
            }
        }

        plan.IsArmed = false;
        if (!plan.HasFought)
        {
            problems.Add("there was no fight");
        }

        problems.AddRange(FindReportProblems(errors, plan));
        problems.AddRange(check.Find([(unit, PlayerId.Player1), (living, PlayerId.Player1), (dragon, PlayerId.Player1), (taken, PlayerId.Player1)], dead: [dying, killed]));
        problems.AddRange(kept.Where(item => item.Owner is null || (item.Owner != living.HeroItems && item.Owner != living.Inventory)).Select(static item => $"the living hero lost {item.Name}"));
        ItemHexSprite? ground = board.Field(board.Target).FindOwnedChild<ItemHexSprite>(ItemHexSprite.ClassId);
        problems.AddRange(dropped.Where(item => ground?.Items is not { } items || item.Owner != items).Select(static item => $"{item.Name} of the dead hero is not on the hex"));
        ground?.Dispose();
        return problems;
    }

    // The heroes of the save are few, and each battle takes two.
    private static Hero NewHero(OneArmyPerHex682Tests.Board board)
    {
        Hero hero = new(null) { Holder = board.Map.GetEngine(), HeroName = "Hero 685" };
        hero.SetHeroResourceIndex(0);
        hero.SetLevel(5);
        hero.UpdateSettings();
        hero.SetHitPoints((sbyte)hero.GetHits());
        // A hero is active before it has a player. That also puts it on the hero list of the map.
        hero.Activate();
        return hero;
    }

    // One item in the hand and one in the pack.
    private static Item[] GiveItems(OneArmyPerHex682Tests.Board board, Hero hero, int firstItemId)
    {
        Item[] items = [.. Enumerable.Range(0, count: 2).Select(index => new Item(null) { Holder = board.Map.GetEngine(), ItemId = firstItemId + index, Name = $"Carried {firstItemId + index}" })];
        Assert.True(hero.AutoPlaceItem(items[0]));
        items[1].SetArrayOwner(hero.Inventory, index: 0);
        return items;
    }

    private static CombatUnit FindUnit(Battle battle, Troop troop)
        => Enumerable.Range(0, count: battle.CombatData.GetCount()).Select(battle.CombatData.GetObjects).OfType<CombatUnit>().Single(unit => unit.TroopOrNull == troop);

    public enum FailureMode
    {
        /// <summary>The unit fails once.</summary>
        Once,

        /// <summary>The unit fails at two questions in a row.</summary>
        Twice,

        /// <summary>The unit fails at three questions in a row. The end of a battle places a unit in three rounds.</summary>
        ThreeTimes,

        /// <summary>The unit fails each time that it is asked the same question.</summary>
        SameQuestion,

        /// <summary>The unit fails at every question from the first failure on.</summary>
        EveryQuestion,
    }

    /// <summary>What has to hold on the map after a battle. The locks are the ones from before the battle.</summary>
    private sealed class MapCheck(StrategicMap map, IReadOnlyList<InvariantViolation> violations)
    {
        private readonly string _locks = ReadLocks(map);
        private readonly HashSet<string> _violations = [.. violations.Select(static violation => violation.Key)];

        internal List<string> Find(IReadOnlyList<(Troop Troop, PlayerId Player)> living, IReadOnlyList<Troop> dead)
        {
            List<string> problems = [];
            if (map.Combat is not null || map.CombatMap is not null)
            {
                problems.Add("the battle is still on the map");
            }

            List<ArmyHexSprite> armies = [];
            foreach (MapField field in Fields())
            {
                List<ArmyHexSprite> standing = [.. field.HexSpriteList.OfType<ArmyHexSprite>().Where(army => army.Owner == field).Distinct()];
                armies.AddRange(standing);
                if (standing.Count > 1)
                {
                    problems.Add($"{standing.Count} armies stand on {field.HexX},{field.HexY}");
                }
            }

            foreach (Army army in armies.Select(static army => army.Army))
            {
                string name = string.Create(CultureInfo.InvariantCulture, handler: $"the army on {army.Location.X},{army.Location.Y}");
                if (army.Units.Count == 0)
                {
                    problems.Add($"{name} is empty");
                }

                if (army.UpdateCount != 0)
                {
                    problems.Add($"{name} keeps {army.UpdateCount} update locks");
                }

                if (army.Mode.Contains(ArmyModes.Moving) || army.Mode.Contains(ArmyModes.DisableTerrainValidation))
                {
                    problems.Add($"{name} has the mode {army.Mode}");
                }
            }

            foreach ((Troop troop, PlayerId player) in living)
            {
                List<Army> holders = [.. armies.Select(static army => army.Army).Where(army => army.Units.Contains(troop))];
                int entryCount = holders.Sum(army => army.Units.Count(unit => unit == troop));
                if (entryCount != 1 || troop.Owner != holders[0] || troop.IsRetired || troop.Player != player || holders[0].Player != player)
                {
                    problems.Add($"unit {troop.UnitId} is {entryCount} times on the map, owner {troop.Owner?.GetType().Name ?? "none"}, player {troop.Player}, retired {troop.IsRetired}");
                }
            }

            problems.AddRange(dead.Where(troop => armies.Exists(army => army.Army.Units.Contains(troop)) || (troop is not Hero && !troop.IsRetired) || (troop is Hero hero && !hero.HeroStatus.Contains(HeroStatuses.Died))).Select(static troop => $"the dead unit {troop.UnitId} is there"));
            string locks = ReadLocks(map);
            if (locks != _locks)
            {
                problems.Add($"locks {locks}, before {_locks}");
            }

            problems.AddRange(InvariantChecks.Check(InvariantWorld.Of(map)).Where(violation => !_violations.Contains(violation.Key)).Select(static violation => violation.ToString()));
            return problems;
        }

        private IEnumerable<MapField> Fields()
        {
            MapContainer container = map.MapContainer;
            for (int level = 0; level < container.LevelCount; level++)
            {
                for (int y = 0; y < container.Height; y++)
                {
                    for (int x = 0; x < container.Width; x++)
                    {
                        yield return container.GetField(x, y, level);
                    }
                }
            }
        }

        // Not the lock of the event windows: it follows the windows that are open.
        private static string ReadLocks(StrategicMap map)
            => $"AI {map.AIExecutor.LockCount}, game over {Read(map, name: "_gameOverLockCount")}, synchronized {Read(map, name: "_synchronizeCount")}, relations {Read(map, name: "_relationsChangedLockCount")}, visibility {Read(map, name: "_updateVisibilityLockCount")}, hold {map.TokenManager.TokenExecutor.HoldTokenControl}";

        private static object? Read(StrategicMap map, string name) => MemberNames.Field(typeof(StrategicMap), name: name)!.GetValue(map);
    }

    /// <summary>Where and how often a unit fails, and what happened.</summary>
    private sealed record FailurePlan(FailureMode Mode, int From)
    {
        private string? _failingQuestion;
        private bool _isBusy;

        /// <summary>Counts the questions after the fight only.</summary>
        internal bool IsEndOnly { get; init; }

        /// <summary>Counts no question before the fight.</summary>
        internal bool IsAfterFightOnly { get; init; }

        /// <summary>The fight runs when the battlefield is there.</summary>
        internal bool IsOnBattlefield { get; init; }

        /// <summary>What happens in the fight. A quick battle has it at the first question after every unit joined it.</summary>
        internal Action<Battle>? Fight { get; set; }

        internal bool IsArmed { get; set; } = true;

        internal bool HasFought { get; private set; }

        /// <summary>What went wrong in the fight itself. The game catches it, so the test asks for it.</summary>
        internal Exception? FightError { get; private set; }

        internal int QuestionCount { get; private set; }

        internal List<string> Failures { get; } = [];

        internal void RunFight(Battle battle)
        {
            HasFought = true;
            _isBusy = true;
            try
            {
                Fight?.Invoke(battle);
            }
            catch (Exception error)
            {
                FightError = error;
                throw;
            }

            _isBusy = false;
        }

        internal void Ask(StrategicMap map, string question)
        {
            if (!IsArmed || _isBusy || map.Combat is not { } battle)
            {
                return;
            }

            bool isFighting = battle.Status.Contains(CombatStatuses.Activated);
            if (!IsOnBattlefield && !HasFought && isFighting && Enumerable.Range(0, count: battle.CombatData.GetCount()).All(index => battle.CombatData.GetObjects(index).Status.Contains(CombatObjectStatuses.Activated)))
            {
                RunFight(battle);
            }

            if ((IsEndOnly && (isFighting || !HasFought)) || (IsAfterFightOnly && !HasFought))
            {
                return;
            }

            int index = QuestionCount++;
            bool isFailing = index >= From && Mode switch
            {
                FailureMode.Once => Failures.Count == 0,
                FailureMode.Twice => Failures.Count < 2,
                FailureMode.ThreeTimes => Failures.Count < 3,
                FailureMode.SameQuestion => _failingQuestion is null || _failingQuestion == question,
                FailureMode.EveryQuestion => true,
                _ => throw new InvalidOperationException($"No failure mode {Mode}."),
            };
            if (isFailing)
            {
                _failingQuestion ??= question;
                Failures.Add($"{question} failed at question {index} in {battle.Status}");
                throw new InvalidOperationException(Failures[^1]);
            }
        }
    }

    private sealed class FailingLeader(StrategicMap map, FailurePlan plan) : Leader(null)
    {
        internal AbilityId? OnlyAbility { get; set; }

        // The question compares the leader with the one of its player by its class, and the engine has no class for this one.
        public override bool CanActivate() => true;

        public override MoveTypes GetMoveTypes() => MoveTypes.Walking;

        public override int GetHitPoints()
        {
            plan.Ask(map, question: nameof(GetHitPoints));
            return base.GetHitPoints();
        }

        public override int GetAbilityLevel(AbilityId abilityId)
        {
            plan.Ask(map, question: nameof(GetAbilityLevel));
            return abilityId == OnlyAbility ? 1 : 0;
        }

        public override bool GetAbilityEnabled(AbilityId abilityId)
        {
            plan.Ask(map, question: nameof(GetAbilityEnabled));
            return abilityId == OnlyAbility;
        }
    }

    private sealed class FailingUnit(StrategicMap map, FailurePlan plan) : Unit(null)
    {
        internal bool IsRealUnit { get; init; }

        /// <summary>The only ability of a unit of the small world.</summary>
        internal AbilityId? OnlyAbility { get; set; }

        public override int Moves => IsRealUnit ? base.Moves : 40;

        public override int GetMovePoints() => IsRealUnit ? base.GetMovePoints() : 40;

        public override int GetHitPoints()
        {
            plan.Ask(map, question: nameof(GetHitPoints));
            return IsRealUnit ? base.GetHitPoints() : 16;
        }

        public override int GetHits() => IsRealUnit ? base.GetHits() : 16;

        public override MoveTypes GetMoveTypes()
        {
            plan.Ask(map, question: nameof(GetMoveTypes));
            return IsRealUnit ? base.GetMoveTypes() : MoveTypes.Walking;
        }

        public override int GetAbilityLevel(AbilityId abilityId)
        {
            plan.Ask(map, question: nameof(GetAbilityLevel));
            return IsRealUnit ? base.GetAbilityLevel(abilityId) : abilityId == OnlyAbility ? 1 : 0;
        }

        public override bool GetAbilityEnabled(AbilityId abilityId)
        {
            plan.Ask(map, question: nameof(GetAbilityEnabled));
            return IsRealUnit ? base.GetAbilityEnabled(abilityId) : abilityId == OnlyAbility;
        }

        public override int GetRace() => IsRealUnit ? base.GetRace() : -1;

        public override int GetUnitMoraleValue(PlayerId? player, int independentRelation) => IsRealUnit ? base.GetUnitMoraleValue(player, independentRelation) : 50;
    }
}
