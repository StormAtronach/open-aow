using Aow.Engine.Nodes;
using Aow.Game.AI;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

// Issue 349 pass P2: pins converted map field queries across groups M2, M7, M8 and M9,
// including UpdatePlayerSeen loop-carried seenAlways (entry condition 1), per-id preset
// continuation on real receivers (Opus 3), and non-short-circuiting any folds (entry condition 6).
[Collection("Engine")]
[EngineState]
public sealed class MapFieldQueryTests
{
    private sealed class RecordingOwnerSprite(int priority, MoveAction resultAction) : HexSprite(null!), IFieldOwner
    {
        public bool MoveActionCalled { get; private set; }
        public PlayerId? LastMoveActionPlayer { get; private set; }

        public override int GetShowPriority() => priority;

        public MoveAction GetMoveAction(PlayerId? player, MoveAction currentAction, MapFieldVisit visit)
        {
            MoveActionCalled = true;
            LastMoveActionPlayer = player;
            return resultAction;
        }
    }

    private sealed class RecordingDefenseStructure(int priority) : Structure(null)
    {
        public bool Called { get; private set; }
        public PlayerId? LastPlayer { get; private set; }

        public override int GetShowPriority() => priority;

        public override bool GetDefenseRequirements(PlayerId? player, ref DefenseRequirements requirements)
        {
            Called = true;
            LastPlayer = player;
            return true;
        }
    }

    private sealed class RecordingStormTarget(int priority) : HexSprite(null!), IStormTarget
    {
        public int Calls { get; private set; }
        public PlayerId? LastPlayer { get; private set; }

        public override int GetShowPriority() => priority;

        public void TakeStorm(StormType storm, int distance, PlayerId? player, MapFieldVisit visit)
        {
            Calls++;
            LastPlayer = player;
        }
    }

    private sealed class TestCloudResource : MultiHexMapObjectResource
    {
        public TestCloudResource() : base(null!)
        {
            Holder = EngineFixture.Engine;
            TerrainList.SetTerrain(0, value: 1);
            EngineMessage.InitializeMessage(out EngineMessage attach, messageId: 0x2000_0008, sender: this);
            attach.Payload = EngineFixture.Engine;
            MessageProc(ref attach, sender: this);
        }
    }

    private sealed class PrioritizedTacticalUnitSprite(int priority) : TacticalBattleUnitHexSprite(null)
    {
        public override int GetShowPriority() => priority;
    }

    private sealed class StubOwnerSprite(int priority, PlayerId? player = null, MoveAction moveAction = MoveAction.Normal) : HexSprite(null!), IFieldOwner
    {
        public override int GetShowPriority() => priority;

        public PlayerId? GetFieldPlayer(MapFieldVisit visit) => player;

        public MoveAction GetMoveAction(PlayerId? playerArgument, MoveAction currentAction, MapFieldVisit visit) => moveAction;

        public PlayerId? GetPlayerSeen(MapFieldVisit visit, bool seenAlways) => player;
    }

    private sealed class StubNegotiationSprite(
        int priority,
        sbyte? independentRelation = null,
        bool acceptRequest = false,
        bool? acceptOffer = null) : HexSprite(null!), INegotiationParty
    {
        public int RequestCalls { get; private set; }
        public int OfferCalls { get; private set; }

        public override int GetShowPriority() => priority;

        public bool IncomingNegotiateRequest(NegotiateRequestEventLog request, MapFieldVisit visit)
        {
            RequestCalls++;
            return acceptRequest;
        }

        public bool? IncomingNegotiateOffer(NegotiateTokenEvent offer, MapFieldVisit visit)
        {
            OfferCalls++;
            return acceptOffer;
        }

        public sbyte? GetIndependentRelation(MapFieldVisit visit) => independentRelation;
    }

    private sealed class StubAITargetSprite(int priority, int resultingPriority) : HexSprite(null!), IAITarget
    {
        public int Calls { get; private set; }

        public override int GetShowPriority() => priority;

