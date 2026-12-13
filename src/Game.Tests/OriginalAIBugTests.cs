using Aow.Engine.Nodes;
using Aow.Game.AI;
using Aow.Game.AI.Groups;
using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;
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
        AIBudget first = new(null!) { Holder = EngineFixture.Engine, Gold = 10, Mana = 0 };
        first.SetOwner(manager.Budgets);
        AIBudget second = new(null!) { Holder = EngineFixture.Engine, Gold = 0, Mana = 6 };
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
        using AIMoveControlSettings settings = new(null)
        {
            Holder = EngineFixture.Engine,
            TransportSource = new MapCoordinate(10, 11, 0),
            TransportDestination = new MapCoordinate(20, 21, 0),
        };

        MapCoordinate destination = AIMoveControl.GetNextTransportDestination(settings);

        Assert.Equal(expectedX, actual: destination.X);
        Assert.Equal(emulatesOriginalBugs ? 11 : 21, actual: destination.Y);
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
        production.SetProduceStrength(DamageType.Fire, value: 9);

        production.Reset();

        Assert.Equal(0, actual: production.GetProduceStrength(DamageType.Fire));
        Assert.Equal(emulatesOriginalBugs ? 3 : 0, actual: GetRemainingStrength(production));
        SetRemainingStrength(production, strength: 0);
        production.SetProduceStrength(DamageType.Fire, value: 7);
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
        cooperation.SetCooperateStrength(DamageType.Fire, value: 9);

        cooperation.Reset();

        Assert.Equal(0, actual: cooperation.GetCooperateStrength(DamageType.Fire));
        Assert.Equal(emulatesOriginalBugs ? 3 : 0, actual: GetRemainingStrength(cooperation));
        SetRemainingStrength(cooperation, strength: 0);
        cooperation.SetCooperateStrength(DamageType.Fire, value: 7);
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
        recruitment.SetRecruitStrength(DamageType.Fire, value: 9);

        recruitment.Reset();

        Assert.Equal(emulatesOriginalBugs ? 9 : 0, actual: recruitment.GetRecruitStrength(DamageType.Fire));
        Assert.Equal(emulatesOriginalBugs ? 3 : 0, actual: GetRemainingStrength(recruitment));
        SetRemainingStrength(recruitment, strength: 0);
        recruitment.SetRecruitStrength(DamageType.Fire, value: 7);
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
    [InlineData(false, 3)]
    [InlineData(true, 2)]
    public void ProductionRandomDrawIncludesTheLastCandidate(bool emulatesOriginalBugs, int expectedCount)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        Assert.Equal(expectedCount, actual: AIGroupProductionControl.ProductionCandidateDrawCount(lastEligibleIndex: 2));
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
        int rosterPriority = RosterTables.GetUnitIndexAIPriority(unit.UnitResource!.UnitResourceIndex(), player: groupControl.Group.Player, relation: groupControl.Group.IndependentRelation, engine: EngineFixture.Engine);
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
    [InlineData(5, 2, false, 5)]
    [InlineData(5, 2, true, 2)]
    [InlineData(2, 5, false, 5)]
    [InlineData(2, 5, true, 5)]
    public void CooperationUsesTheStrongerAdvantage(int firstAdvantage, int secondAdvantage, bool emulatesOriginalBugs, int expectedAdvantage)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        Assert.Equal(expectedAdvantage, actual: AIGroupCooperationControl.SelectCooperationAdvantage(firstAdvantage, advantage2: secondAdvantage));
    }

    [Fact]
    public void TargetPriorityWithZeroMovesSkipsTheDayPenalty()
    {
        using MapScope map = new();
        using AIGroupControl groupControl = CreateGroupControl(moves: 0);
        using AIGroupTargetSelector selector = new(null) { Holder = EngineFixture.Engine };
        SetField(selector, name: "<GroupControl>k__BackingField", value: groupControl);
        selector.Reset();
        using AIGroupControlTarget target = new(null!)
        {
            Holder = EngineFixture.Engine,
            MovePoints = 10,
            Data = new AITargetData { Priority = 100 },
        };

        Assert.Equal(100, actual: selector.GetTargetSetupPriority(target));
    }

    [Fact]
    public void TargetPriorityTruncatesDaysWithoutRoundingThemUp()
    {
        using MapScope map = new();
        using AIGroupControl groupControl = CreateGroupControl(moves: -2);
        using AIGroupTargetSelector selector = new(null) { Holder = EngineFixture.Engine };
        SetField(selector, name: "<GroupControl>k__BackingField", value: groupControl);
        selector.Reset();
        using AIGroupControlTarget target = new(null!)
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
        using AIGroupControlTarget target = new(null!)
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
        using AIGroupControl groupControl = CreateGroupControl();
        using AIGroupTargetSelector selector = new(null) { Holder = EngineFixture.Engine };
        SetField(selector, name: "<GroupControl>k__BackingField", value: groupControl);
        SetField(selector, name: "_targetLimit", value: 2);
        for (int i = 0; i < 4; i++)
        {
            groupControl.Targets.Add(new AIGroupControlTarget(null!) { Holder = EngineFixture.Engine });
        }

        selector.TrimTargetsToLimit();

        Assert.Equal(expectedCount, actual: groupControl.Targets.Count);
    }

    [Theory]
    [InlineData(0, false, true)]
    [InlineData(0, true, false)]
    [InlineData(1, false, true)]
    [InlineData(1, true, true)]
    public void WanderResumeAcceptsColumnZero(int x, bool emulatesOriginalBugs, bool expectedValid)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        Assert.Equal(expectedValid, actual: AIGroupWanderControl.WanderTargetColumnIsValid(new MapCoordinate((sbyte)x, 1, 0)));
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

    private static AIGroupControl CreateGroupControl(int moves = 10)
    {
        AIGroup group = CreateGroup(moves);
        return new AIGroupControl(null!) { Holder = EngineFixture.Engine, Group = group };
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
            level.CreateMapFieldList(1, 1);
            container.Width = 1;
            container.Height = 1;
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
            Map.TokenManager!.Initialize(Map.PlayerCommunicator);
        }

        public StrategicMap Map { get; }

        public void Dispose()
        {
            Map.Dispose();
            _previousScope.Dispose();
        }
    }
}
