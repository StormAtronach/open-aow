using Aow.Engine.Nodes;
using Aow.Game.AI;
using Aow.Game.AI.Groups;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Abilities.Passive;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

[Collection("Engine")]
[EngineState]
public sealed class OriginalAIBugTests
{
    [Theory]
    [InlineData(false, true, 80, 1)]
    [InlineData(true, false, 100, 0)]
    public void ResearchAffordabilityUsesResearchPrices(bool emulatesOriginalBugs, bool expectedResult, int expectedGold, int expectedResearchCalls)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using Player player = new(null) { Holder = EngineFixture.Engine };
        player.AIBudget.Gold = 100;
        using ResearchProductionControl production = new(null) { Holder = EngineFixture.Engine };
        _ = player.ProductionControls.Add(production);
        using AutoProduceAIPlayerAction action = new(null) { Holder = EngineFixture.Engine, Control = player.AIControl };

        bool result = action.ExecuteResearch(production, index: 0);

        Assert.Equal(expectedResult, actual: result);
        Assert.Equal(expectedGold, actual: player.AIBudget.Gold);
        Assert.Equal(expectedResearchCalls, actual: production.ResearchCalls);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 5)]
    public void ManaReturnsAreWeightedByReservedMana(bool emulatesOriginalBugs, int expectedSecondMana)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using AIBudgetManager manager = new(null) { Holder = EngineFixture.Engine };
        AIBudget first = new(null) { Holder = EngineFixture.Engine, Gold = 10, Mana = 0 };
        first.SetOwner(manager.Budgets);
        AIBudget second = new(null) { Holder = EngineFixture.Engine, Gold = 0, Mana = 6 };
        second.SetOwner(manager.Budgets);

        manager.ReturnFromBudgets(gold: 0, mana: 6);

        Assert.Equal(0, actual: first.Mana);
        Assert.Equal(expectedSecondMana, actual: second.Mana);
    }

    [Theory]
    [InlineData(false, 20)]
    [InlineData(true, 10)]
    public void TheNextTransportGapUsesItsOwnDestination(bool emulatesOriginalBugs, int expectedX)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using MapScope map = new();
        using AIMoveControlSettings settings = new(null) { Holder = EngineFixture.Engine };
        using AIMoveControl control = new(null) { Holder = EngineFixture.Engine };
        control.Initialize(settings);
        settings.TransportSource = new MapCoordinate(10, 11, 0);
        settings.TransportDestination = new MapCoordinate(20, 21, 0);
        SetField(control, name: "_state", value: 2);
        SetField(control, name: "_multipleTransportGaps", value: true);
        MoveControlSettings pathSettings = GetField<MoveControlSettings>(control, name: "_pathSettings");
        pathSettings.SetSourcePosition(0, 0, level: 0);
        pathSettings.SetDestinationPosition(0, 0, level: 0);
        SetField(map.Map.AIExecutor, name: "_processTimeUsed", value: 4_999);

        control.ProcessTransporterCanMove();

        Assert.Equal(expectedX, actual: pathSettings.Destination.X);
        Assert.Equal(emulatesOriginalBugs ? 11 : 21, actual: pathSettings.Destination.Y);
    }

    [Theory]
    [InlineData(1, false, AIMoveExecutorUnitStatus.Failed)]
    [InlineData(1, true, AIMoveExecutorUnitStatus.Queued)]
    [InlineData(2, false, AIMoveExecutorUnitStatus.Failed)]
    [InlineData(2, true, AIMoveExecutorUnitStatus.Queued)]
    public void AMissingSourceArmyFailsItsQueuedUnits(int moveCount, bool emulatesOriginalBugs, AIMoveExecutorUnitStatus expectedStatus)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using MapScope map = new();
        using TestUnit troop = CreateUnit();
        using AIMoveExecutor executor = new(null) { Holder = EngineFixture.Engine };
        AIMoveExecutorUnit firstEntry = executor.AddUnit(troop);
        QueueMoveWithoutArmy(executor, entry: firstEntry);
        AIMoveExecutorUnit? secondEntry = null;
        using TestUnit? secondTroop = moveCount == 2 ? CreateUnit(unitId: 2) : null;
        if (moveCount == 2)
        {
            secondEntry = executor.AddUnit(secondTroop!);
            QueueMoveWithoutArmy(executor, entry: secondEntry);
        }

        executor.ProcessExecuteMoves();

        Assert.Equal(expectedStatus, actual: firstEntry.Status);
        if (secondEntry is not null)
        {
            Assert.Equal(expectedStatus, actual: secondEntry.Status);
        }

        Assert.Equal(0, actual: executor.Moves!.Count);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void PerTypeProductionRequirementsReachActivation(bool emulatesOriginalBugs, bool expectedComplete)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using AIGroupControl groupControl = CreateGroupControl();
        using AIGroupProductionControl production = new(null) { Holder = EngineFixture.Engine };
        production.Reset();
        SetRemainingStrength(production, strength: 3);
        production.SetProduceStrength(DamageType.Fire, strength: 9);

        production.Reset();

        Assert.Equal(0, actual: production.GetProduceStrength(DamageType.Fire));
        Assert.Equal(emulatesOriginalBugs ? 3 : 0, actual: GetRemainingStrength(production));
        SetRemainingStrength(production, strength: 0);
        production.SetProduceStrength(DamageType.Fire, strength: 7);
        _ = production.Activate(groupControl);
        Assert.Equal(expectedComplete, actual: production.Complete);
        Assert.Equal(emulatesOriginalBugs ? 0 : 7, actual: GetRemainingStrength(production));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void PerTypeCooperationRequirementsReachActivation(bool emulatesOriginalBugs, bool expectedComplete)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using AIGroupControl groupControl = CreateGroupControl();
        using AIGroupCooperationControl cooperation = new(null) { Holder = EngineFixture.Engine };
        cooperation.Reset();
        SetRemainingStrength(cooperation, strength: 3);
        cooperation.SetCooperateStrength(DamageType.Fire, strength: 9);

        cooperation.Reset();

        Assert.Equal(0, actual: cooperation.GetCooperateStrength(DamageType.Fire));
        Assert.Equal(emulatesOriginalBugs ? 3 : 0, actual: GetRemainingStrength(cooperation));
        SetRemainingStrength(cooperation, strength: 0);
        cooperation.SetCooperateStrength(DamageType.Fire, strength: 7);
        cooperation.Superiority = -1;
        _ = cooperation.Activate(groupControl);
        Assert.Equal(expectedComplete, actual: cooperation.Complete);
        Assert.Equal(emulatesOriginalBugs ? 0 : 7, actual: GetRemainingStrength(cooperation));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void PerTypeRecruitmentRequirementsResetAndReachActivation(bool emulatesOriginalBugs, bool expectedComplete)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using AIGroupControl groupControl = CreateGroupControl();
        using AIGroupRecruitControl recruitment = new(null) { Holder = EngineFixture.Engine };
        recruitment.Reset();
        SetRemainingStrength(recruitment, strength: 3);
        recruitment.SetRecruitStrength(DamageType.Fire, strength: 9);

        recruitment.Reset();

        Assert.Equal(emulatesOriginalBugs ? 9 : 0, actual: recruitment.GetRecruitStrength(DamageType.Fire));
        Assert.Equal(emulatesOriginalBugs ? 3 : 0, actual: GetRemainingStrength(recruitment));
        SetRemainingStrength(recruitment, strength: 0);
        recruitment.SetRecruitStrength(DamageType.Fire, strength: 7);
        _ = recruitment.Activate(groupControl);
        Assert.Equal(expectedComplete, actual: recruitment.Complete);
        Assert.Equal(emulatesOriginalBugs ? 0 : 7, actual: GetRemainingStrength(recruitment));
    }

    [Theory]
    [InlineData(false, 5, 11)]
    [InlineData(true, 33, 18)]
    public void ProductionUpkeepAccumulatesOnlyUpkeep(bool emulatesOriginalBugs, int expectedGoldUpkeep, int expectedManaUpkeep)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using AIGroupProductionControl production = new(null) { Holder = EngineFixture.Engine };
        production.Reset();

        AddProduction(production, gold: 10, goldUpkeep: 2, mana: 4, manaUpkeep: 5);
        AddProduction(production, gold: 20, goldUpkeep: 3, mana: 8, manaUpkeep: 6);

        Assert.Equal(expectedGoldUpkeep, actual: GetField<int>(production, name: "_goldUpkeep"));
        Assert.Equal(expectedManaUpkeep, actual: GetField<int>(production, name: "_manaUpkeep"));
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    public void ProductionRandomDrawIncludesTheLastCandidate(bool emulatesOriginalBugs, int expectedMovePoints)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using GamePack pack = GamePack.Create(null, holder: EngineFixture.Engine);
        using IDisposable packScope = EngineFixture.UsePack(pack);
        pack.AbilityControl.RegisterAbility(PassiveAbilities.CreateMovementAbility(AbilityId.Walking, name: "Walking", moveTypes: MoveTypes.Walking, engine: EngineFixture.Engine));
        pack.AbilityControl.RegisterAbility(new StrikeAbility(null, holder: EngineFixture.Engine));
        pack.AbilityControl.RegisterAbility(new TransportAbility(null, holder: EngineFixture.Engine));
        UnitResource resource = new(null) { Holder = EngineFixture.Engine };
        SetField(resource, name: "<Alignment>k__BackingField", value: Alignment.Good);
        _ = resource.Abilities[(int)Unit.Rank.None].ExpandAbility(AbilityId.Walking);
        _ = resource.Abilities[(int)Unit.Rank.None].ExpandAbility(AbilityId.Strike);
        resource.SetOwner(pack.UnitResources);
        RaceResource raceResource = new(null) { Holder = EngineFixture.Engine };
        SetField(raceResource, name: "<Alignments>k__BackingField", value: AlignmentTables.GoodAlignments);
        raceResource.SetOwner(pack.RaceResources);
        using MapScope map = new();
        map.Map.Races.Update();
        map.Map.Races.ResetDefaultRelations();
        map.Map.Races.ResetPlayerRelations();
        map.Map.Races.GetRace(0).SetPlayerRelationValue(PlayerId.FromInt32(1), value: 100);
        map.Map.DefendersSeed = 25;
        EngineFixture.Engine.Random.Seed = 25;
        using AIGroupControl groupControl = CreateGroupControl();
        groupControl.Group.Player = PlayerId.FromInt32(1);
        groupControl.Group.IndependentRelation = 0;
        using FreeProductionControl firstControl = new(null) { Holder = EngineFixture.Engine };
        using FreeProductionControl secondControl = new(null) { Holder = EngineFixture.Engine };
        using FreeProductionControl thirdControl = new(null) { Holder = EngineFixture.Engine };
        AddProductionLocation(groupControl, productionControl: firstControl, movePoints: 0);
        AddProductionLocation(groupControl, productionControl: secondControl, movePoints: 1);
        AddProductionLocation(groupControl, productionControl: thirdControl, movePoints: 2);
        using AIGroupProductionControl production = new(null) { Holder = EngineFixture.Engine };
        production.Reset();
        SetField(production, name: "_priorityRange", value: 100);
        production.ProduceStrength = 1;
        _ = production.Activate(groupControl);
        production.Mode = AIGroupProductionControlMode.None;

        map.Map.SynchronizeBegin();
        try
        {
            _ = production.Process();
        }
        finally
        {
            map.Map.SynchronizeEnd();
        }

        AIGroupUnitProduction selectedProduction = Assert.Single(production.Productions);
        Assert.Equal(expectedMovePoints, actual: selectedProduction.ProductionLocation.MovePoints);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AUsefulPerTypeProductionCandidateGetsItsPriority(bool emulatesOriginalBugs)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using AIGroupControl groupControl = CreateGroupControl();
        using AIGroupProductionControl production = new(null) { Holder = EngineFixture.Engine };
        production.Reset();
        SetField(production, name: "_control", value: groupControl);
        SetRemainingStrength(production, strength: 1);
        using TestUnit unit = CreateUnit();
        int rosterPriority = RosterTables.GetUnitIndexAIPriority(unit.UnitResource.UnitResourceIndex(), player: groupControl.Group.Player, relation: groupControl.Group.IndependentRelation, engine: EngineFixture.Engine);
        Assert.Equal(-1, actual: rosterPriority);

        int priority = production.UnitProductionPriority(unit);

        Assert.Equal(emulatesOriginalBugs ? -1 : rosterPriority - 1, actual: priority);
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 0)]
    public void CooperationMoveDaysIncludeTheFirstGroup(bool emulatesOriginalBugs, int expectedDays)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using AIGroup firstGroup = CreateGroup(moves: 10);
        using AIGroup secondGroup = CreateGroup(moves: 10);
        using AIGroupCooperationControl cooperation = new(null) { Holder = EngineFixture.Engine };
        AIRecruitmentGroup first = new(null) { Holder = EngineFixture.Engine, MovePoints = 25 };
        first.SetGroup(firstGroup);
        _ = cooperation.Groups.AddChild(first);
        AIRecruitmentGroup second = new(null) { Holder = EngineFixture.Engine, MovePoints = 5 };
        second.SetGroup(secondGroup);
        _ = cooperation.Groups.AddChild(second);

        Assert.Equal(expectedDays, actual: cooperation.GetCooperateMoveDays());
    }

    [Theory]
    [InlineData(22, 18, false, true)]
    [InlineData(22, 18, true, false)]
    [InlineData(18, 22, false, true)]
    [InlineData(18, 22, true, true)]
    public void CooperationUsesTheStrongerAdvantage(int firstAdvantage, int secondAdvantage, bool emulatesOriginalBugs, bool expectedValid)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using MapScope map = new();
        AddBattleStrength(map, location: new MapCoordinate(0, 0, 0), strength: firstAdvantage);
        AddBattleStrength(map, location: new MapCoordinate(20, 20, 0), strength: secondAdvantage);
        using AIGroupControl groupControl = CreateLocatedGroupControl(new MapCoordinate(20, 20, 0));
        using AIGroup candidateGroup = CreateLocatedGroup(new MapCoordinate(0, 0, 0));
        using AIGroupControlTarget target = new(null) { Holder = EngineFixture.Engine };
        using AIGroupCooperationControl cooperation = new(null) { Holder = EngineFixture.Engine };
        _ = cooperation.Setup(groupControl, target);
        _ = cooperation.Activate(groupControl);
        AIRecruitmentGroup candidate = new(null)
        {
            Holder = EngineFixture.Engine,
            MovePoints = 100,
            PathStrength = 1_000,
        };
        candidate.SetGroup(candidateGroup);

        bool valid = cooperation.ValidCooperationGroup(candidate);

        Assert.Equal(expectedValid, actual: valid);
    }

    [Theory]
    [InlineData(10, int.MinValue)]
    [InlineData(0, 100)]
    public void TargetPriorityWithZeroMovesIsUnreachableAtAPositiveDistance(int movePoints, int expectedPriority)
    {
        using MapScope map = new();
        using AIGroupControl groupControl = CreateGroupControl(moves: 0);
        using AIGroupTargetSelector selector = new(null) { Holder = EngineFixture.Engine };
        SetField(selector, name: "<GroupControl>k__BackingField", value: groupControl);
        selector.Reset();
        using AIGroupControlTarget target = new(null)
        {
            Holder = EngineFixture.Engine,
            MovePoints = movePoints,
            Data = new AITargetData { Priority = 100 },
        };

        Assert.Equal(expectedPriority, actual: selector.GetTargetSetupPriority(target));
    }

    [Fact]
    public void ZeroMoveTargetSetupSortsTheUnreachableTargetLast()
    {
        using MapScope map = new();
        MapField field = map.Map.MapContainer.GetField(0, 0, level: 0);
        _ = field.AddHexSprite(new AITargetSprite { Holder = EngineFixture.Engine }, hexNumber: 0);
        using AIGroupControl groupControl = CreateGroupControl(moves: 0);
        AIGroupControlTarget reachableTarget = new(null)
        {
            Holder = EngineFixture.Engine,
            Location = new MapCoordinate(0, 0, 0),
            MovePoints = 0,
        };
        groupControl.Targets.Add(reachableTarget);
        AIGroupControlTarget unreachableTarget = new(null)
        {
            Holder = EngineFixture.Engine,
            Location = new MapCoordinate(0, 0, 0),
            MovePoints = 10,
        };
        groupControl.Targets.Add(unreachableTarget);
        using AIGroupTargetSelector selector = new(null) { Holder = EngineFixture.Engine };
        SetField(selector, name: "<GroupControl>k__BackingField", value: groupControl);
        selector.Reset();

        _ = selector.Activate(groupControl);

        Assert.Equal(int.MinValue, actual: unreachableTarget.DataA);
        Assert.Same(reachableTarget, groupControl.Targets.GetTargets(0));
        Assert.Same(unreachableTarget, groupControl.Targets.GetTargets(1));
    }

    [Theory]
    [InlineData(AIGroupTargetingModes.Cooperate, false)]
    [InlineData(AIGroupTargetingModes.Cooperate, true)]
    [InlineData(AIGroupTargetingModes.Recruit, false)]
    [InlineData(AIGroupTargetingModes.Recruit, true)]
    [InlineData(AIGroupTargetingModes.Produce, false)]
    [InlineData(AIGroupTargetingModes.Produce, true)]
    public void ZeroMoveTargetProcessKeepsTheUnreachableRank(AIGroupTargetingModes targetingMode, bool includeReachableTarget)
    {
        using GamePack pack = GamePack.Create(null, holder: EngineFixture.Engine);
        using IDisposable packScope = EngineFixture.UsePack(pack);
        pack.AbilityControl.RegisterAbility(PassiveAbilities.CreateMovementAbility(AbilityId.Walking, name: "Walking", moveTypes: MoveTypes.Walking, engine: EngineFixture.Engine));
        pack.AbilityControl.RegisterAbility(new StrikeAbility(null, holder: EngineFixture.Engine));
        pack.AbilityControl.RegisterAbility(new TransportAbility(null, holder: EngineFixture.Engine));
        UnitResource resource = new(null) { Holder = EngineFixture.Engine };
        SetField(resource, name: "<Alignment>k__BackingField", value: Alignment.Good);
        _ = resource.Abilities[(int)Unit.Rank.None].ExpandAbility(AbilityId.Walking);
        _ = resource.Abilities[(int)Unit.Rank.None].ExpandAbility(AbilityId.Strike);
        resource.SetOwner(pack.UnitResources);
        RaceResource raceResource = new(null) { Holder = EngineFixture.Engine };
        SetField(raceResource, name: "<Alignments>k__BackingField", value: AlignmentTables.GoodAlignments);
        raceResource.SetOwner(pack.RaceResources);
        using MapScope map = new();
        map.Map.Races.Update();
        map.Map.Races.ResetDefaultRelations();
        map.Map.Races.ResetPlayerRelations();
        map.Map.Races.GetRace(0).SetPlayerRelationValue(PlayerId.FromInt32(1), value: 100);
        map.Map.DefendersSeed = 25;
        EngineFixture.Engine.Random.Seed = 25;
        MapField field = map.Map.MapContainer.GetField(0, 0, level: 0);
        _ = field.AddHexSprite(new AITargetSprite { Holder = EngineFixture.Engine }, hexNumber: 0);
        AddBattleStrength(map, location: new MapCoordinate(0, 0, 0), strength: 1);
        using AIGroupControl groupControl = CreateGroupControl(moves: 0);
        using AIGroup candidateGroup = CreateLocatedGroup(new MapCoordinate(0, 0, 0));
        AIRecruitmentGroup recruitmentGroup = new(null)
        {
            Holder = EngineFixture.Engine,
            Location = new MapCoordinate(0, 0, 0),
        };
        recruitmentGroup.SetGroup(candidateGroup);
        groupControl.RecruitmentGroups.Add(recruitmentGroup);
        using FreeProductionControl productionControl = new(null) { Holder = EngineFixture.Engine, ProductionTime = 1 };
        if (targetingMode == AIGroupTargetingModes.Produce)
        {
            AddProductionLocation(groupControl, productionControl, movePoints: 0);
        }

        AIGroupControlTarget unreachableTarget = new(null)
        {
            Holder = EngineFixture.Engine,
            Location = new MapCoordinate(0, 0, 0),
            MovePoints = 10,
        };
        groupControl.Targets.Add(unreachableTarget);
        AIGroupControlTarget? reachableTarget = null;
        if (includeReachableTarget)
        {
            reachableTarget = new AIGroupControlTarget(null)
            {
                Holder = EngineFixture.Engine,
                Location = new MapCoordinate(0, 0, 0),
                MovePoints = 0,
            };
            groupControl.Targets.Add(reachableTarget);
        }

        using AIGroupTargetSelector selector = new(null) { Holder = EngineFixture.Engine };
        selector.Reset();
        selector.Mode = targetingMode;
        _ = selector.Activate(groupControl);
        for (int step = 0; step < 100 && selector.State != 20 && selector.State != -1; step++)
        {
            _ = selector.Process();
        }

        Assert.Equal(20, actual: selector.State);
        Assert.Equal(int.MinValue, actual: unreachableTarget.DataA);
        AIGroupControlTarget selectedTarget = GetField<AIGroupControlTarget>(selector, name: "_target");
        Assert.Same(includeReachableTarget ? reachableTarget : unreachableTarget, selectedTarget);
    }

    [Fact]
    public void TargetPriorityTruncatesDaysWithoutRoundingThemUp()
    {
        using MapScope map = new();
        using AIGroupControl groupControl = CreateGroupControl(moves: -2);
        using AIGroupTargetSelector selector = new(null) { Holder = EngineFixture.Engine };
        SetField(selector, name: "<GroupControl>k__BackingField", value: groupControl);
        selector.Reset();
        using AIGroupControlTarget target = new(null)
        {
            Holder = EngineFixture.Engine,
            MovePoints = -3,
            Data = new AITargetData { Priority = 100 },
        };

        Assert.Equal(50, actual: selector.GetTargetSetupPriority(target));
    }

    [Theory]
    [InlineData(0, 10, true, 10)]
    [InlineData(10, 0, false, 10)]
    [InlineData(4, 10, false, 0)]
    public void TargetOverlapTreatsAZeroMoveGroupAsUnreachable(int otherMoves, int currentMoves, bool expectedValid, int movePoints)
    {
        using MapScope map = new();
        using AIGroupControl groupControl = CreateGroupControl(moves: currentMoves);
        AIGroup other = CreateGroup(moves: otherMoves);
        other.TargetType = AIGroupTargetStatus.Execute;
        other.TargetLocation = new MapCoordinate(0, 0, 0);
        other.TargetMovePoints = movePoints;
        other.Status = AIGroupStatuses.Done;
        _ = map.Map.Players[1].AIGroups.AddChild(other);
        using AIGroupTargetSelector selector = new(null) { Holder = EngineFixture.Engine };
        SetField(selector, name: "<GroupControl>k__BackingField", value: groupControl);
        using AIGroupControlTarget target = new(null)
        {
            Holder = EngineFixture.Engine,
            Location = new MapCoordinate(0, 0, 0),
            MovePoints = movePoints,
        };

        Assert.Equal(expectedValid, actual: selector.ValidateTargetOverlap(groupControl.Group, target: target));
    }

    [Theory]
    [InlineData(false, -1, 5)]
    [InlineData(true, 4, -1)]
    public void MoveSettingsClearTheTransportDestinationX(bool emulatesOriginalBugs, int expectedX, int expectedY)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using AIMoveControlSettings settings = new(null)
        {
            Holder = EngineFixture.Engine,
            TransportDestination = new MapCoordinate(4, 5, 2),
        };

        settings.Clear();

        Assert.Equal(new MapCoordinate((sbyte)expectedX, (sbyte)expectedY, 2), actual: settings.TransportDestination);
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 3)]
    public void TargetTrimmingKeepsExactlyTheLimit(bool emulatesOriginalBugs, int expectedCount)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using MapScope map = new();
        using AIGroupControl groupControl = CreateGroupControl();
        using AIGroupTargetSelector selector = new(null) { Holder = EngineFixture.Engine };
        SetField(selector, name: "<GroupControl>k__BackingField", value: groupControl);
        SetField(selector, name: "_targetLimit", value: 2);
        MapField field = map.Map.MapContainer.GetField(0, 0, level: 0);
        _ = field.AddHexSprite(new AITargetSprite { Holder = EngineFixture.Engine }, hexNumber: 0);
        for (int i = 0; i < 4; i++)
        {
            groupControl.Targets.Add(new AIGroupControlTarget(null) { Holder = EngineFixture.Engine, Location = new MapCoordinate(0, 0, 0) });
        }

        _ = selector.Activate(groupControl);

        Assert.Equal(expectedCount, actual: groupControl.Targets.Count);
    }

    [Theory]
    [InlineData(0, false, 2)]
    [InlineData(0, true, 1)]
    [InlineData(1, false, 2)]
    [InlineData(1, true, 2)]
    public void WanderResumeAcceptsColumnZero(int x, bool emulatesOriginalBugs, int expectedState)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using MapScope map = new();
        using AIGroupControl groupControl = CreateGroupControl();
        groupControl.Group.TargetLocation = new MapCoordinate((sbyte)x, 1, 0);
        groupControl.Group.TargetMode = 1;
        using AIGroupWanderControl wander = new(null) { Holder = EngineFixture.Engine };
        _ = wander.Activate(groupControl);
        MoveControl previousMoveControl = map.Map.MoveControl;
        using WanderMoveControl moveControl = new(map.Map);
        SetField(map.Map, name: "<MoveControl>k__BackingField", value: moveControl);
        try
        {
            _ = wander.Process();
        }
        finally
        {
            SetField(map.Map, name: "<MoveControl>k__BackingField", value: previousMoveControl);
        }

        Assert.Equal(expectedState, actual: wander.State);
    }

    // Issue 657, deviations.md section 152. A sunk ship is no longer registered. The states 20, 22 and 32 read
    // the ship of the target, and the unchanged port failed there and ended the group's day.
    [Theory]
    [InlineData(20)]
    [InlineData(22)]
    [InlineData(32)]
    public void ASunkShipDropsTheTargetAndTheNextOneIsTaken(int state)
    {
        using MapScope map = new();
        (AIGroupControl groupControl, AIGroupTargetSelector selector, AIGroupControlTarget shipTarget, AIGroupControlTarget landTarget) = SelectShipTarget(map, state);
        using AIGroupControl controlScope = groupControl;
        using AIGroupTargetSelector selectorScope = selector;

        selector.Validate();

        Assert.Equal(-1, actual: groupControl.Targets.IndexOfChild(shipTarget));
        Assert.Equal(10, actual: selector.State);
        _ = selector.Process();
        Assert.Same(landTarget, GetField<AIGroupControlTarget>(selector, name: "_target"));
        Assert.Equal(20, actual: selector.State);
    }

    // The last target needs the sunk ship, so the group ends its search as it does without any target.
    [Theory]
    [InlineData(20)]
    [InlineData(22)]
    [InlineData(32)]
    public void ASunkShipOfTheLastTargetEndsTheSearch(int state)
    {
        using MapScope map = new();
        (AIGroupControl groupControl, AIGroupTargetSelector selector, _, AIGroupControlTarget landTarget) = SelectShipTarget(map, state);
        using AIGroupControl controlScope = groupControl;
        using AIGroupTargetSelector selectorScope = selector;
        _ = groupControl.Targets.RemoveChild(landTarget);

        Assert.False(selector.MainProcess());

        Assert.Equal(AIGroupTargetingStatus.NoTargetsFound, actual: selector.TargetStatus);
        Assert.Null(groupControl.Group.TargetLocation);
        Assert.Null(groupControl.Group.Transporter);
    }

    // A ship that is there keeps the target. A ship that was sunk or changed its player is gone.
    [Theory]
    [InlineData(true, 1, true)]
    [InlineData(true, 2, false)]
    [InlineData(false, 1, false)]
    public void SetupTargetTakesOnlyAShipOfTheGroup(bool isRegistered, int shipPlayer, bool expectedResult)
    {
        using MapScope map = new();
        using AIGroupControl groupControl = CreateGroupControl();
        AIGroup group = groupControl.Group;
        TestUnit ship = CreateUnit(unitId: ShipId);
        ship.Player = PlayerId.FromInt32(shipPlayer);
        if (isRegistered)
        {
            map.Map.UnitControl.RegisterUnit(ship);
        }

        using AIGroupControlTarget target = new(null)
        {
            Holder = EngineFixture.Engine,
            Location = new MapCoordinate(0, 0, 0),
            TransporterId = ShipId,
        };

        bool fromTarget = group.SetupTarget(target, targetType: AIGroupTargetStatus.Execute, mode: 0);
        MapCoordinate? locationFromTarget = group.TargetLocation;
        Troop? shipFromTarget = group.Transporter;
        bool fromLocation = group.SetupTarget(target.Location, movePoints: 0, targetType: AIGroupTargetStatus.Execute, mode: 0, transporterId: ShipId, gold: 0, mana: 0);

        Assert.Equal(expectedResult, actual: fromTarget);
        Assert.Equal(expectedResult, actual: fromLocation);
        Assert.Equal(expectedResult ? target.Location : MapCoordinate.None, actual: locationFromTarget);
        Assert.Equal(locationFromTarget, actual: group.TargetLocation);
        Assert.Same(expectedResult ? ship : null, shipFromTarget);
        Assert.Same(shipFromTarget, group.Transporter);
        _ = group.SetupTarget(null, targetType: AIGroupTargetStatus.None, mode: 0);
    }

    // Issue 657, deviations.md section 153. A move that throws ends as an invalidated move, and the group plans
    // anew. A plan that throws every time went on like this for ever in the unchanged port.
    [Fact]
    public void AMoveThatFailsAgainWithoutProgressEndsTheDayOfTheGroup()
    {
        using MapScope map = new();
        using AIGroupControl groupControl = CreateGroupControl();
        using AIMoveExecutor executor = new(null) { Holder = EngineFixture.Engine };
        SetField(groupControl, name: "MoveExecutor", value: executor);

        int plans = 0;
        while (!groupControl.Group.Status.Contains(AIGroupStatuses.Done) && plans < 20)
        {
            plans++;
            FailMove(groupControl, executor);
        }

        Assert.Equal(FailedMoveLimit, actual: plans);
        Assert.Equal(-1, actual: groupControl.State);
    }

    // A move that another change of the world ends is no failure, and it is no progress either. The group plans on
    // after it, and the failures before and after it count together, so a plan that has both kinds of move ends too.
    [Fact]
    public void AMoveThatEndsWithoutAFailureDoesNotHideTheFailedOnes()
    {
        using MapScope map = new();
        using AIGroupControl groupControl = CreateGroupControl();
        using AIMoveExecutor executor = new(null) { Holder = EngineFixture.Engine };
        SetField(groupControl, name: "MoveExecutor", value: executor);

        for (int failure = 1; failure < FailedMoveLimit; failure++)
        {
            FailMove(groupControl, executor);
            Assert.Equal(0, actual: groupControl.State);
            Assert.False(groupControl.Group.Status.Contains(AIGroupStatuses.Done));

            groupControl.State = 5;
            groupControl.ResetME();
            executor.Status = AIMoveExecutorStatus.Busy;
            executor.InvalidateMove(null, selection: 0);
            Assert.False(executor.Process());
            Assert.False(executor.HasFailed);
            Assert.Equal(0, actual: groupControl.State);
            Assert.False(groupControl.Group.Status.Contains(AIGroupStatuses.Done));
        }

        FailMove(groupControl, executor);

        Assert.True(groupControl.Group.Status.Contains(AIGroupStatuses.Done));
        Assert.Equal(-1, actual: groupControl.State);
    }

    // A group that moved between two failures is not stuck, so it plans again as in the original.
    [Fact]
    public void AMoveThatFailsAfterProgressIsPlannedAgain()
    {
        using MapScope map = new();
        using AIGroupControl groupControl = CreateGroupControl();
        using AIMoveExecutor executor = new(null) { Holder = EngineFixture.Engine };
        SetField(groupControl, name: "MoveExecutor", value: executor);
        Troop troop = groupControl.Group.Units.GetUnit(0);

        // The unit has 10 move points, so there are more failures than the limit.
        for (int movePoints = troop.Moves; movePoints > 0; movePoints--)
        {
            troop.SetMovePoints(movePoints);
            FailMove(groupControl, executor);
            Assert.Equal(0, actual: groupControl.State);
            Assert.False(groupControl.Group.Status.Contains(AIGroupStatuses.Done));
        }
    }

    // Issue 657, deviations.md section 155. A place that was taken or razed after the finder listed it takes no
    // order. The unchanged port emptied the queue of the new owner and ordered the unit there.
    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(null, false)]
    public void OnlyAPlaceOfTheGroupStaysInTheListOfProductionPlaces(int? owner, bool isKept)
    {
        using AIGroupControl groupControl = CreateGroupControl();
        using FreeProductionControl productionControl = new(null) { Holder = EngineFixture.Engine, OwningPlayer = owner is int player ? PlayerId.FromInt32(player) : null };
        AddProductionLocation(groupControl, productionControl, movePoints: 0);

        Assert.Equal(isKept, actual: groupControl.ProductionLocations.Validate(groupControl));

        Assert.Equal(isKept ? 1 : 0, actual: groupControl.ProductionLocations.Count);
    }

    // The unit left production, so the entry goes even when the group lost its leader in the meantime.
    [Fact]
    public void AProducedUnitLeavesTheProductionListOfAGroupWithoutALeader()
    {
        using AIGroup group = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.FromInt32(1) };
        using FreeProductionControl productionControl = new(null) { Holder = EngineFixture.Engine };
        TestUnit unit = CreateUnit();
        group.Productions.Add(productionControl, troop: unit);

        group.UnitProduced(productionControl, troop: unit);

        Assert.Null(group.Leader);
        Assert.Equal(0, actual: group.Productions.Count);
    }

    private const int FailedMoveLimit = 8;

    private const int ShipId = 77;

    // The source is off the map, so the move throws inside the executor.
    private static void FailMove(AIGroupControl groupControl, AIMoveExecutor executor)
    {
        groupControl.State = 5;
        groupControl.ResetME();
        AIMoveExecutorMove move = new(null) { Holder = EngineFixture.Engine, Source = new MapCoordinate(-2, 0, 0) };
        move.SetOwner(executor.Moves);
        SetField(executor, name: "State", value: 1);
        executor.Status = AIMoveExecutorStatus.Busy;
        Assert.False(executor.Process());
        Assert.Equal(AIMoveExecutorStatus.Invalidated, actual: executor.Status);
    }

    // A selector in the given state whose target needs a ship that is not registered, and a second target that
    // needs none.
    private static (AIGroupControl GroupControl, AIGroupTargetSelector Selector, AIGroupControlTarget ShipTarget, AIGroupControlTarget LandTarget) SelectShipTarget(MapScope map, int state)
    {
        _ = map.Map.MapContainer.GetField(0, 0, level: 0).AddHexSprite(new AITargetSprite { Holder = EngineFixture.Engine }, hexNumber: 0);
        AIGroupControl groupControl = CreateGroupControl();
        AIGroupControlTarget NewTarget(int transporterId)
        {
            AIGroupControlTarget target = new(null)
            {
                Holder = EngineFixture.Engine,
                Location = new MapCoordinate(0, 0, 0),
                TransporterId = transporterId,
                Status = AIGroupTargetFlags.Valid | AIGroupTargetFlags.Ready,
            };
            groupControl.Targets.Add(target);
            return target;
        }

        AIGroupControlTarget shipTarget = NewTarget(ShipId);
        AIGroupControlTarget landTarget = NewTarget(-1);
        AIGroupTargetSelector selector = new(null) { Holder = EngineFixture.Engine };
        selector.Reset();
        SetField(selector, name: "GroupControl", value: groupControl);
        SetField(selector, name: "_target", value: shipTarget);
        SetField(selector, name: "State", value: state);
        return (groupControl, selector, shipTarget, landTarget);
    }

    private static void QueueMoveWithoutArmy(AIMoveExecutor executor, AIMoveExecutorUnit entry)
    {
        AIMoveExecutorMove move = new(null)
        {
            Holder = EngineFixture.Engine,
            Source = new MapCoordinate(0, 0, 0),
        };
        move.AddUnit(entry);
        move.SetOwner(executor.Moves);
        move.SetUnitStatus(AIMoveExecutorUnitStatus.Queued);
    }

    private static void AddProduction(AIGroupProductionControl production, int gold, int goldUpkeep, int mana, int manaUpkeep)
    {
        TestUnit unit = CreateUnit();
        AIGroupUnitProduction item = new(null)
        {
            Holder = EngineFixture.Engine,
            Gold = gold,
            GoldUpkeep = goldUpkeep,
            Mana = mana,
            ManaUpkeep = manaUpkeep,
        };
        item.SetU(unit);
        _ = unit.Release();
        production.AddProduction(item);
        _ = item.Release();
    }

    private static void AddProductionLocation(AIGroupControl groupControl, ProductionControl productionControl, int movePoints)
    {
        productionControl.UnitProductions.Add(0, researched: true);
        AIGroupProductionLocation location = new(null)
        {
            Holder = EngineFixture.Engine,
            ProductionControl = productionControl,
            MovePoints = movePoints,
        };
        groupControl.ProductionLocations.Add(location);
    }

    private static void AddBattleStrength(MapScope map, MapCoordinate location, int strength)
    {
        MapField field = map.Map.MapContainer.GetFieldMapCoordinate(location);
        _ = field.AddHexSprite(new BattleStrengthSprite(strength) { Holder = EngineFixture.Engine }, hexNumber: 0);
        field.FieldFlags |= MapField.BattleFieldInfoFlag;
    }

    private static AIGroupControl CreateGroupControl(int moves = 10)
    {
        AIGroup group = CreateGroup(moves);
        return new AIGroupControl(null) { Holder = EngineFixture.Engine, Group = group };
    }

    private static AIGroupControl CreateLocatedGroupControl(MapCoordinate location)
        => new(null) { Holder = EngineFixture.Engine, Group = CreateLocatedGroup(location) };

    private static AIGroup CreateLocatedGroup(MapCoordinate location)
    {
        LocatedAIGroup group = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.FromInt32(1), LocationValue = location };
        TestUnit unit = CreateUnit();
        unit.Player = group.Player;
        _ = group.AddUnit(unit);
        _ = unit.Release();
        return group;
    }

    private static AIGroup CreateGroup(int moves = 10)
    {
        AIGroup group = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.FromInt32(1) };
        TestUnit unit = CreateUnit(moves);
        unit.Player = group.Player;
        _ = group.AddUnit(unit);
        _ = unit.Release();
        return group;
    }

    private static TestUnit CreateUnit(int moves = 10, int unitId = 1)
    {
        TestUnit unit = new(null) { Holder = EngineFixture.Engine, MovesValue = moves, UnitId = unitId, Player = PlayerId.Independent };
        UnitResourceList resources = new(null) { Holder = EngineFixture.Engine };
        UnitResource resource = new(null) { Holder = EngineFixture.Engine };
        resource.SetArrayOwner(resources, index: 0);
        unit.UnitResource = resource;
        unit.UnitStatus = UnitStatuses.Activated;
        unit.OffensiveStrengths[(int)DamageType.Fire] = 10;
        unit.DefensiveStrength = 1;
        return unit;
    }

    private static void SetRemainingStrength(object control, int strength)
        => GetField<int[]>(control, name: "_remainingStrengths")[(int)DamageType.Fire] = strength;

    private static int GetRemainingStrength(object control)
        => GetField<int[]>(control, name: "_remainingStrengths")[(int)DamageType.Fire];

    private static T GetField<T>(object target, string name)
        => (T)MemberNames.Field(target.GetType(), name: name)!.GetValue(target)!;

    private static void SetField<T>(object target, string name, T value)
        => MemberNames.Field(target.GetType(), name: name)!.SetValue(target, value: value);

    private sealed class TestUnit(CustomNode? owner) : Unit(owner)
    {
        public int MovesValue { get; init; }

        public override int Moves => MovesValue;

        public override MoveTypes GetMoveTypes() => MoveTypes.Walking;

        public override int GetUnitMoraleValue(PlayerId? player, int independentRelation) => 100;

        public override void Dispose()
        {
            UnitStatus = UnitStatuses.None;
            base.Dispose();
        }
    }

    private sealed class LocatedAIGroup(CustomNode? owner) : AIGroup(owner)
    {
        public MapCoordinate LocationValue { get; init; }

        public override MapCoordinate GetLocation() => LocationValue;

        public override bool CooperateWithGroup(AIGroup group, AIGroupControlTarget target) => true;

        public override bool GetRecruitableUnits(AIGroup recruiter, UnitUserList units, UnitUserList recruitable)
        {
            _ = recruitable.AddUnits(units.Units);
            return true;
        }
    }

    private sealed class WanderMoveControl(GameMap owner) : MoveControl(owner)
    {
        public override void ProcessMove(MoveControlSettings settings)
        {
            settings.SetupMovePointData(24, 24, levelCount: 1);
            settings.SetupLevel(level: 0);
            settings.SetMovePoints(0, 1, level: 0, value: 1);
            settings.SetMovePoints(1, 1, level: 0, value: 1);
        }
    }

    private sealed class AITargetSprite() : HexSprite(null!), IAITarget
    {
        public bool? UpdateAITarget(AITargetQuery query, MapFieldVisit visit)
        {
            query.Data = new AITargetData { Priority = 100 };
            return null;
        }
    }

    private sealed class BattleStrengthSprite(int strength) : HexSprite(null!), IBattleFieldInfoSource
    {
        public BattleFieldStrength GetBattleFieldStrength(in BattleFieldInfo info, MapFieldVisit visit)
            => new(FriendlyStrength: 0, Strength: strength);
    }

    private sealed class FreeProductionControl(CustomNode? owner) : ProductionControl(owner)
    {
        public PlayerId? OwningPlayer { get; init; } = PlayerId.FromInt32(1);

        public override PlayerId? GetPlayer() => OwningPlayer;

        public int ProductionTime { get; init; }

        public override int UnitProductionGold(int index) => 0;

        public override int UnitProductionGoldUpkeep(int index) => 0;

        public override int UnitProductionTime(int index) => ProductionTime;
    }

    private sealed class ResearchProductionControl(CustomNode? owner) : ProductionControl(owner)
    {
        public int ResearchCalls { get; private set; }

        public override int UnitProductionGold(int index) => 200;

        public override int UnitResearchGold(int index) => 20;

        public override bool ResearchUnit(int index, bool queue)
        {
            ResearchCalls++;
            return true;
        }
    }

    private sealed class MapScope : IDisposable
    {
        private readonly IDisposable _previousScope;

        public MapScope()
        {
            Map = new StrategicMap(null, holder: EngineFixture.Engine);
            _previousScope = EngineFixture.UseMap(Map);
            MapContainer container = new(Map) { Holder = EngineFixture.Engine, Map = Map };
            Map.MapContainer = container;
            MapLevel level = new(container) { Holder = EngineFixture.Engine, HexLevel = 0 };
            level.CreateMapFieldList(24, 24);
            container.Width = 24;
            container.Height = 24;
            container.LevelCount = 1;
            IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);
            Map.Players[1].PlayerIndex = PlayerId.FromInt32(1);
            Map.Players[1].PlayerType = PlayerType.Cpu1;
            Map.Players[1].PlayerRace = 0;
            LocalPlayerCommunicationControl communication = new(EngineFixture.Engine);
            communication.Setup(Map.Players.Count);
            for (int i = 0; i < Map.Players.Count; i++)
            {
                communication.SetConnectionMode(mode: ConnectionMode.Global, index: PlayerId.FromInt32(i));
            }

            _ = Map.PlayerCommunicator.ActivatePlayerCommunicationControl(communication);
            communication.Release();
            Map.TokenManager.Initialize(Map.PlayerCommunicator);
        }

        public StrategicMap Map { get; }

        public void Dispose()
        {
            Map.Dispose();
            _previousScope.Dispose();
        }
    }
}