        public bool? UpdateAITarget(AITargetQuery query, MapFieldVisit visit)
        {
            Calls++;
            AITargetData data = query.Data;
            data.Priority = resultingPriority;
            query.Data = data;
            return resultingPriority < 0 ? true : null;
        }
    }

    private sealed class TestDefenseStructure(
        int priority,
        DefensePriority defensePriority,
        int? requiredStrength,
        bool connectsRoads,
        bool stopOnRequirements = true) : Structure(null)
    {
        public int ConnectsRoadsCalls { get; private set; }
        public int ObservedIncomingStrength { get; private set; }

        public override int GetShowPriority() => priority;

        public override DefensePriority GetDefensePriority() => defensePriority;

        public override bool GetDefenseRequirements(PlayerId? player, ref DefenseRequirements requirements)
        {
            ObservedIncomingStrength = requirements.Strength;
            if (requiredStrength is int strength)
            {
                requirements.Strength += strength;
                return stopOnRequirements;
            }

            return false;
        }

        public override bool ConnectsRoads(MapFieldVisit visit)
        {
            ConnectsRoadsCalls++;
            return connectsRoads && base.ConnectsRoads(visit);
        }
    }

    private sealed class MinimalUnit(CustomNode? owner) : Unit(owner)
    {
        public override int Moves => 40;

        public override int GetMovePoints() => 40;

        public override int GetHitPoints() => 10;

        public override int GetHits() => 10;

        public override MoveTypes GetMoveTypes() => MoveTypes.Walking;

        public override int GetAbilityLevel(AbilityId abilityId) => 0;

        public override int GetRace() => -1;

        public override int GetUnitMoraleValue(PlayerId? player, int independentRelation) => 0;
    }

    private sealed class LegacySeenSprite(int priority, PlayerId? player, bool concealed) : HexSprite(null!)
    {
        public override int GetShowPriority() => priority;

        public override void MapFieldMessageProc(ref MapFieldMessage message)
        {
            if (message.MessageId == 4400 && message.HexNumber == 0 && (!concealed || message.Param[1].Int == 1))
            {
                message.Result = Session.MsgArgIds.FromPlayer(player);
            }
        }
    }

    private sealed class TestStructureResource : PlayerStructureResource
    {
        public TestStructureResource(bool claimed, bool connectRoads) : base(null!)
        {
            Holder = EngineFixture.Engine;
            Claimed = claimed;
            ConnectRoads = connectRoads;
        }
    }

    private static MapField CreateField() => new(null) { Holder = EngineFixture.Engine };

    private static PlayerStructureResource CreateStructureResource(bool claimed = false, bool connectRoads = false)
    {
        TestStructureResource resource = new(claimed: claimed, connectRoads: connectRoads);
        resource.TerrainList.SetTerrain(0, value: 1);
        EngineMessage.InitializeMessage(out EngineMessage attach, messageId: 0x2000_0008, sender: resource);
        attach.Payload = EngineFixture.Engine;
        resource.MessageProc(ref attach, sender: resource);
        return resource;
    }

    // Entry condition 1 (Opus 2-1): paired test over an in-radius owner field followed by an
    // out-of-radius concealed army.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UpdatePlayerSeenCarriesSeenAlwaysAcrossRadiusLikeLegacyDispatch(bool includeInRadiusOwner)
    {
        using StrategicMap map = new(null, holder: EngineFixture.Engine) { Day = 5 };
        using IDisposable scope = EngineFixture.UseMap(map);

        MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = map };
        MapLevel level = new(container);
        level.CreateMapFieldList(7, 7);
        container.Width = 7;
        container.Height = 7;
        container.LevelCount = 1;
        map.MapContainer = container;
        EngineMessage.InitializeMessage(out EngineMessage attach, messageId: 0x2000_0008, sender: map);
        attach.Payload = EngineFixture.Engine;
        level.MessageProc(ref attach, sender: map);

        while (map.Players.Count < 3)
        {
            Player added = new(null) { Holder = EngineFixture.Engine };
            added.SetOwner(map.Players);
        }

