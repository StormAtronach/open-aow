using System.Reflection;
using System.Runtime.CompilerServices;
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Formats.Json;
using Aow.Game.AI.Groups;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Invariants;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Recording;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Headless;

namespace Aow.Game.Tests;

/// <summary>
/// The invariant rules of issue 404. A small valid world keeps every rule, and each case breaks
/// one invariant and finds the violation under the rule's name.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class InvariantRuleTests
{
    [Fact]
    public void AValidWorldKeepsEveryRule()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        _ = world.PlaceArmy(x: 1, y: 2, player: PlayerId.Independent);

        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void EveryRuleHasItsOwnHyphenatedName()
    {
        string[] names = [.. InvariantChecks.Rules.Select(static rule => rule.Name)];

        Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
        Assert.All(names, name => Assert.Matches(expectedRegexPattern: "^[a-z]+(-[a-z]+)*$", actualString: name));
    }

    [Fact]
    public void ACheckAfterAnEndedTurnOfAValidWorldReportsNothing()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        List<InvariantViolation> reported = [];
        void Record(object? sender, InvariantViolationEventArgs e) => reported.Add(e.Violation);
        long checks = EngineFixture.Engine.Hooks.Invariants.CheckCount;
        EngineFixture.Engine.Hooks.Invariants.Violated += Record;
        try
        {
            EngineFixture.Engine.Hooks.Invariants.AfterTokenEvent(world.Map, tokenEvent: new EndTurnTokenEvent(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 });
        }
        finally
        {
            EngineFixture.Engine.Hooks.Invariants.Violated -= Record;
        }

        Assert.Empty(reported);
        Assert.Equal(checks + 1, EngineFixture.Engine.Hooks.Invariants.CheckCount);
    }

    [Fact]
    public void TheHeadlessRequestChecksInvariantsByDefault()
    {
        HostRequest standard = HostRequest.Parse(["--game-root", "game", "--load", "save.oasg", "--turns", "1", "--out", "out"]);
        HostRequest disabled = HostRequest.Parse(["--game-root", "game", "--load", "save.oasg", "--turns", "1", "--out", "out", "--no-invariant-checks"]);

        Assert.True(EngineFixture.Engine.Hooks.Invariants.IsEnabled);
        Assert.True(standard.ChecksInvariants);
        Assert.False(disabled.ChecksInvariants);
    }

    [Fact]
    public void TokenExecutorChecksTheEnginesMapAndSkipsDetachedExecutors()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        long checks = EngineFixture.Engine.Hooks.Invariants.CheckCount;

        TokenExecutor detached = new(null);
        _ = detached.ExecuteTokenEvent(new TokenEvent(null) { Holder = EngineFixture.Engine });
        Assert.Equal(checks, EngineFixture.Engine.Hooks.Invariants.CheckCount);

        using TokenManager manager = new(EngineFixture.Engine);
        _ = manager.TokenExecutor.ExecuteTokenEvent(new TokenEvent(null) { Holder = EngineFixture.Engine });
        Assert.Equal(checks + 1, EngineFixture.Engine.Hooks.Invariants.CheckCount);
    }

    [Fact]
    public void TwoUnitsUnderOneIdBreakTheUnitTable()
    {
        using World world = new();
        (_, Unit unit) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        (_, Unit other) = world.PlaceArmy(x: 1, y: 0, player: PlayerId.Player1);
        other.UnitId = unit.UnitId;

        AssertBroken(world, rule: "unit-table");
    }

    [Fact]
    public void ARegisteredUnitWithoutAHolderBreaksTheUnitHolderRule()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        Unit loose = world.NewUnit(PlayerId.Player1);
        world.Register(loose);

        AssertBroken(world, rule: "unit-holder");
    }

    [Fact]
    public void AnUnplacedOrDeadHeroInTheHeroRegistryKeepsTheUnitHolderRule()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        Hero poolHero = new(null) { Holder = EngineFixture.Engine, UnitId = 99, Player = null };
        _ = world.Map.HeroControl!.RegisterHero(poolHero);
        world.Register(poolHero);

        Hero deadHero = new(null) { Holder = EngineFixture.Engine, UnitId = 100, Player = null };
        typeof(Hero).GetProperty(nameof(Hero.HeroStatus), bindingAttr: BindingFlags.Public | BindingFlags.Instance)!.SetValue(deadHero, value: HeroStatuses.Died);
        _ = world.Map.HeroControl.RegisterHero(deadHero);
        world.Register(deadHero);

        Assert.Empty(InvariantChecks.Check(world.Invariants));

        world.Map.HeroControl.UnregisterHero(poolHero);
        AssertBroken(world, rule: "unit-holder");
    }

    [Fact]
    public void ALivingOwnerlessHeroWithAPlayerBreaksTheUnitHolderRule()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        Hero strayHero = new(null) { Holder = EngineFixture.Engine, UnitId = 101, Player = PlayerId.Player1 };
        _ = world.Map.HeroControl.RegisterHero(strayHero);
        _ = world.Map.Players[PlayerId.Player1].Heroes.AddChild(strayHero);
        world.Register(strayHero);

        AssertBroken(world, rule: "unit-holder");
        AssertBroken(world, rule: "player-heroes");
    }

    [Fact]
    public void ASpriteTwiceOnAFieldBreaksTheFieldSpriteList()
    {
        using World world = new();
        (Army army, _) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        MapField field = world.Field(x: 0, y: 0);
        _ = field.AddHexSprite(field.GetArmyHexSprite(), hexNumber: 0);

        Assert.NotNull(army);
        AssertBroken(world, rule: "field-sprite-list");
    }

    [Fact]
    public void TwoArmiesOnAFieldBreakOneArmyPerField()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);

        AssertBroken(world, rule: "one-army-per-field");
    }

    [Fact]
    public void AnArmyAwayFromItsFieldBreaksTheArmyLocation()
    {
        using World world = new();
        (Army army, _) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        army.Location = new MapCoordinate(X: 2, Y: 2, MapLevel: 0);

        AssertBroken(world, rule: "army-location");
    }

    [Fact]
    public void AnArmySpriteWithAnotherOwnerBreaksTheArmyLocation()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        ArmyHexSprite sprite = world.Field(x: 0, y: 0).GetArmyHexSprite()!;
        // A legitimate draw-overlap reference on a neighbouring field points back to its home field.
        _ = world.Field(x: 1, y: 0).AddHexSprite(sprite, hexNumber: 1);
        Assert.Empty(InvariantChecks.Check(world.Invariants));

        _ = world.Field(x: 1, y: 0).RemoveHexSprite(sprite);
        sprite.SetOwnerWithoutNotify(world.Field(x: 1, y: 0));
        AssertBroken(world, rule: "army-location");

        sprite.SetOwnerWithoutNotify(null);
        AssertBroken(world, rule: "army-location");
    }

    [Fact]
    public void DistinctArmiesOfOnePlayerProduceDistinctViolationSubjects()
    {
        using World world = new();
        (Army first, Unit firstUnit) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        (Army second, Unit secondUnit) = world.PlaceArmy(x: 1, y: 0, player: PlayerId.Player1);
        _ = first.RemoveChild(firstUnit);
        firstUnit.SetOwnerWithoutNotify(null);
        world.Unregister(firstUnit);
        _ = second.RemoveChild(secondUnit);
        secondUnit.SetOwnerWithoutNotify(null);
        world.Unregister(secondUnit);

        IReadOnlyList<InvariantViolation> violations = [.. InvariantChecks.Check(world.Invariants).Where(violation => violation.Rule == "army-size")];
        Assert.Equal(2, violations.Count);
        Assert.NotEqual(violations[0].Subject, violations[1].Subject);
        Assert.Contains(violations, violation => violation.Subject.Contains("0,0 L0", comparisonType: StringComparison.Ordinal));
        Assert.Contains(violations, violation => violation.Subject.Contains("1,0 L0", comparisonType: StringComparison.Ordinal));
    }

    [Fact]
    public void AnEmptyArmyOnTheMapBreaksTheArmySize()
    {
        using World world = new();
        (Army army, Unit unit) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        _ = army.RemoveChild(unit);
        unit.SetOwnerWithoutNotify(null);
        world.Unregister(unit);

        AssertBroken(world, rule: "army-size");
    }

    [Fact]
    public void NineUnitsInAnArmyBreakTheArmySize()
    {
        using World world = new();
        (Army army, _) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        for (int i = 0; i < 8; i++)
        {
            world.Join(army, unit: world.NewUnit(PlayerId.Player1));
        }

        AssertBroken(world, rule: "army-size");
    }

    [Fact]
    public void AUnitOfAnotherPlayerBreaksTheArmyTroops()
    {
        using World world = new();
        (_, Unit unit) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        unit.Player = PlayerId.Independent;

        AssertBroken(world, rule: "army-troops");
    }

    [Fact]
    public void AUnitWithWrongHolderOrNotActivatedBreaksTheArmyTroops()
    {
        using World world = new();
        (_, Unit unit) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        unit.UnitStatus &= ~UnitStatuses.Activated;

        AssertBroken(world, rule: "army-troops");

        unit.UnitStatus |= UnitStatuses.Activated;
        unit.SetOwnerWithoutNotify(null);
        AssertBroken(world, rule: "army-troops");
    }

    [Fact]
    public void AnArmyListedTwiceBreaksThePlayerArmies()
    {
        using World world = new();
        (Army army, _) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        _ = world.Map.Players[PlayerId.Player1].Armies.AddChild(army);

        AssertBroken(world, rule: "player-armies");
    }

    [Fact]
    public void AnArmyInTheListOfAnotherPlayerBreaksThePlayerArmies()
    {
        using World world = new();
        (Army army, _) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        _ = world.Map.Players[PlayerId.Independent].Armies.AddChild(army);
        _ = world.Map.Players[PlayerId.Player1].Armies.AddChild(world.PlaceArmy(x: 1, y: 1, player: PlayerId.Player1).Army);
        _ = world.Map.Players[PlayerId.Player1].Armies.RemoveChild(army);

        AssertBroken(world, rule: "player-armies");
    }

    [Fact]
    public void AnActivatedArmyOutsideItsPlayersListBreaksTheArmyRegistration()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        (Army army, _) = world.PlaceArmy(x: 1, y: 0, player: PlayerId.Player1);
        _ = world.Map.Players[PlayerId.Player1].Armies.RemoveChild(army);

        AssertBroken(world, rule: "army-registration");
    }

    [Fact]
    public void AListedArmyOffTheMapBreaksTheArmyRegistration()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        Army army = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1, Status = ArmyStatuses.Activated };
        _ = world.Map.Players[PlayerId.Player1].Armies.AddChild(army);

        AssertBroken(world, rule: "army-registration");
    }

    [Fact]
    public void AnExplorationSiteDefendersOrDungeonPrisonersArmyKeepsTheArmyRegistration()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        Dungeon dungeon = new(null) { Holder = EngineFixture.Engine };
        world.Map.StructureControl.Register(dungeon);
        DefendersArmy defenders = dungeon.GetDefenders();
        defenders.Player = PlayerId.Independent;
        defenders.Status |= ArmyStatuses.Activated;
        _ = world.Map.Players[PlayerId.Independent].Armies.AddChild(defenders);
        dungeon.Prisoners.Player = PlayerId.Independent;
        dungeon.Prisoners.Status |= ArmyStatuses.Activated;
        _ = world.Map.Players[PlayerId.Independent].Armies.AddChild(dungeon.Prisoners);

        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ASiteArmyMissingFromItsPlayersListBreaksTheArmyRegistration()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        Dungeon dungeon = new(null) { Holder = EngineFixture.Engine };
        world.Map.StructureControl.Register(dungeon);
        DefendersArmy defenders = dungeon.GetDefenders();
        defenders.Player = PlayerId.Independent;
        defenders.Status |= ArmyStatuses.Activated;

        AssertBroken(world, rule: "army-registration");
    }

    [Fact]
    public void APlayerInAnotherSlotBreaksThePlayerSlots()
    {
        using World world = new();
        world.Map.Players[PlayerId.Player1].PlayerIndex = PlayerId.Player2;

        AssertBroken(world, rule: "player-slots");
    }

    [Fact]
    public void APlayerTwiceInTheTurnOrderBreaksThePlayerSlots()
    {
        using World world = new();
        world.Map.TurnOrder.Add(0);
        world.Map.TurnOrder.Add(1);
        world.Map.TurnOrder.Add(1);

        AssertBroken(world, rule: "player-slots");
    }

    [Fact]
    public void ATurnOrderWithoutTheIndependentPlayerFirstBreaksThePlayerSlots()
    {
        using World world = new();
        world.Map.TurnOrder.Add(1);
        world.Map.TurnOrder.Add(0);

        AssertBroken(world, rule: "player-slots");
    }

    [Fact]
    public void AStructureInTheListOfAnotherPlayerBreaksThePlayerStructures()
    {
        using World world = new();
        PlayerStructure structure = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        _ = world.Map.Players[PlayerId.Independent].Structures.AddChild(structure);

        AssertBroken(world, rule: "player-structures");
    }

    [Fact]
    public void AnActivatedStructureMissingFromItsPlayersListBreaksThePlayerStructures()
    {
        using World world = new();
        PlayerStructure structure = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        typeof(MapObject).GetProperty(nameof(MapObject.Status), bindingAttr: BindingFlags.Public | BindingFlags.Instance)!.SetValue(structure, value: MapObjectStatuses.Activated);
        world.Map.StructureControl!.Register(structure);

        AssertBroken(world, rule: "player-structures");
    }

    [Fact]
    public void TwoStructuresUnderOneIdBreakTheStructureIds()
    {
        using World world = new();
        PlayerStructure first = new(null) { Holder = EngineFixture.Engine };
        PlayerStructure second = new(null) { Holder = EngineFixture.Engine };
        world.Map.StructureControl.Register(first);
        world.Map.StructureControl.Register(second);
        second.StructureId = first.StructureId;

        AssertBroken(world, rule: "structure-ids");
    }

    [Fact]
    public void AHeroInTheListOfAnotherPlayerBreaksThePlayerHeroes()
    {
        using World world = new();
        Hero hero = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        _ = world.Map.Players[PlayerId.Independent].Heroes.AddChild(hero);

        AssertBroken(world, rule: "player-heroes");
    }

    [Fact]
    public void AnActivatedHeroMissingFromItsPlayersListBreaksThePlayerHeroes()
    {
        using World world = new();
        (Army army, _) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        Hero hero = new(null) { Holder = EngineFixture.Engine, UnitId = 55, Player = PlayerId.Player1 };
        world.JoinHero(army, hero: hero);
        _ = world.Map.HeroControl.RegisterHero(hero);

        AssertBroken(world, rule: "player-heroes");
    }

    [Fact]
    public void AUnitOfAGroupThatDoesNotHoldItBreaksTheGroupMembership()
    {
        using World world = new();
        (_, Unit unit) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        unit.Group = new PassiveAIGroup(null) { Holder = EngineFixture.Engine };

        AssertBroken(world, rule: "ai-group-membership");
    }

    [Fact]
    public void AUnitWithNoGroupAndAStaleGroupIdBreaksTheGroupMembership()
    {
        using World world = new();
        (_, Unit unit) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        unit.GroupId = 7;

        AssertBroken(world, rule: "ai-group-membership");
    }

    [Fact]
    public void ADeadUnitInAnArmyBreaksTheHitPoints()
    {
        using World world = new();
        (_, Unit unit) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        unit.SetHitPoints(0);

        AssertBroken(world, rule: "hit-points");
    }

    [Fact]
    public void ASiteArmyUnitOutOfRangeBreaksHitPointsAndMovePoints()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        Dungeon dungeon = new(null!) { Holder = EngineFixture.Engine };
        world.Map.StructureControl!.Register(dungeon);
        DefendersArmy defenders = dungeon.GetDefenders();
        defenders.Player = PlayerId.Independent;
        defenders.Status |= ArmyStatuses.Activated;
        _ = world.Map.Players[PlayerId.Independent].Armies.AddChild(defenders);
        Unit defender = world.NewWalkingUnit(PlayerId.Independent);
        world.Join(defenders, unit: defender);
        defender.SetHitPoints(0);
        typeof(Unit).GetField("_movePoints", bindingAttr: BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(defender, value: -1);

        IReadOnlyList<InvariantViolation> violations = InvariantChecks.Check(world.Invariants);
        Assert.Contains(violations, violation => violation.Rule == "hit-points");
        Assert.Contains(violations, violation => violation.Rule == "move-points");
    }

    [Fact]
    public void MoreMovePointsThanMovesBreakTheMovePoints()
    {
        using World world = new();
        (_, Unit unit) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        UnitResource slower = new(null) { Holder = EngineFixture.Engine };
        typeof(UnitResource).GetProperty(nameof(UnitResource.Moves), bindingAttr: BindingFlags.Public | BindingFlags.Instance)!.SetValue(slower, value: 4);
        unit.UnitResource = slower;

        AssertBroken(world, rule: "move-points");
    }

    [Fact]
    public void BugEmulationWaivesOnlyTheUpperBoundsOfHitPointsAndMovePoints()
    {
        using World world = new();
        (_, Unit unit) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        UnitResource weaker = new(null) { Holder = EngineFixture.Engine, Level = 1 };
        typeof(UnitResource).GetProperty(nameof(UnitResource.Hits), bindingAttr: BindingFlags.Public | BindingFlags.Instance)!.SetValue(weaker, value: 2);
        typeof(UnitResource).GetProperty(nameof(UnitResource.Moves), bindingAttr: BindingFlags.Public | BindingFlags.Instance)!.SetValue(weaker, value: 4);
        unit.UnitResource = weaker;

        IReadOnlyList<InvariantViolation> normal = InvariantChecks.Check(world.Invariants);
        Assert.Contains(normal, violation => violation.Rule == "hit-points");
        Assert.Contains(normal, violation => violation.Rule == "move-points");

        InvariantWorld emulating = InvariantWorld.Of(world.Map, emulateOriginalBugs: true);
        Assert.Empty(InvariantChecks.Check(emulating));

        unit.SetHitPoints(0);
        typeof(Unit).GetField("_movePoints", bindingAttr: BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(unit, value: -1);
        IReadOnlyList<InvariantViolation> lowerBounds = InvariantChecks.Check(emulating);
        Assert.Contains(lowerBounds, violation => violation.Rule == "hit-points");
        Assert.Contains(lowerBounds, violation => violation.Rule == "move-points");
    }

    [Fact]
    public void ASiteArmyUnitOfAnotherPlayerBreaksTheArmyTroops()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        Dungeon dungeon = new(null) { Holder = EngineFixture.Engine };
        world.Map.StructureControl.Register(dungeon);
        DefendersArmy defenders = dungeon.GetDefenders();
        defenders.Player = PlayerId.Independent;
        defenders.Status |= ArmyStatuses.Activated;
        _ = world.Map.Players[PlayerId.Independent].Armies.AddChild(defenders);
        Unit intruder = world.NewWalkingUnit(PlayerId.Independent);
        world.Join(defenders, unit: intruder);
        intruder.Player = PlayerId.Player1;

        AssertBroken(world, rule: "army-troops");
    }

    [Fact]
    public void ADisposedArmyInAPlayersListReportsAViolationWithoutThrowing()
    {
        using World world = new();
        (Army army, _) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        world.DisposeLeavingStaleReferences(army);

        IReadOnlyList<InvariantViolation> violations = InvariantChecks.Check(world.Invariants);
        Assert.Contains(violations, violation => violation.Rule == "player-armies");
        Assert.Contains(violations, violation => violation.Rule == "army-size");
        Assert.Contains(violations, violation => violation.Rule == "army-troops");
    }

    [Fact]
    public void ADisposedHolderReportsUnitHolderWithoutThrowing()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        Army disposedHolder = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        Unit unit = world.NewUnit(PlayerId.Player1);
        unit.SetOwnerWithoutNotify(disposedHolder);
        world.Register(unit);
        world.DisposeLeavingStaleReferences(disposedHolder);

        AssertBroken(world, rule: "unit-holder");
    }

    [Fact]
    public void AWrongTypedChildInListsAndArmiesReportsWithoutThrowing()
    {
        using World world = new();
        (Army army, _) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        PassiveAIGroup group = new(world.Map.AIGroupManager) { Holder = EngineFixture.Engine, GroupId = 7 };

        Item strayItem = new(null) { Holder = EngineFixture.Engine };
        InjectRawChild(army, child: strayItem);
        InjectRawChild(world.Map.Players[PlayerId.Player1].Armies.Holder, child: strayItem);
        InjectRawChild(world.Map.Players[PlayerId.Player1].Heroes, child: strayItem);
        InjectRawChild(world.Map.Players[PlayerId.Player1].Structures, child: strayItem);
        InjectRawChild(group, child: strayItem);

        IReadOnlyList<InvariantViolation> violations = InvariantChecks.Check(world.Invariants);
        Assert.Contains(violations, violation => violation.Rule == "army-troops");
        Assert.Contains(violations, violation => violation.Rule == "player-armies");
        Assert.Contains(violations, violation => violation.Rule == "player-heroes");
        Assert.Contains(violations, violation => violation.Rule == "player-structures");
        Assert.Contains(violations, violation => violation.Rule == "ai-group-membership");
    }

    [Fact]
    public void AFieldCountBeyondItsSpriteArrayReportsWithoutThrowing()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        MapField field = world.Field(x: 0, y: 0);
        field.StoredCount = field.HexSpriteList.Length + 3;

        AssertBroken(world, rule: "field-sprite-list");
    }

    [Fact]
    public void AThrowingRuleLeavesTheEventDeletedAndExecutorNotExecuting()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        using TokenManager manager = new(EngineFixture.Engine);
        TokenExecutor executor = manager.TokenExecutor;
        TokenEvent queued = new(null) { Holder = EngineFixture.Engine };
        executor.AddSystemEvent(queued);

        List<InvariantViolation> reported = [];
        List<string> debugFailures = [];
        void Record(object? sender, InvariantViolationEventArgs e) => reported.Add(e.Violation);

        using IDisposable listenerScope = WithRecordingListener(debugFailures);
        using IDisposable extraRule = EngineFixture.Engine.Hooks.Invariants.WithExtraRuleForTest(new ThrowingRule());
        EngineFixture.Engine.Hooks.Invariants.Violated += Record;
        try
        {
            _ = executor.ProcessSystemTokenEvents();
        }
        finally
        {
            EngineFixture.Engine.Hooks.Invariants.Violated -= Record;
        }

        Assert.Equal(0, executor.SystemEvents.Count);
        Assert.False(executor.Executing);
        InvariantViolation fault = Assert.Single(reported);
        Assert.Equal(InvariantChecks.CheckerFaultRule, fault.Rule);
        Assert.Contains("throwing-test-rule", fault.Subject, comparisonType: StringComparison.Ordinal);
        Assert.Contains(nameof(TokenEvent), fault.Subject, comparisonType: StringComparison.Ordinal);
        Assert.Contains(nameof(InvalidOperationException), fault.Message, comparisonType: StringComparison.Ordinal);
        _ = Assert.Single(debugFailures);
    }

    [Fact]
    public void APersistentBreakAcrossMovesReportsOncePerMapAndDistinctOffMapArmiesStaySeparate()
    {
        using World world = new();
        (Army army, Unit unit) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        unit.GroupId = 7;

        List<InvariantViolation> reported = [];
        List<string> debugFailures = [];
        void Record(object? sender, InvariantViolationEventArgs e) => reported.Add(e.Violation);

        using IDisposable listenerScope = WithRecordingListener(debugFailures);
        EngineFixture.Engine.Hooks.Invariants.Violated += Record;
        try
        {
            TokenEvent tokenEvent = new(null) { Holder = EngineFixture.Engine };
            EngineFixture.Engine.Hooks.Invariants.AfterTokenEvent(world.Map, tokenEvent: tokenEvent);
            army.Location = new MapCoordinate(X: 1, Y: 1, MapLevel: 0);
            world.Map.Day = 4;
            EngineFixture.Engine.Hooks.Invariants.AfterTokenEvent(world.Map, tokenEvent: tokenEvent);
        }
        finally
        {
            EngineFixture.Engine.Hooks.Invariants.Violated -= Record;
        }

        InvariantViolation single = Assert.Single(reported);
        Assert.Equal("ai-group-membership", single.Rule);

        Army firstOffMap = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        Army secondOffMap = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        world.Join(firstOffMap, unit: world.NewUnit(PlayerId.Player1));
        world.Join(secondOffMap, unit: world.NewUnit(PlayerId.Player1));
        _ = world.Map.Players[PlayerId.Player1].Armies.AddChild(firstOffMap);
        _ = world.Map.Players[PlayerId.Player1].Armies.AddChild(secondOffMap);

        IReadOnlyList<InvariantViolation> offMap = [.. InvariantChecks.Check(world.Invariants).Where(violation => violation.Rule == "player-armies")];
        Assert.Equal(2, offMap.Count);
        Assert.NotEqual(offMap[0].Key, offMap[1].Key);
        Assert.NotEqual(offMap[0].Subject, offMap[1].Subject);
    }

    [Fact]
    public void TwoSequentialNestedTokenEventsCheckOnlyOnceAtTheOutermostEnd()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        using TokenManager manager = new(EngineFixture.Engine);
        long checks = EngineFixture.Engine.Hooks.Invariants.CheckCount;

        _ = manager.TokenExecutor.ExecuteTokenEvent(new NestedParentTokenEvent());

        Assert.Equal(checks + 1, EngineFixture.Engine.Hooks.Invariants.CheckCount);
    }

    [Fact]
    public void ADisposedStructureControlReportsPlayerStructuresWithoutThrowing()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        PlayerStructure structure = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        typeof(MapObject).GetProperty(nameof(MapObject.Status), bindingAttr: BindingFlags.Public | BindingFlags.Instance)!.SetValue(structure, value: MapObjectStatuses.Activated);
        world.Map.StructureControl!.Register(structure);
        _ = world.Map.Players[PlayerId.Player1].Structures.AddChild(structure);
        Assert.Empty(InvariantChecks.Check(world.Invariants));

        world.Map.StructureControl.Dispose();

        AssertBroken(world, rule: "player-structures");
    }

    [Fact]
    public void ADisposedHeroControlReportsPlayerHeroesWithoutThrowing()
    {
        using World world = new();
        (Army army, _) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        Hero hero = new(null) { Holder = EngineFixture.Engine, UnitId = 77, Player = PlayerId.Player1, HitPoints = 5 };
        world.JoinHero(army, hero: hero);
        _ = world.Map.HeroControl.RegisterHero(hero);
        _ = world.Map.Players[PlayerId.Player1].Heroes.AddChild(hero);
        Assert.Empty(InvariantChecks.Check(world.Invariants));

        world.Map.HeroControl.Dispose();

        AssertBroken(world, rule: "player-heroes");
    }

    [Fact]
    public void AThrowingRuleDoesNotBlindOtherRulesOnTheSameOrLaterChecks()
    {
        using World world = new();
        (_, Unit first) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        (_, Unit second) = world.PlaceArmy(x: 1, y: 0, player: PlayerId.Player1);
        first.GroupId = 7;

        List<InvariantViolation> reported = [];
        List<string> debugFailures = [];
        void Record(object? sender, InvariantViolationEventArgs e) => reported.Add(e.Violation);

        using IDisposable listenerScope = WithRecordingListener(debugFailures);
        using IDisposable extraRule = EngineFixture.Engine.Hooks.Invariants.WithExtraRuleForTest(new ThrowingRule());
        EngineFixture.Engine.Hooks.Invariants.Violated += Record;
        try
        {
            EngineFixture.Engine.Hooks.Invariants.AfterTokenEvent(world.Map, tokenEvent: new TokenEvent(null) { Holder = EngineFixture.Engine });
            Assert.Contains(reported, violation => violation.Rule == InvariantChecks.CheckerFaultRule);
            Assert.Contains(reported, violation => violation.Rule == "ai-group-membership");

            second.GroupId = 9;
            EngineFixture.Engine.Hooks.Invariants.AfterTokenEvent(world.Map, tokenEvent: new TokenEvent(null) { Holder = EngineFixture.Engine });
        }
        finally
        {
            EngineFixture.Engine.Hooks.Invariants.Violated -= Record;
        }

        Assert.Equal(2, reported.Count(violation => violation.Rule == "ai-group-membership"));
        _ = Assert.Single(reported, violation => violation.Rule == InvariantChecks.CheckerFaultRule);
    }

    [Fact]
    public void AWrongTypedChildInAIGroupManagerReportsAndStillRunsOtherRules()
    {
        using World world = new();
        (_, Unit unit) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        Item strayItem = new(null) { Holder = EngineFixture.Engine };
        InjectRawChild(world.Map.AIGroupManager, child: strayItem);
        unit.SetOwnerWithoutNotify(null);

        List<InvariantViolation> reported = [];
        List<string> debugFailures = [];
        void Record(object? sender, InvariantViolationEventArgs e) => reported.Add(e.Violation);

        using IDisposable listenerScope = WithRecordingListener(debugFailures);
        EngineFixture.Engine.Hooks.Invariants.Violated += Record;
        try
        {
            EngineFixture.Engine.Hooks.Invariants.AfterTokenEvent(world.Map, tokenEvent: new TokenEvent(null) { Holder = EngineFixture.Engine });
        }
        finally
        {
            EngineFixture.Engine.Hooks.Invariants.Violated -= Record;
        }

        Assert.Contains(reported, violation => violation.Rule == "ai-group-membership");
        Assert.Contains(reported, violation => violation.Rule == "unit-holder");
        Assert.DoesNotContain(reported, violation => violation.Rule == InvariantChecks.CheckerFaultRule);
    }

    [Fact]
    public void AThrowingViolatedSubscriberDoesNotDropRemainingViolations()
    {
        using World world = new();
        (_, Unit first) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        (_, Unit second) = world.PlaceArmy(x: 1, y: 0, player: PlayerId.Player1);
        first.GroupId = 7;
        second.SetOwnerWithoutNotify(null);

        List<string> debugFailures = [];
        static void ThrowOnViolation(object? sender, InvariantViolationEventArgs e) => throw new InvalidOperationException("simulated subscriber failure");

        using IDisposable listenerScope = WithRecordingListener(debugFailures);
        EngineFixture.Engine.Hooks.Invariants.Violated += ThrowOnViolation;
        try
        {
            EngineFixture.Engine.Hooks.Invariants.AfterTokenEvent(world.Map, tokenEvent: new TokenEvent(null) { Holder = EngineFixture.Engine });
        }
        finally
        {
            EngineFixture.Engine.Hooks.Invariants.Violated -= ThrowOnViolation;
        }

        Assert.Contains(debugFailures, failure => failure.Contains("ai-group-membership", comparisonType: StringComparison.Ordinal));
        Assert.Contains(debugFailures, failure => failure.Contains("unit-holder", comparisonType: StringComparison.Ordinal));
        Assert.Contains(debugFailures, failure => failure.Contains(InvariantChecks.CheckerFaultRule, comparisonType: StringComparison.Ordinal));
    }

    [Fact]
    public void ADayZeroMapIsSkippedByAfterTokenEvent()
    {
        using World world = new();
        (Army army, _) = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        Hero hero = new(null) { Holder = EngineFixture.Engine, UnitId = 88, Player = PlayerId.Player1 };
        world.JoinHero(army, hero: hero);
        _ = world.Map.HeroControl.RegisterHero(hero);
        _ = world.Map.Players[PlayerId.Player1].Heroes.AddChild(hero);
        world.Map.Day = 0;

        List<InvariantViolation> reported = [];
        List<string> debugFailures = [];
        void Record(object? sender, InvariantViolationEventArgs e) => reported.Add(e.Violation);

        long checksBefore = EngineFixture.Engine.Hooks.Invariants.CheckCount;
        using IDisposable listenerScope = WithRecordingListener(debugFailures);
        EngineFixture.Engine.Hooks.Invariants.Violated += Record;
        try
        {
            EngineFixture.Engine.Hooks.Invariants.AfterTokenEvent(world.Map, tokenEvent: new EndTurnTokenEvent(null) { Holder = EngineFixture.Engine });
        }
        finally
        {
            EngineFixture.Engine.Hooks.Invariants.Violated -= Record;
        }

        Assert.Equal(checksBefore, EngineFixture.Engine.Hooks.Invariants.CheckCount);
        Assert.Empty(reported);
        Assert.Empty(debugFailures);
    }

    [Fact]
    public void ASharedArmySpriteListFailureReportsOnceAsWorld()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        MapField brokenField = world.Field(1, 1);
        FieldInfo spriteListField = typeof(MapField).GetField("_hexSpriteList", bindingAttr: BindingFlags.NonPublic | BindingFlags.Instance)!;
        object? saved = spriteListField.GetValue(brokenField);

        List<InvariantViolation> reported = [];
        List<string> debugFailures = [];
        void Record(object? sender, InvariantViolationEventArgs e) => reported.Add(e.Violation);

        using IDisposable listenerScope = WithRecordingListener(debugFailures);
        EngineFixture.Engine.Hooks.Invariants.Violated += Record;
        try
        {
            spriteListField.SetValue(brokenField, value: null);
            EngineFixture.Engine.Hooks.Invariants.AfterTokenEvent(world.Map, tokenEvent: new EndTurnTokenEvent(null!) { Holder = EngineFixture.Engine });
        }
        finally
        {
            spriteListField.SetValue(brokenField, value: saved);
            EngineFixture.Engine.Hooks.Invariants.Violated -= Record;
        }

        InvariantViolation fault = Assert.Single(reported);
        Assert.Equal(InvariantChecks.CheckerFaultRule, fault.Rule);
        Assert.StartsWith($"{InvariantChecks.CheckerFaultRule}:world:", fault.Key, comparisonType: StringComparison.Ordinal);
        Assert.Contains("world after EndTurnTokenEvent", fault.Subject, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void ASharedSiteArmyListFailureReportsOnceAsWorld()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        StructureControl control = world.Map.StructureControl!;
        FieldInfo structuresField = typeof(StructureControl).GetField("_structures", bindingAttr: BindingFlags.NonPublic | BindingFlags.Instance)!;
        object? saved = structuresField.GetValue(control);

        List<InvariantViolation> reported = [];
        List<string> debugFailures = [];
        void Record(object? sender, InvariantViolationEventArgs e) => reported.Add(e.Violation);

        using IDisposable listenerScope = WithRecordingListener(debugFailures);
        EngineFixture.Engine.Hooks.Invariants.Violated += Record;
        try
        {
            structuresField.SetValue(control, value: null);
            EngineFixture.Engine.Hooks.Invariants.AfterTokenEvent(world.Map, tokenEvent: new EndTurnTokenEvent(null!) { Holder = EngineFixture.Engine });
        }
        finally
        {
            structuresField.SetValue(control, value: saved);
            EngineFixture.Engine.Hooks.Invariants.Violated -= Record;
        }

        InvariantViolation fault = Assert.Single(reported);
        Assert.Equal(InvariantChecks.CheckerFaultRule, fault.Rule);
        Assert.StartsWith($"{InvariantChecks.CheckerFaultRule}:world:", fault.Key, comparisonType: StringComparison.Ordinal);
        Assert.Contains("world after EndTurnTokenEvent", fault.Subject, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void PublicCheckReportsASharedListBuildFailureOnceAsWorld()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);

        MapField brokenField = world.Field(1, 1);
        FieldInfo spriteListField = typeof(MapField).GetField("_hexSpriteList", bindingAttr: BindingFlags.NonPublic | BindingFlags.Instance)!;
        object? savedSprites = spriteListField.GetValue(brokenField);
        IReadOnlyList<InvariantViolation> spriteViolations;
        try
        {
            spriteListField.SetValue(brokenField, value: null);
            spriteViolations = InvariantChecks.Check(world.Invariants);
        }
        finally
        {
            spriteListField.SetValue(brokenField, value: savedSprites);
        }

        InvariantViolation spriteFault = Assert.Single(spriteViolations);
        Assert.Equal(InvariantChecks.CheckerFaultRule, spriteFault.Rule);
        Assert.StartsWith($"{InvariantChecks.CheckerFaultRule}:world:", spriteFault.Key, comparisonType: StringComparison.Ordinal);

        StructureControl control = world.Map.StructureControl!;
        FieldInfo structuresField = typeof(StructureControl).GetField("_structures", bindingAttr: BindingFlags.NonPublic | BindingFlags.Instance)!;
        object? savedStructures = structuresField.GetValue(control);
        IReadOnlyList<InvariantViolation> siteViolations;
        try
        {
            structuresField.SetValue(control, value: null);
            siteViolations = InvariantChecks.Check(world.Invariants);
        }
        finally
        {
            structuresField.SetValue(control, value: savedStructures);
        }

        InvariantViolation siteFault = Assert.Single(siteViolations);
        Assert.Equal(InvariantChecks.CheckerFaultRule, siteFault.Rule);
        Assert.StartsWith($"{InvariantChecks.CheckerFaultRule}:world:", siteFault.Key, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void SharedListsAreBuiltOnceOnThePublicPath()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        CountingFields fields = new(world.Invariants.Fields);
        InvariantWorld invariants = new()
        {
            Day = world.Map.Day,
            Players = world.Invariants.Players,
            UnitControl = world.Map.UnitControl,
            HeroControl = world.Map.HeroControl,
            StructureControl = world.Map.StructureControl,
            GroupManager = world.Map.AIGroupManager,
            Groups = world.Invariants.Groups,
            TurnOrder = world.Invariants.TurnOrder,
            Fields = fields,
        };

        Assert.Empty(InvariantChecks.Check(invariants));
        // One enumeration builds ArmySprites and UnownedArmySprites in BuildSharedLists, and one runs FieldSpriteListRule.
        Assert.Equal(2, fields.EnumerationCount);

        IReadOnlyList<(MapField Field, ArmyHexSprite Sprite)> spritesFirst = invariants.ArmySprites;
        IReadOnlyList<(MapField Field, ArmyHexSprite Sprite)> spritesSecond = invariants.ArmySprites;
        IReadOnlyList<(MapField Field, ArmyHexSprite Sprite)> unownedFirst = invariants.UnownedArmySprites;
        IReadOnlyList<(MapField Field, ArmyHexSprite Sprite)> unownedSecond = invariants.UnownedArmySprites;
        IReadOnlyList<(Structure Site, Army Army)> sitesFirst = invariants.SiteArmies;
        IReadOnlyList<(Structure Site, Army Army)> sitesSecond = invariants.SiteArmies;

        Assert.Same(spritesFirst, spritesSecond);
        Assert.Same(unownedFirst, unownedSecond);
        Assert.Same(sitesFirst, sitesSecond);
        Assert.Equal(2, fields.EnumerationCount);
    }

    [Fact]
    public void SharedListsAreBuiltOnceOnTheInPlayPathAndSkippedOnCheapChecks()
    {
        using World world = new();
        _ = world.PlaceArmy(x: 0, y: 0, player: PlayerId.Player1);
        FieldInfo armySpritesField = typeof(InvariantWorld).GetField("_armySprites", bindingAttr: BindingFlags.NonPublic | BindingFlags.Instance)!;
        FieldInfo unownedSpritesField = typeof(InvariantWorld).GetField("_unownedArmySprites", bindingAttr: BindingFlags.NonPublic | BindingFlags.Instance)!;
        FieldInfo? siteArmiesField = typeof(InvariantWorld).GetField("<SiteArmies>k__BackingField", bindingAttr: BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(siteArmiesField);

        // WithExtraRuleForTest runs before Rules, so the observer sees the world state produced
        // directly by InvariantWorld.Of before any built-in rule triggers lazy fills.
        bool? hasCheapPrebuiltSprites = null;
        bool? hasCheapPrebuiltSites = null;
        InvariantWorld? observedCheapWorld = null;
        CapturingRule cheapObserver = new(isCheap: true, inspect: invariants =>
        {
            observedCheapWorld = invariants;
            hasCheapPrebuiltSprites = armySpritesField.GetValue(invariants) is not null;
            hasCheapPrebuiltSites = siteArmiesField.GetValue(invariants) is not null;
        });
        using (EngineFixture.Engine.Hooks.Invariants.WithExtraRuleForTest(cheapObserver))
        {
            EngineFixture.Engine.Hooks.Invariants.AfterTokenEvent(world.Map, tokenEvent: new TokenEvent(null!) { Holder = EngineFixture.Engine });
        }

        Assert.False(hasCheapPrebuiltSprites);
        Assert.False(hasCheapPrebuiltSites);
        Assert.NotNull(observedCheapWorld);
        Assert.Null(armySpritesField.GetValue(observedCheapWorld));
        Assert.Null(unownedSpritesField.GetValue(observedCheapWorld));
        Assert.Null(siteArmiesField.GetValue(observedCheapWorld));

        bool? hasFullPrebuiltSprites = null;
        bool? hasFullPrebuiltUnowned = null;
        bool? hasFullPrebuiltSites = null;
        InvariantWorld? observedFullWorld = null;
        IReadOnlyList<(MapField Field, ArmyHexSprite Sprite)>? spritesBeforeRules = null;
        IReadOnlyList<(MapField Field, ArmyHexSprite Sprite)>? unownedBeforeRules = null;
        IReadOnlyList<(Structure Site, Army Army)>? sitesBeforeRules = null;
        CapturingRule fullObserver = new(isCheap: false, inspect: invariants =>
        {
            observedFullWorld = invariants;
            hasFullPrebuiltSprites = armySpritesField.GetValue(invariants) is not null;
            hasFullPrebuiltUnowned = unownedSpritesField.GetValue(invariants) is not null;
            hasFullPrebuiltSites = siteArmiesField.GetValue(invariants) is not null;
            spritesBeforeRules = invariants.ArmySprites;
            unownedBeforeRules = invariants.UnownedArmySprites;
            sitesBeforeRules = invariants.SiteArmies;
        });
        using (EngineFixture.Engine.Hooks.Invariants.WithExtraRuleForTest(fullObserver))
        {
            EngineFixture.Engine.Hooks.Invariants.AfterTokenEvent(world.Map, tokenEvent: new EndTurnTokenEvent(null!) { Holder = EngineFixture.Engine });
        }

        Assert.True(hasFullPrebuiltSprites);
        Assert.True(hasFullPrebuiltUnowned);
        Assert.True(hasFullPrebuiltSites);
        Assert.NotNull(observedFullWorld);
        Assert.NotNull(spritesBeforeRules);
        Assert.Same(spritesBeforeRules, observedFullWorld.ArmySprites);
        Assert.Same(unownedBeforeRules, observedFullWorld.UnownedArmySprites);
        Assert.Same(sitesBeforeRules, observedFullWorld.SiteArmies);
    }

    [Fact]
    public void KeyedReferenceSetEntryForbidsEqualsAndGetHashCode()
    {
        Type? entryType = typeof(KeyedReferenceSet<int, object>).GetNestedType("Entry", bindingAttr: BindingFlags.NonPublic);
        Assert.NotNull(entryType);
        Type closedEntryType = entryType.MakeGenericType(typeof(int), typeof(object));
        object entry = Activator.CreateInstance(closedEntryType, args: [new object(), false])!;
        _ = Assert.Throws<NotSupportedException>(() => entry.GetHashCode());
        _ = Assert.Throws<NotSupportedException>(() => entry.Equals(entry));
    }

    [Fact]
    public void TokenRecorderRecordsForbidEqualsAndGetHashCode()
    {
        using TokenEvent tokenEvent = new(null) { Holder = EngineFixture.Engine };
        AssertObserverRecordForbidsEqualityAndHash("InputEvent", arguments: [tokenEvent, default(TokenEventQueue), PlayerId.Player1, TokenEventOrigin.Host, 0, 0, 0, 0L, 0, "SyncTokenEvent", (Func<JsonObject>)(static () => new JsonObject()), null]);
        AssertObserverRecordForbidsEqualityAndHash("HostAction", arguments: ["end-turn", false, false, 0, 0, 1, 0L, 0, null]);
        AssertObserverRecordForbidsEqualityAndHash("DerivedEvent", arguments: [typeof(TokenEvent), default(TokenEventQueue), PlayerId.Player1, null]);
    }

    [Fact]
    public void RecordedStreamRecordsForbidEqualsAndGetHashCode()
    {
        RecordedInput recordedInput = new()
        {
            LineNumber = 1,
            Seat = PlayerId.Player1,
            Queue = TokenEventQueue.Player,
            Origin = TokenEventOrigin.Human,
            Counter = 0,
            Round = 0,
            AddCounter = 0,
            AddRound = 0,
            AddDay = 1,
            AddIndex = 0,
            AddFrames = 0,
            Day = 1,
            ClassName = "SyncTokenEvent",
            EventDocument = new JsonObject(),
        };
        _ = Assert.Throws<NotSupportedException>(() => recordedInput.GetHashCode());
        _ = Assert.Throws<NotSupportedException>(() => recordedInput.Equals((object)recordedInput));
        _ = Assert.Throws<NotSupportedException>(() => recordedInput.Equals(recordedInput));

        RecordedHostAction recordedHostAction = new()
        {
            LineNumber = 1,
            Action = "end-turn",
            OutsideStream = false,
            Counter = 0,
            Round = 0,
            Day = 1,
            AddsAtStart = 0,
            Adds = 1,
            AddFrames = 0,
        };
        _ = Assert.Throws<NotSupportedException>(() => recordedHostAction.GetHashCode());
        _ = Assert.Throws<NotSupportedException>(() => recordedHostAction.Equals((object)recordedHostAction));
        _ = Assert.Throws<NotSupportedException>(() => recordedHostAction.Equals(recordedHostAction));
    }

    // Boxes each struct and record of every product assembly whose GetHashCode carries the issue
    // 417 throw and requires the throw. A type that keeps Equals is checked for the hash throw only.
    // IdentityHashCarrierTests derives which types must carry it from the field graph.
    // A ref struct is not boxed. OperationPin stays on the stack. The test reads its Equals and
    // GetHashCode bodies for the issue 417 throw, so the default hash cannot run.
    [Fact]
    public void LiveObjectCarriersForbidEqualsAndGetHashCode()
    {
        int pinnedCount = 0;
        foreach (Assembly assembly in IdentityHashCarrierTests.ProductAssemblies())
        {
            foreach (Type type in LoadTypes(assembly))
            {
                if (type.IsByRefLike || !DeclaresIdentityHashBan(type))
                {
                    continue;
                }

                // Equals stays on the record classes whose hash throws. Skip that assertion there.
                // Other abstract types stay out of the boxed walk.
                // An abstract root cannot be allocated. A concrete derived record calls the root hash.
                bool bansEquality = DeclaresEqualityBan(type);
                if (type.IsAbstract && bansEquality)
                {
                    continue;
                }

                Type closedType = CloseOverEngineObject(type);
                if (closedType.IsByRefLike)
                {
                    continue;
                }

                object carrier;
                if (type.IsAbstract)
                {
                    Type? derivedType = null;
                    foreach (Type candidate in LoadTypes(assembly))
                    {
                        if (candidate == type || candidate.IsAbstract || candidate.IsGenericTypeDefinition)
                        {
                            continue;
                        }

                        if (type.IsAssignableFrom(candidate))
                        {
                            derivedType = candidate;
                            break;
                        }
                    }

                    Assert.NotNull(derivedType);
                    Type closedDerived = CloseOverEngineObject(derivedType);
                    carrier = closedDerived.IsValueType
                        ? Activator.CreateInstance(closedDerived)!
                        : RuntimeHelpers.GetUninitializedObject(closedDerived);
                }
                else
                {
                    carrier = closedType.IsValueType
                        ? Activator.CreateInstance(closedType)!
                        : RuntimeHelpers.GetUninitializedObject(closedType);
                }
                _ = Assert.Throws<NotSupportedException>(() => carrier.GetHashCode());
                if (bansEquality)
                {
                    _ = Assert.Throws<NotSupportedException>(() => carrier.Equals(carrier));
                    MethodInfo? equalsMethod = closedType.GetMethod(
                        "Equals",
                        bindingAttr: BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly,
                        binder: null,
                        types: [closedType],
                        modifiers: null);
                    if (equalsMethod is not null)
                    {
                        TargetInvocationException invocationException = Assert.Throws<TargetInvocationException>(
                            () => equalsMethod.Invoke(carrier, parameters: [carrier]));
                        _ = Assert.IsType<NotSupportedException>(invocationException.InnerException);
                    }
                }

                pinnedCount++;
            }
        }

        Assert.True(pinnedCount > 0);

        Type? operationPinType = typeof(Troop).GetNestedType(name: "OperationPin", bindingAttr: BindingFlags.Public | BindingFlags.NonPublic);
        Assert.NotNull(operationPinType);
        Assert.True(operationPinType.IsByRefLike);
        Assert.True(DeclaresEqualityBan(operationPinType));
        Assert.True(DeclaresIdentityHashBan(operationPinType));
    }

    private static void AssertObserverRecordForbidsEqualityAndHash(string nestedTypeName, object?[] arguments)
    {
        Type? recordType = typeof(TokenRecorder).GetNestedType(nestedTypeName, bindingAttr: BindingFlags.NonPublic);
        Assert.NotNull(recordType);
        ConstructorInfo constructor = recordType
            .GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Single(candidate => candidate.GetParameters().Length == arguments.Length);
        object instance = constructor.Invoke(arguments);
        _ = Assert.Throws<NotSupportedException>(() => instance.GetHashCode());
        _ = Assert.Throws<NotSupportedException>(() => instance.Equals(instance));
        MethodInfo? typedEquals = recordType.GetMethod("Equals", types: [recordType]);
        Assert.NotNull(typedEquals);
        TargetInvocationException invocationError = Assert.Throws<TargetInvocationException>(() => typedEquals.Invoke(instance, parameters: [instance]));
        _ = Assert.IsType<NotSupportedException>(invocationError.InnerException);
    }

    private static IEnumerable<Type> LoadTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return exception.Types.OfType<Type>();
        }
    }

    // A value-type parameter closes over int. Any other parameter closes over EngineObject.
    // When that argument violates a constraint, the closing uses an argument that implements
    // the constraint. The ordered-set stored entry and its probe are that case: their key is
    // IComparable of itself.
    private static Type CloseOverEngineObject(Type type)
    {
        if (!type.IsGenericTypeDefinition)
        {
            return type;
        }

        Type[] parameters = type.GetGenericArguments();
        Type[] arguments = new Type[parameters.Length];
        for (int i = 0; i < parameters.Length; i++)
        {
            bool hasValueConstraint = (parameters[i].GenericParameterAttributes & GenericParameterAttributes.NotNullableValueTypeConstraint) != 0;
            arguments[i] = hasValueConstraint ? typeof(int) : typeof(EngineObject);
        }

        try
        {
            return type.MakeGenericType(arguments);
        }
        catch (ArgumentException)
        {
            return type.MakeGenericType(ArgumentsThatMeetConstraints(parameters));
        }
    }

    private static Type[] ArgumentsThatMeetConstraints(Type[] parameters)
    {
        Type[] arguments = new Type[parameters.Length];
        bool[] ready = new bool[parameters.Length];
        for (int pass = 0; pass < parameters.Length; pass++)
        {
            bool progress = false;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (ready[i] || ConstraintsMentionUnreadyParameter(parameters[i], parameters: parameters, ready: ready))
                {
                    continue;
                }

                arguments[i] = ChooseClosedArgument(parameters[i], parameters: parameters, arguments: arguments);
                ready[i] = true;
                progress = true;
            }

            if (!progress)
            {
                break;
            }
        }

        for (int i = 0; i < ready.Length; i++)
        {
            if (!ready[i])
            {
                throw new InvalidOperationException($"No type argument meets the constraints of {parameters[i].Name}.");
            }
        }

        return arguments;
    }

    private static bool ConstraintsMentionUnreadyParameter(Type parameter, Type[] parameters, bool[] ready)
    {
        foreach (Type constraint in parameter.GetGenericParameterConstraints())
        {
            if (MentionsUnreadyParameter(constraint, parameter: parameter, parameters: parameters, ready: ready))
            {
                return true;
            }
        }

        return false;
    }

    private static bool MentionsUnreadyParameter(Type constraint, Type parameter, Type[] parameters, bool[] ready)
    {
        if (constraint.IsGenericParameter)
        {
            if (constraint == parameter)
            {
                return false;
            }

            int index = Array.IndexOf(parameters, value: constraint);
            return index >= 0 && !ready[index];
        }

        if (!constraint.IsGenericType)
        {
            return false;
        }

        foreach (Type argument in constraint.GetGenericArguments())
        {
            if (MentionsUnreadyParameter(argument, parameter: parameter, parameters: parameters, ready: ready))
            {
                return true;
            }
        }

        return false;
    }

    private static Type ChooseClosedArgument(Type parameter, Type[] parameters, Type[] arguments)
    {
        bool valueConstraint = (parameter.GenericParameterAttributes & GenericParameterAttributes.NotNullableValueTypeConstraint) != 0;
        Type preferred = valueConstraint ? typeof(int) : typeof(EngineObject);
        Type alternate = valueConstraint ? typeof(EngineObject) : typeof(int);
        Type[] candidates = [preferred, alternate, typeof(StableOrderedProbe)];
        foreach (Type candidate in candidates)
        {
            if (MeetsConstraints(parameter, candidate: candidate, parameters: parameters, arguments: arguments))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException($"No type argument meets the constraints of {parameter.Name}.");
    }

    private static bool MeetsConstraints(Type parameter, Type candidate, Type[] parameters, Type[] arguments)
    {
        GenericParameterAttributes attributes = parameter.GenericParameterAttributes;
        if ((attributes & GenericParameterAttributes.NotNullableValueTypeConstraint) != 0 && !candidate.IsValueType)
        {
            return false;
        }

        if ((attributes & GenericParameterAttributes.ReferenceTypeConstraint) != 0 && candidate.IsValueType)
        {
            return false;
        }

        if ((attributes & GenericParameterAttributes.DefaultConstructorConstraint) != 0
            && !candidate.IsValueType
            && candidate.GetConstructor(Type.EmptyTypes) is null)
        {
            return false;
        }

        foreach (Type constraint in parameter.GetGenericParameterConstraints())
        {
            Type closed = Substitute(constraint, parameter: parameter, candidate: candidate, parameters: parameters, arguments: arguments);
            if (closed.ContainsGenericParameters || !closed.IsAssignableFrom(candidate))
            {
                return false;
            }
        }

        return true;
    }

    private static Type Substitute(Type constraint, Type parameter, Type candidate, Type[] parameters, Type[] arguments)
    {
        if (constraint == parameter)
        {
            return candidate;
        }

        int index = Array.IndexOf(parameters, value: constraint);
        if (index >= 0)
        {
            return arguments[index] ?? throw new InvalidOperationException($"The argument for {constraint.Name} is not chosen yet.");
        }

        if (!constraint.IsGenericType)
        {
            return constraint;
        }

        Type[] genericArguments = constraint.GetGenericArguments();
        Type[] substituted = new Type[genericArguments.Length];
        for (int i = 0; i < genericArguments.Length; i++)
        {
            substituted[i] = Substitute(genericArguments[i], parameter: parameter, candidate: candidate, parameters: parameters, arguments: arguments);
        }

        return constraint.GetGenericTypeDefinition().MakeGenericType(substituted);
    }

    // A ref struct cannot be boxed, so the test reads the Equals body for the issue 417 throw.
    private static bool DeclaresEqualityBan(Type type)
    {
        BindingFlags bindingAttr = BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly;
        MethodInfo? objectEquals = type.GetMethod(
            "Equals",
            bindingAttr: bindingAttr,
            binder: null,
            types: [typeof(object)],
            modifiers: null);
        if (MethodBodyContains(type, method: objectEquals, marker: "does not support value equality"))
        {
            return true;
        }

        // A record can throw from Equals(T) while Equals(object) only forwards to it.
        MethodInfo? typedEquals = type.GetMethod(
            "Equals",
            bindingAttr: bindingAttr,
            binder: null,
            types: [type],
            modifiers: null);
        return MethodBodyContains(type, method: typedEquals, marker: "does not support value equality");
    }

    // Reads the GetHashCode body for the issue 417 throw. Invoking a keeper's hash takes an identity hash.
    private static bool DeclaresIdentityHashBan(Type type)
    {
        MethodInfo? hashMethod = type.GetMethod(
            "GetHashCode",
            bindingAttr: BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly,
            binder: null,
            types: Type.EmptyTypes,
            modifiers: null);
        return MethodBodyContains(type, method: hashMethod, marker: "does not support identity hashing");
    }

    private static bool MethodBodyContains(Type type, MethodInfo? method, string marker)
    {
        byte[]? il = method?.GetMethodBody()?.GetILAsByteArray();
        if (il is null)
        {
            return false;
        }

        for (int i = 0; i <= il.Length - 5; i++)
        {
            if (il[i] != 0x72)
            {
                continue;
            }

            int token = BitConverter.ToInt32(value: il, startIndex: i + 1);
            if ((token & 0xFF00_0000) != 0x7000_0000)
            {
                continue;
            }

            string text;
            try
            {
                text = type.Module.ResolveString(token);
            }
            catch (ArgumentException)
            {
                continue;
            }

            if (text.Contains(value: marker, comparisonType: StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static void InjectRawChild(CustomNode node, EngineObject child)
    {
        FieldInfo? field = null;
        for (Type? current = node.GetType(); current is not null && field is null; current = current.BaseType)
        {
            field = current.GetField("_children", bindingAttr: BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        }

        EngineObjectList list = (EngineObjectList)field!.GetValue(node)!;
        _ = list.Add(child);
    }

    private static IDisposable WithRecordingListener(List<string> failures) => TraceListenerRestore.Install(failures.Add);

    // The element for a carrier whose element parameter is IStableOrdered of int. No product
    // type implements IStableOrdered yet, so the carrier walk offers this probe as a candidate.
    private sealed class StableOrderedProbe : IStableOrdered<int>
    {
        public int StableKey => 0;
    }

    private sealed class ThrowingRule : InvariantRule
    {
        public override string Name => "throwing-test-rule";

        public override bool IsCheap => true;

        public override IEnumerable<InvariantViolation> Check(InvariantWorld world)
            => throw new InvalidOperationException("simulated rule failure");
    }

    private sealed class CapturingRule(bool isCheap, Action<InvariantWorld> inspect) : InvariantRule
    {
        public override string Name => "capturing-test-rule";

        public override bool IsCheap => isCheap;

        public override IEnumerable<InvariantViolation> Check(InvariantWorld world)
        {
            inspect(world);
            yield break;
        }
    }

    private sealed class CountingFields(IEnumerable<MapField> inner) : IEnumerable<MapField>
    {
        private readonly List<MapField> _fields = [.. inner];

        public int EnumerationCount { get; private set; }

        public IEnumerator<MapField> GetEnumerator()
        {
            EnumerationCount++;
            return _fields.GetEnumerator();
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class NestedParentTokenEvent() : TokenEvent(null!)
    {
        public override ExecuteResult Execute(TokenExecutor executor)
        {
            _ = executor.ExecuteTokenEvent(new TokenEvent(null) { Holder = EngineFixture.Engine });
            _ = executor.ExecuteTokenEvent(new TokenEvent(null) { Holder = EngineFixture.Engine });
            return ExecuteResult.Done;
        }
    }

    private static void AssertBroken(World world, string rule)
    {
        IReadOnlyList<InvariantViolation> violations = InvariantChecks.Check(world.Invariants);
        Assert.Contains(violations, violation => violation.Rule == rule);
        Assert.All(violations, violation =>
        {
            Assert.Equal(world.Map.Day, violation.Day);
            Assert.NotEmpty(violation.Subject);
            Assert.NotEmpty(violation.Message);
        });
    }

    // A strategic map of three by three fields with the independent player and player 1, set as
    // the current map for the case.
    private sealed class World : IDisposable
    {
        private readonly IDisposable _mapScope;
        private readonly UnitResource _resource = new(null) { Holder = EngineFixture.Engine };
        private int _nextUnitId = 1;

        public World()
        {
            Map = new StrategicMap(null, holder: EngineFixture.Engine) { Day = 3 };
            MapContainer container = new(null) { Holder = EngineFixture.Engine };
            MapLevel level = new(container);
            level.CreateMapFieldList(3, 3);
            Map.MapContainer = container;
            for (int slot = 0; slot < Map.Players.Count; slot++)
            {
                Map.Players[slot].PlayerIndex = PlayerId.FromInt32(slot);
            }

            _mapScope = EngineFixture.UseMap(Map);
        }

        public StrategicMap Map { get; }

        public InvariantWorld Invariants => InvariantWorld.Of(Map);

        public MapField Field(int x, int y) => Map.MapContainer.GetField(x, y, level: 0);

        public Unit NewUnit(PlayerId player)
        {
            Unit unit = new(null) { Holder = EngineFixture.Engine, UnitResource = _resource, Player = player, UnitId = _nextUnitId++ };
            unit.SetHitPoints(3);
            unit.SetMovePoints(10);
            return unit;
        }

        public Unit NewWalkingUnit(PlayerId player)
        {
            Unit unit = new WalkingUnit(null) { Holder = EngineFixture.Engine, UnitResource = _resource, Player = player, UnitId = _nextUnitId++ };
            unit.SetHitPoints(3);
            unit.SetMovePoints(10);
            return unit;
        }

        private sealed class WalkingUnit(CustomNode? owner) : Unit(owner)
        {
            public override MoveTypes GetMoveTypes() => MoveTypes.Walking;
        }

        public void Register(Troop troop)
        {
            troop.UnitStatus |= UnitStatuses.Registered | UnitStatuses.Activated;
            Map.UnitControl.UnitTable.Add(troop.UnitId, value: troop);
            Map.UnitControl.Units.Add(troop);
        }

        public void Unregister(Troop troop)
        {
            troop.UnitStatus &= ~(UnitStatuses.Registered | UnitStatuses.Activated);
            _ = Map.UnitControl.UnitTable.Remove(troop.UnitId);
            _ = Map.UnitControl.Units.Remove(troop);
        }

        public void Join(Army army, Unit unit) => JoinTroop(army, troop: unit);

        public void JoinHero(Army army, Hero hero) => JoinTroop(army, troop: hero);

        private void JoinTroop(Army army, Troop troop)
        {
            ArmyStatuses previous = army.Status;
            army.Status = previous & ~ArmyStatuses.Activated;
            _ = army.AddChild(troop);
            troop.SetOwnerWithoutNotify(army);
            army.Status = previous;
            Register(troop);
        }

        // An activated army of one unit on the field, in its player's army list.
        public (Army Army, Unit Unit) PlaceArmy(int x, int y, PlayerId player)
        {
            MapField field = Field(x, y);
            ArmyHexSprite sprite = new(null) { Holder = EngineFixture.Engine };
            _ = field.AddHexSprite(sprite, hexNumber: 0);
            sprite.SetOwnerWithoutNotify(field);
            Army army = sprite.Army;
            army.Player = player;
            army.Location = field.Location;
            army.Status |= ArmyStatuses.Activated;
            Unit unit = NewUnit(player);
            Join(army, unit: unit);
            _ = Map.Players[player].Armies.AddChild(army);
            return (army, unit);
        }

        public void DisposeLeavingStaleReferences(Army army)
        {
            HexSpriteMapStatuses previous = Map.Status;
            Map.Status |= HexSpriteMapStatuses.Destroying;
            try
            {
                army.Dispose();
            }
            finally
            {
                Map.Status = previous;
            }
        }

        public void Dispose() => _mapScope.Dispose();
    }
}