        for (int slot = 0; slot < 3; slot++)
        {
            Player player = map.Players[slot];
            player.PlayerIndex = PlayerId.FromInt32(slot);
            player.Status = PlayerStatus.Playing;
            player.PlayerType = slot == 0 ? PlayerType.Independent : PlayerType.Human;
            if (slot >= 1)
            {
                player.DiplomaticRelations.ValidateHistory();
            }
        }

        // Place an in-radius owner-flagged field at distance 1 from (3, 3) when requested.
        if (includeInRadiusOwner)
        {
            MapField nearField = level.GetField(3, 2);
            nearField.FieldFlags |= MapField.OwnerFlag;
            _ = nearField.AddHexSprite(new StubOwnerSprite(priority: 2_130_706_440, player: PlayerId.Player1), hexNumber: 0);
        }

        // Place a fully concealed Player 2 army at distance 2 (beyond radius=1, inside sightRadius=3).
        MapField farField = level.GetField(3, 1);
        ArmyHexSprite concealedArmySprite = new(null) { Holder = EngineFixture.Engine };
        concealedArmySprite.SetOwner(farField);
        concealedArmySprite.Connect();
        Army concealedArmy = concealedArmySprite.Army!;
        concealedArmy.Player = PlayerId.Player2;
        MinimalUnit unit = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player2 };
        _ = concealedArmy.AddChild(unit);
        unit.SetOwnerWithoutNotify(concealedArmy);
        typeof(Army).GetProperty(nameof(Army.ConcealedUnits))!.SetValue(concealedArmy, value: AbilityRules.ArmySelectionMasks[concealedArmy.Units.Count]);
        farField.FieldFlags |= MapField.OwnerFlag;

        // Reference run mirroring the legacy SendMapFieldMessage loop carry (Param[1] never reset).
        bool legacySawPlayer2 = RunLegacySeenLoop(includeInRadiusOwner, viewer: PlayerId.Player1, centerX: 3, centerY: 3, sightRadius: 3, radius: 1);

        // Converted UpdatePlayerSeen run on the same map.
        map.UpdatePlayerSeen(PlayerId.Player1, X: 3, Y: 3, L: 0, sightRadius: 3, radius: 1);
        bool actualSawPlayer2 = map.Players[PlayerId.Player1].GetFirstDaySeen(PlayerId.Player2) == map.Day;

        Assert.Equal(includeInRadiusOwner, actual: legacySawPlayer2);
        Assert.Equal(legacySawPlayer2, actual: actualSawPlayer2);
    }

    private static bool RunLegacySeenLoop(bool includeInRadiusOwner, PlayerId viewer, int centerX, int centerY, int sightRadius, int radius)
    {
        MapLevel level = new(null) { Holder = EngineFixture.Engine };
        level.CreateMapFieldList(7, 7);
        if (includeInRadiusOwner)
        {
            MapField nearField = level.GetField(3, 2);
            nearField.FieldFlags |= MapField.OwnerFlag;
            _ = nearField.AddHexSprite(new LegacySeenSprite(priority: 2_130_706_440, player: PlayerId.Player1, concealed: false), hexNumber: 0);
        }

        MapField farField = level.GetField(3, 1);
        farField.FieldFlags |= MapField.OwnerFlag;
        _ = farField.AddHexSprite(new LegacySeenSprite(priority: 2_130_706_440, player: PlayerId.Player2, concealed: true), hexNumber: 0);

        MapFieldMessage message = default;
        message.MessageId = 4400;
        MapFieldMessageParameters initParam = message.Param;
        initParam[0] = Session.MsgArgIds.FromPlayer(viewer);
        message.Param = initParam;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, centerX, centerY, radius: 0);
        while (walk.Radius <= sightRadius || walk.Radius <= radius)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
            {
                MapField field = level.GetField(walk.X, walk.Y);
                if ((field.FieldFlags & MapField.OwnerFlag) != 0)
                {
                    message.Result = -1;
                    if (walk.Radius <= radius)
                    {
                        MapFieldMessageParameters param2 = message.Param;
                        param2[1] = 1;
                        message.Param = param2;
                    }

                    field.SendMapFieldMessage(ref message);
                    if (message.Result.Int != -1
                        && message.Result.Int != PlayerIdExtensions.ToOriginal(viewer)
                        && PlayerId.FromOriginal((sbyte)message.Result.Int) == PlayerId.Player2)
                    {
                        return true;
                    }
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        return false;
    }

    // M2 0x1100 preset -1 pin: unclaimed independent PlayerStructure returns null so walk continues.
    [Fact]
    public void GetFieldPlayerContinuesPastUnclaimedIndependentPlayerStructureAndStopsOnClaimed()
    {
        using PlayerStructureResource unclaimedResource = CreateStructureResource(claimed: false);
        using PlayerStructureResource claimedResource = CreateStructureResource(claimed: true);
        MapField field = CreateField();
        field.FieldFlags |= MapField.OwnerFlag;

        PlayerStructure structure = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Independent };
        structure.SetResource(unclaimedResource);
        StubOwnerSprite lowerArmy = new(priority: structure.GetShowPriority() - 10, player: PlayerId.Player2);
        _ = field.AddHexSprite(lowerArmy, hexNumber: 0);
        _ = field.AddHexSprite(structure, hexNumber: 0);

        Assert.Equal(PlayerId.Player2, field.GetPlayer());

        structure.SetResource(claimedResource);
        Assert.Equal(PlayerId.Independent, field.GetPlayer());
    }

    // M2 0x1101 Fold pin: PlayerStructure receives the running MoveAction from higher sprites.
    [Fact]
    public void GetMoveActionThreadsRunningActionIntoPlayerStructure()
    {
        using PlayerStructureResource resource = CreateStructureResource(claimed: true);
        MapField field = CreateField();

        PlayerStructure structure = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        structure.SetResource(resource);
        StubOwnerSprite upperArmy = new(priority: 2_130_706_440, moveAction: MoveAction.Negotiate);
        _ = field.AddHexSprite(structure, hexNumber: 0);
        _ = field.AddHexSprite(upperArmy, hexNumber: 0);

        // Friendly structure preserves the running MoveAction produced by the higher sprite.
        Assert.Equal(MoveAction.Negotiate, field.GetMoveAction(PlayerId.Player1));

        // Enemy structure overrides the running MoveAction to Attack.
        Assert.Equal(MoveAction.Attack, field.GetMoveAction(PlayerId.Player2));
    }

    // M7 0x1125 preset -1 pin: ArmyHexSprite with IndependentRelation == -1 returns null so walk continues.
    [Fact]
    public void GetIndependentRelationContinuesPastMinusOneArmyAndMatchesEmptyFieldByte()
    {
        MapField empty = CreateField();
        Assert.Equal(255, empty.GetIndependentRelation());

        using StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable scope = EngineFixture.UseMap(map);
        MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = map };
        MapLevel level = new(container);
        level.CreateMapFieldList(3, 3);
        container.Width = 3;
        container.Height = 3;
        container.LevelCount = 1;
        map.MapContainer = container;
        EngineMessage.InitializeMessage(out EngineMessage attach, messageId: 0x2000_0008, sender: map);
        attach.Payload = EngineFixture.Engine;
        level.MessageProc(ref attach, sender: map);

        MapField field = level.GetField(1, 1);
        ArmyHexSprite armySprite = new(null) { Holder = EngineFixture.Engine };
        armySprite.SetOwner(field);
        armySprite.Connect();
        armySprite.Army!.Player = PlayerId.Independent;
        Assert.Equal(-1, armySprite.Army.IndependentRelation);

        StubNegotiationSprite lowerParty = new(priority: armySprite.GetShowPriority() - 10, independentRelation: 4);
        _ = field.AddHexSprite(lowerParty, hexNumber: 0);

        Assert.Equal(4, field.GetIndependentRelation());

        typeof(Army).GetProperty(nameof(Army.IndependentRelation))!.SetValue(armySprite.Army, value: 2);
        Assert.Equal(2, field.GetIndependentRelation());
    }

    // M7 0x110E and 0x110F pins: 0x110E folds without short-circuiting through ArmyNegotiateMoveTokenEvent,
    // and 0x110F stops on first true.
    [Fact]
    public void NegotiationRequestFoldVisitsAllPartiesAndOfferAskStopsAtFirstAccept()
    {
        using StrategicMap map = new(null, holder: EngineFixture.Engine) { Day = 2 };
        using IDisposable scope = EngineFixture.UseMap(map);

        MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = map };
        MapLevel level = new(container);
        level.CreateMapFieldList(4, 4);
        container.Width = 4;
        container.Height = 4;
        container.LevelCount = 1;
        map.MapContainer = container;
        EngineMessage.InitializeMessage(out EngineMessage attach, messageId: 0x2000_0008, sender: map);
        attach.Payload = EngineFixture.Engine;
        level.MessageProc(ref attach, sender: map);

        while (map.Players.Count < 2)
        {
            Player added = new(null) { Holder = EngineFixture.Engine };
            added.SetOwner(map.Players);
        }

        map.Players[0].PlayerIndex = PlayerId.Independent;
        map.Players[0].PlayerType = PlayerType.Independent;
        map.Players[1].PlayerIndex = PlayerId.Player1;
        map.Players[1].PlayerType = PlayerType.Cpu1;
        map.Players[1].Status = PlayerStatus.Playing;
        map.Players[1].SetGems(100);
        PlayerCommunicationControl communicationControl = new(map);
        _ = communicationControl.Setup(2);
        communicationControl.GetPlayers(1)!.ConnectionMode = ConnectionMode.Local;
        _ = map.PlayerCommunicator.ActivatePlayerCommunicationControl(communicationControl);
        map.TokenManager!.Initialize(map.PlayerCommunicator);

        MapField origin = level.GetField(1, 1);
        ArmyHexSprite armySprite = new(null) { Holder = EngineFixture.Engine };
        armySprite.SetOwner(origin);
        armySprite.Connect();
        armySprite.Army!.Player = PlayerId.Player1;
        MinimalUnit unit = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        _ = armySprite.Army.AddChild(unit);
        unit.SetOwnerWithoutNotify(armySprite.Army);

        MapField targetField = level.GetField(2, 1);
        StubNegotiationSprite top = new(priority: 2_130_706_440, acceptRequest: true, acceptOffer: true);
        StubNegotiationSprite bottom = new(priority: 2_130_706_400, acceptRequest: false, acceptOffer: true);
        _ = targetField.AddHexSprite(bottom, hexNumber: 0);
        _ = targetField.AddHexSprite(top, hexNumber: 0);

        ArmyNegotiateMoveTokenEvent.NegotiateArmy(
            PlayerId.Player1,
            armyHexSprite: armySprite,
            selection: 1,
            X: 2,
            Y: 1,
            L: 0,
            movePoints: 10);

        Assert.Equal(1, top.RequestCalls);
        Assert.Equal(1, bottom.RequestCalls);
        TokenControl control = map.TokenManager.GetTokenControl(PlayerId.Player1)!;
        Assert.Equal(1, control.Events.Count);
        NegotiateTokenEvent queued = Assert.IsType<NegotiateTokenEvent>(control.Events[0]);
        Assert.Equal(NegotiateTokenEvent.NegotiateResult.Accept, queued.Result);

        bool? offered = targetField.Ask<INegotiationParty, bool>(static (party, visit) => party.IncomingNegotiateOffer(null!, visit: visit));
        Assert.True(offered);
        Assert.Equal(1, top.OfferCalls);
        Assert.Equal(0, bottom.OfferCalls);
    }

    // M8 0x1127 item 6 pin: running DefenseRequirements survives a non-stopping structure into lower structures.
    [Fact]
    public void GetDefenseRequirementsThreadsRunningStructThroughNonStoppingStructure()
    {
        using PlayerStructureResource resource = CreateStructureResource();
        MapField field = CreateField();

        TestDefenseStructure topPartial = new(
            priority: 2_130_706_440,
            defensePriority: DefensePriority.None,
            requiredStrength: 75,
            connectsRoads: false,
            stopOnRequirements: false)
        {
            Holder = EngineFixture.Engine,
        };
        topPartial.SetResource(resource);
        TestDefenseStructure bottomFinal = new(
            priority: 2_130_706_400,
            defensePriority: DefensePriority.Low,
            requiredStrength: 25,
            connectsRoads: false,
            stopOnRequirements: true)
        {
            Holder = EngineFixture.Engine,
        };
        bottomFinal.SetResource(resource);
        _ = field.AddHexSprite(bottomFinal, hexNumber: 0);
        _ = field.AddHexSprite(topPartial, hexNumber: 0);

        field.GetDefenseRequirements(PlayerId.Player1, requirements: out DefenseRequirements requirements);

        Assert.Equal(75, bottomFinal.ObservedIncomingStrength);
        Assert.Equal(100, requirements.Strength);
    }

    // M2 0x1100 and 0x1130 item 7 pin: a PlayerId whose Value is -1 maps to null so the walk continues.
    [Fact]
    public void GetFieldPlayerAndGetPlayerSeenContinuePastMinusOnePlayerId()
    {
        using StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable scope = EngineFixture.UseMap(map);
        MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = map };
        MapLevel level = new(container);
        level.CreateMapFieldList(3, 3);
        container.Width = 3;
        container.Height = 3;
        container.LevelCount = 1;
        map.MapContainer = container;
        EngineMessage.InitializeMessage(out EngineMessage attach, messageId: 0x2000_0008, sender: map);
        attach.Payload = EngineFixture.Engine;
        level.MessageProc(ref attach, sender: map);

        using PlayerStructureResource resource = CreateStructureResource(claimed: true);
        MapField field = level.GetField(1, 1);
        field.FieldFlags |= MapField.OwnerFlag;

        PlayerStructure minusOneStructure = new(null) { Holder = EngineFixture.Engine, Player = new PlayerId(-1) };
        minusOneStructure.SetResource(resource);
        StubOwnerSprite lowerOwner = new(priority: minusOneStructure.GetShowPriority() - 10, player: PlayerId.Player2);
        _ = field.AddHexSprite(lowerOwner, hexNumber: 0);
        _ = field.AddHexSprite(minusOneStructure, hexNumber: 0);

        Assert.Equal(PlayerId.Player2, field.GetPlayer());
        Assert.Equal(
            PlayerId.Player2,
            field.Ask<IFieldOwner, PlayerId>(static (owner, visit) => owner.GetPlayerSeen(visit, seenAlways: true)));

        ArmyHexSprite minusOneArmy = new(null) { Holder = EngineFixture.Engine };
        minusOneArmy.SetOwner(field);
        minusOneArmy.Connect();
        minusOneArmy.Army!.Player = new PlayerId(-1);

        Assert.Equal(PlayerId.Player2, field.GetPlayer());
        Assert.Equal(
            PlayerId.Player2,
            field.Ask<IFieldOwner, PlayerId>(static (owner, visit) => owner.GetPlayerSeen(visit, seenAlways: true)));

        // Item 6 extension: TacticalBattleUnitHexSprite.GetFieldPlayer maps -1/null to null so walk continues,
        // and answers when the tactical unit belongs to a real player.
        Battle battle = new(null) { Holder = EngineFixture.Engine };
        CombatPlayer combatPlayer = battle.CreateCombatPlayer();
        combatPlayer.Player = -1;
        combatPlayer.SetOwner(battle.CombatData.Players);

        TacticalBattleUnit tacticalUnit = new(null) { Holder = EngineFixture.Engine, Combat = battle };
        typeof(CombatObject).GetProperty(nameof(CombatObject.CombatPlayer))!.SetValue(tacticalUnit, value: (sbyte)0);

        PrioritizedTacticalUnitSprite tacticalSprite = new(priority: minusOneArmy.GetShowPriority() + 10)
        {
            Holder = EngineFixture.Engine,
            Unit = tacticalUnit,
        };
        _ = field.AddHexSprite(tacticalSprite, hexNumber: 0);

        Assert.Equal(PlayerId.Player2, field.GetPlayer());

        combatPlayer.Player = 1;
        Assert.Equal(PlayerId.Player1, field.GetPlayer());
    }

    // Item 6 pin: PlayerId with Value -1 normalizes to null across GetMoveAction (0x1101),
    // GetDefenseRequirements (0x1127), and TakeStorm (0x1150, both AbilityRules and PoisonCloud senders).
    [Fact]
    public void MinusOnePlayerIdNormalizesToNullAcrossMoveActionDefenseAndStorm()
    {
        Assert.Null(((PlayerId?)null).NormalizeOptional());
        Assert.Null(((PlayerId?)new PlayerId(-1)).NormalizeOptional());
        Assert.Equal(PlayerId.Independent, ((PlayerId?)PlayerId.Independent).NormalizeOptional());
        Assert.Equal(PlayerId.Player1, ((PlayerId?)PlayerId.Player1).NormalizeOptional());

        using StrategicMap map = new(null, holder: EngineFixture.Engine) { Day = 2 };
        using IDisposable scope = EngineFixture.UseMap(map);
        MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = map };
        MapLevel level = new(container);
        level.CreateMapFieldList(5, 5);
        container.Width = 5;
        container.Height = 5;
        container.LevelCount = 1;
        map.MapContainer = container;
        EngineMessage.InitializeMessage(out EngineMessage attach, messageId: 0x2000_0008, sender: map);
        attach.Payload = EngineFixture.Engine;
        level.MessageProc(ref attach, sender: map);

        using PlayerStructureResource structureResource = CreateStructureResource();
        using TestCloudResource cloudResource = new();
        MapField field = level.GetField(2, 2);

        RecordingOwnerSprite ownerSpy = new(priority: 200, resultAction: MoveAction.Normal);
        _ = field.AddHexSprite(ownerSpy, hexNumber: 0);
        _ = field.GetMoveAction(new PlayerId(-1));
        Assert.True(ownerSpy.MoveActionCalled);
        Assert.Null(ownerSpy.LastMoveActionPlayer);

        RecordingDefenseStructure defenseSpy = new(priority: 200) { Holder = EngineFixture.Engine };
        defenseSpy.SetResource(structureResource);
        _ = field.AddHexSprite(defenseSpy, hexNumber: 0);
        field.GetDefenseRequirements(new PlayerId(-1), requirements: out _);
        Assert.True(defenseSpy.Called);
        Assert.Null(defenseSpy.LastPlayer);

        // Direct receiver call also normalizes PlayerId(-1) to null.
        DefenseRequirements directRequirements = default;
        _ = defenseSpy.GetDefenseRequirements(new PlayerId(-1), requirements: ref directRequirements, visit: new MapFieldVisit(field, HexNumber: 0));
        Assert.Null(defenseSpy.LastPlayer);

        RecordingStormTarget stormSpy = new(priority: 200);
        _ = field.AddHexSprite(stormSpy, hexNumber: 0);
        AbilityRules.TriggerStormDamage(StormType.Fire, x: 2, y: 2, mapLevel: 0, innerRadius: 0, outerRadius: 0, player: new PlayerId(-1), engine: EngineFixture.Engine);
        Assert.Equal(1, stormSpy.Calls);
        Assert.Null(stormSpy.LastPlayer);

        PoisonCloud cloud = new(null!) { Holder = EngineFixture.Engine, Player = new PlayerId(-1) };
        cloud.SetResource(cloudResource);
        _ = cloud.PlaceHex(container, hexX: 2, hexY: 2, hexLevel: 0);
        cloud.TriggerDamage();
        Assert.Equal(2, stormSpy.Calls);
        Assert.Null(stormSpy.LastPlayer);
    }

    // M8 0x1126 and 0x1127 preset 0 pins: Structure returning DefensePriority.None (0) continues to lower structure.
    [Fact]
    public void DefensePriorityAndRequirementsContinuePastDefaultStructures()
    {
        using PlayerStructureResource resource = CreateStructureResource();
        MapField field = CreateField();

        TestDefenseStructure topNone = new(priority: 2_130_706_440, defensePriority: DefensePriority.None, requiredStrength: null, connectsRoads: false)
        {
            Holder = EngineFixture.Engine,
        };
        topNone.SetResource(resource);
        TestDefenseStructure bottomLow = new(priority: 2_130_706_400, defensePriority: DefensePriority.Low, requiredStrength: 420, connectsRoads: false)
        {
            Holder = EngineFixture.Engine,
        };
        bottomLow.SetResource(resource);
        _ = field.AddHexSprite(bottomLow, hexNumber: 0);
        _ = field.AddHexSprite(topNone, hexNumber: 0);

        Assert.Equal((int)DefensePriority.Low, field.GetDefensePriority());

        field.GetDefenseRequirements(PlayerId.Player1, requirements: out DefenseRequirements requirements);
        Assert.Equal(420, requirements.Strength);
    }

    // M8 0x1200 pin: IAITarget walk stops when priority becomes negative.
    [Fact]
    public void UpdateAITargetStopsWhenPriorityTurnsNegative()
    {
        MapField field = CreateField();
        StubAITargetSprite top = new(priority: 2_130_706_440, resultingPriority: -5);
        StubAITargetSprite bottom = new(priority: 2_130_706_400, resultingPriority: 50);
        _ = field.AddHexSprite(bottom, hexNumber: 0);
        _ = field.AddHexSprite(top, hexNumber: 0);

        AITargetInfo info = default;
        bool hasTarget = field.GetAITarget(null!, info: in info, data: out AITargetData data);

        Assert.True(hasTarget);
        Assert.Equal(-5, data.Priority);
        Assert.Equal(1, top.Calls);
        Assert.Equal(0, bottom.Calls);
    }

    // M9 0x1131 pin: ConnectsRoads fold visits every Structure without short-circuiting.
    [Fact]
    public void ConnectsRoadsFoldDoesNotShortCircuitAndVisitsEveryStructure()
    {
        using PlayerStructureResource resource = CreateStructureResource(connectRoads: true);
        MapField field = CreateField();

        TestDefenseStructure top = new(priority: 2_130_706_440, defensePriority: DefensePriority.None, requiredStrength: null, connectsRoads: true)
        {
            Holder = EngineFixture.Engine,
        };
        top.SetResource(resource);
        TestDefenseStructure bottom = new(priority: 2_130_706_400, defensePriority: DefensePriority.None, requiredStrength: null, connectsRoads: false)
        {
            Holder = EngineFixture.Engine,
        };
        bottom.SetResource(resource);
        _ = field.AddHexSprite(bottom, hexNumber: 0);
        _ = field.AddHexSprite(top, hexNumber: 0);

        bool connects = field.Fold<Structure, bool>(false, fold: static (any, structure, visit) => structure.ConnectsRoads(visit) || any);

        Assert.True(connects);
        Assert.Equal(1, top.ConnectsRoadsCalls);
        Assert.Equal(1, bottom.ConnectsRoadsCalls);
    }

    // M9 0x1201 preset 0 pin: base PlayerStructure returns null so AskReference continues to ProductionPlace.
    [Fact]
    public void GetProductionControlContinuesPastPlainPlayerStructureToProductionPlace()
    {
        using PlayerStructureResource resource = CreateStructureResource();
        MapField field = CreateField();

        PlayerStructure plainStructure = new(null) { Holder = EngineFixture.Engine };
        plainStructure.SetResource(resource);

        ProductionPlace place = new(null!) { Holder = EngineFixture.Engine };
        place.SetResource(resource);
        ProductionControl expectedControl = place.ProductionControl;

        _ = field.AddHexSprite(place, hexNumber: 0);
        _ = field.AddHexSprite(plainStructure, hexNumber: 0);

        Assert.Same(expectedControl, field.GetProductionControl());
    }
}
