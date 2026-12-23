using System.Reflection;

using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

// A negotiation preflight settles the action before any target effect (deviations.md section 110).
[Collection("Engine")]
[EngineState]
public sealed class NegotiateTransactionTests
{
    static NegotiateTransactionTests() => _ = EngineClass.Register(classId: 900_001, create: static owner => new MinimalUnit(owner));

    private sealed class MinimalUnit(CustomNode? owner) : Unit(owner)
    {
        public override int Moves => 40;

        public override int GetMovePoints() => 40;

        public override int GetHitPoints() => 10;

        public override int GetHits() => 10;

        public override MoveTypes GetMoveTypes() => MoveTypes.Walking;

        public override bool GetTransporter() => false;

        public override int GetAbilityLevel(AbilityId abilityId) => 0;

        public override int GetRace() => -1;

        public override int GetUnitMoraleValue(PlayerId? player, int independentRelation) => 0;

        public override bool CanJoin(PlayerId? player) => true;

        public override int JoinAmount(PlayerId? player) => 0;

        public override bool OfferToJoin(PlayerId? player) => true;
    }

    private sealed class NegotiationProbeSprite(int priority) : HexSprite(null!), INegotiationParty
    {
        public int Offers { get; private set; }

        public Func<NegotiateTokenEvent, bool?>? Answer { get; set; }

        public override int GetShowPriority() => priority;

        public bool IncomingNegotiateRequest(NegotiateRequestEventLog request, MapFieldVisit visit) => false;

        public bool? IncomingNegotiateOffer(NegotiateTokenEvent offer, MapFieldVisit visit)
        {
            Offers++;
            return Answer?.Invoke(offer);
        }

        public sbyte? GetIndependentRelation(MapFieldVisit visit) => null;
    }

    private sealed class CountingMoveTokenEvent(CustomNode? owner) : MoveArmyTokenEvent(owner)
    {
        public int ReleaseCount { get; private set; }

        public override int Release()
        {
            ReleaseCount++;
            return base.Release();
        }
    }

    private sealed class TargetFixture : IDisposable
    {
        private readonly IDisposable _scope;

        public TargetFixture(bool cityTarget, bool reject, int movePoints = 50, int buyerGems = 1_000, int offeredGold = 150)
        {
            Map = new StrategicMap(null, holder: EngineFixture.Engine) { Day = 2 };
            _scope = EngineFixture.UseMap(Map);
            MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = Map };
            MapLevel level = new(container);
            level.CreateMapFieldList(4, 4);
            container.Width = 4;
            container.Height = 4;
            container.LevelCount = 1;
            Map.MapContainer = container;
            EngineFixture.Engine.ActivateEngineObject(level);
            while (Map.Players.Count < 2)
            {
                Player added = new(null) { Holder = EngineFixture.Engine };
                added.SetOwner(Map.Players);
            }

            Map.Players[0].PlayerIndex = PlayerId.Independent;
            Map.Players[0].PlayerType = PlayerType.Independent;
            Map.Players[1].PlayerIndex = PlayerId.Player1;
            Map.Players[1].PlayerType = PlayerType.Cpu1;
            Map.Players[1].Status = PlayerStatus.Playing;
            Map.Players[1].SetGems(buyerGems);
            Map.Players[1].MagicControl.SetMana(100);
            while (Map.Races.Count < 2)
            {
                _ = new Race(Map.Races);
            }

            PlayerCommunicationControl communicationControl = new(Map);
            _ = communicationControl.Setup(2);
            communicationControl.GetPlayers(1)!.ConnectionMode = ConnectionMode.Local;
            _ = Map.PlayerCommunicator.ActivatePlayerCommunicationControl(communicationControl);
            Map.TokenManager!.Initialize(Map.PlayerCommunicator);
            BuyerArmy = CreateArmy(level.GetField(1, 1), player: PlayerId.Player1, unit: out _);
            MapField targetField = level.GetField(2, 1);
            TargetArmy = CreateArmy(targetField, player: PlayerId.Independent, unit: out MinimalUnit targetUnit);
            TargetUnit = targetUnit;
            Probe = new NegotiationProbeSprite(priority: 2_130_706_440);
            _ = targetField.AddHexSprite(Probe, hexNumber: 0);
            if (cityTarget)
            {
                Resource resource = new(null!) { Holder = EngineFixture.Engine };
                resource.TerrainList.SetTerrain(0, value: 1);
                IEngineAttachment.WalkAttachToEngine(resource, engine: EngineFixture.Engine);
                City = new City(null!, holder: EngineFixture.Engine);
                City.SetResource(resource);
                City.Player = PlayerId.Independent;
                City.SetOwner(targetField);
                typeof(City).GetProperty(nameof(City.Race))!.SetValue(City, value: 0);
                typeof(MultiHexMapObject).GetProperty("StoredHexX", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(City, value: 2);
                typeof(MultiHexMapObject).GetProperty("StoredHexY", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(City, value: 1);
            }

            Token = new NegotiateTokenEvent(null)
            {
                Holder = EngineFixture.Engine,
                Player = PlayerId.Player1,
                Object = cityTarget ? NegotiateObject.City : NegotiateObject.Army,
                Gold = offeredGold,
                Offer = reject ? NegotiateTokenEvent.NegotiateOffer.ForceOffer : NegotiateTokenEvent.NegotiateOffer.OfferBribe,
                ArmyId = BuyerArmy.CreateId(1),
                Location = new MapCoordinate(2, 1, 0),
                MovePoints = movePoints,
                Result = reject ? NegotiateTokenEvent.NegotiateResult.Reject : NegotiateTokenEvent.NegotiateResult.Accept,
            };
            Executor = Map.TokenManager.TokenExecutor;
        }

        public StrategicMap Map { get; }
        public NegotiateTokenEvent Token { get; }
        public TokenExecutor Executor { get; }
        public Army BuyerArmy { get; }
        public Army TargetArmy { get; }
        public MinimalUnit TargetUnit { get; }
        public NegotiationProbeSprite Probe { get; }
        public City? City { get; }

        public int Messages
        {
            get
            {
                int count = 0;
                for (int index = 0; index < Map.Players.Count; index++)
                {
                    count += Map.Players.GetPlayers(index)!.EventLogbook.GetCount();
                }

                return count;
            }
        }

        public void Dispose()
        {
            Token.Dispose();
            _scope.Dispose();
            Map.Dispose();
        }

        private Army CreateArmy(MapField field, PlayerId? player, out MinimalUnit unit)
        {
            ArmyHexSprite sprite = new(null) { Holder = EngineFixture.Engine };
            sprite.SetOwner(field);
            sprite.Connect();
            sprite.Army!.Player = player;
            unit = new MinimalUnit(null) { Holder = EngineFixture.Engine, Player = player };
            _ = sprite.Army.AddChild(unit);
            unit.SetOwnerWithoutNotify(sprite.Army);
            sprite.Army.SetMapCoordinate(field.HexX, field.HexY, field.HexLevel);
            return sprite.Army;
        }
    }

    [Fact]
    public void ArmyAcceptWithTooFewMovePointsChangesNothing() => AssertUnchanged(cityTarget: false, reject: false);

    [Fact]
    public void ArmyRejectWithTooFewMovePointsChangesNothing() => AssertUnchanged(cityTarget: false, reject: true);

    [Fact]
    public void CityAcceptWithTooFewMovePointsChangesNothing() => AssertUnchanged(cityTarget: true, reject: false);

    [Fact]
    public void CityRejectWithTooFewMovePointsChangesNothing() => AssertUnchanged(cityTarget: true, reject: true);

    private static void AssertUnchanged(bool cityTarget, bool reject, int movePoints = 50, int buyerGems = 1_000, int offeredGold = 150)
    {
        using TargetFixture fixture = new(cityTarget, reject, movePoints, buyerGems, offeredGold);
        PlayerId? targetOwner = fixture.TargetArmy.Player;
        PlayerId? targetUnitOwner = fixture.TargetUnit.Player;
        PlayerId? cityOwner = fixture.City?.Player;
        int targetUnits = fixture.TargetArmy.Units.Count;
        int buyerUnits = fixture.BuyerArmy.Units.Count;
        int messages = fixture.Messages;
        int immediateMessages = 0;
        WarningLogger logger = new();
        using IDisposable loggerIsolation = logger.Isolate();
        fixture.Map.ShowingMessage += (_, _) => immediateMessages++;

        Assert.True(fixture.Token.Validate());
        if (reject)
        {
            typeof(TokenExecutor).GetProperty(nameof(TokenExecutor.State))!.SetValue(fixture.Executor, value: TokenExecutorStates.Executing);
        }

        fixture.Map.SynchronizeBegin();
        ExecuteResult result;
        try
        {
            result = fixture.Executor.ExecuteTokenEvent(fixture.Token);
        }
        finally
        {
            fixture.Map.SynchronizeEnd();
        }

        Assert.Equal(ExecuteResult.Done, result);
        Assert.Equal(0, fixture.Probe.Offers);
        Assert.Equal(targetOwner, fixture.TargetArmy.Player);
        Assert.Equal(targetUnitOwner, fixture.TargetUnit.Player);
        Assert.Equal(cityOwner, fixture.City?.Player);
        Assert.Equal(buyerGems, fixture.Map.Players[PlayerId.Player1].Gems);
        Assert.Equal(100, fixture.Map.Players[PlayerId.Player1].MagicControl.Mana);
        Assert.Equal(targetUnits, fixture.TargetArmy.Units.Count);
        Assert.Equal(buyerUnits, fixture.BuyerArmy.Units.Count);
        Assert.Equal(messages, fixture.Messages);
        Assert.Equal(0, immediateMessages);
        Assert.Equal(0, fixture.Executor.Events.Count);
        Assert.Empty(logger.Texts);
    }

    [Fact]
    public void ArmyAcceptWithTooLittleGoldAtAnswerChangesNothing()
        => AssertUnchanged(cityTarget: false, reject: false, movePoints: 0, buyerGems: 10, offeredGold: 40);

    [Fact]
    public void CityAcceptWithTooLittleGoldAtAnswerChangesNothing()
        => AssertUnchanged(cityTarget: true, reject: false, movePoints: 0, buyerGems: 10, offeredGold: 40);

    [Fact]
    public void ArmyAcceptPaysOnceAndRunsPreparedMove()
    {
        using TargetFixture fixture = new(cityTarget: false, reject: false, movePoints: 0, buyerGems: 1_000, offeredGold: 40);
        SetExecuting(fixture.Executor);

        Assert.Equal(ExecuteResult.Done, ExecuteThroughExecutor(fixture, fixture.Token));
        Assert.Equal(PlayerId.Player1, fixture.TargetArmy.Player);
        Assert.Equal(960, fixture.Map.Players[PlayerId.Player1].Gems);
        Assert.Equal(1, fixture.Executor.Events.Count);
        ArmyCombineMoveTokenEvent move = Assert.IsType<ArmyCombineMoveTokenEvent>(fixture.Executor.Events[0]);

        ExecuteResult moveResult = ExecuteThroughExecutor(fixture, token: move);
        for (int pass = 0; moveResult == ExecuteResult.Retry && pass < 10; pass++)
        {
            moveResult = ExecuteThroughExecutor(fixture, token: move);
        }

        Assert.Equal(ExecuteResult.Done, moveResult);
        Assert.Equal(960, fixture.Map.Players[PlayerId.Player1].Gems);
        Assert.Empty(fixture.BuyerArmy.Units);
        Assert.Equal(2, fixture.TargetArmy.Units.Count);
        fixture.Executor.Events.Delete(0);
    }

    [Fact]
    public void AcceptWithoutPaymentReleasesPreparedMove()
    {
        using TargetFixture fixture = new(cityTarget: false, reject: false, movePoints: 0, buyerGems: 1_000, offeredGold: 40);
        CountingMoveTokenEvent move = PrepareCountedAcceptMove(fixture.Token);
        fixture.Map.Players[PlayerId.Player1].SetGems(10);

        fixture.Token.Accept();

        Assert.Equal(10, fixture.Map.Players[PlayerId.Player1].Gems);
        Assert.Equal(1, move.ReleaseCount);
        Assert.Null(s_acceptMoveField.GetValue(fixture.Token));
    }

    [Fact]
    public void TargetWithoutAnAnswerReleasesPreparedMove()
    {
        using TargetFixture fixture = new(cityTarget: false, reject: false, movePoints: 0);
        CountingMoveTokenEvent? move = null;
        fixture.Probe.Answer = offer =>
        {
            move = ReplaceAcceptMoveWithCounter(offer);
            return true;
        };

        _ = ExecuteThroughExecutor(fixture, fixture.Token);

        Assert.NotNull(move);
        Assert.Equal(1, move.ReleaseCount);
        Assert.Null(s_acceptMoveField.GetValue(fixture.Token));
    }

    [Fact]
    public void TargetExceptionReleasesPreparedMove()
    {
        using TargetFixture fixture = new(cityTarget: false, reject: false, movePoints: 0);
        CountingMoveTokenEvent? move = null;
        fixture.Probe.Answer = offer =>
        {
            move = ReplaceAcceptMoveWithCounter(offer);
            throw new InvalidOperationException("target failed");
        };

        _ = Assert.Throws<InvalidOperationException>(() => fixture.Token.Execute(fixture.Executor));

        Assert.NotNull(move);
        Assert.Equal(1, move.ReleaseCount);
        Assert.Null(s_acceptMoveField.GetValue(fixture.Token));
    }

    [Fact]
    public void DisposeBeforeExecutionReleasesPreparedMove()
    {
        using TargetFixture fixture = new(cityTarget: false, reject: false, movePoints: 0);
        CountingMoveTokenEvent move = PrepareCountedAcceptMove(fixture.Token);

        fixture.Token.Dispose();

        Assert.Equal(1, move.ReleaseCount);
        Assert.Null(s_acceptMoveField.GetValue(fixture.Token));
    }

    [Fact]
    public void HandoffGivesUpTokenOwnershipBeforeDispose()
    {
        using TargetFixture fixture = new(cityTarget: false, reject: false, movePoints: 0, offeredGold: 40);
        CountingMoveTokenEvent move = PrepareCountedAcceptMove(fixture.Token);
        SetExecuting(fixture.Executor);

        fixture.Token.Accept();
        fixture.Token.Dispose();

        Assert.Equal(960, fixture.Map.Players[PlayerId.Player1].Gems);
        Assert.Equal(1, move.ReleaseCount);
        Assert.Null(s_acceptMoveField.GetValue(fixture.Token));
        Assert.Same(move, fixture.Executor.Events[0]);
    }

    private static readonly FieldInfo s_acceptMoveField = typeof(NegotiateTokenEvent).GetField("_acceptMove", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException("Missing prepared accept move field");

    private static CountingMoveTokenEvent PrepareCountedAcceptMove(NegotiateTokenEvent token)
    {
        Assert.True(token.Validate());
        MethodInfo prepare = typeof(NegotiateTokenEvent).GetMethod("PrepareAnswer", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Missing answer preparation");
        Assert.True((bool)prepare.Invoke(obj: token, parameters: null)!);
        return ReplaceAcceptMoveWithCounter(token);
    }

    private static CountingMoveTokenEvent ReplaceAcceptMoveWithCounter(NegotiateTokenEvent token)
    {
        MoveArmyTokenEvent? prepared = (MoveArmyTokenEvent?)s_acceptMoveField.GetValue(token);
        Assert.NotNull(prepared);
        _ = prepared.Release();
        CountingMoveTokenEvent counted = new(null) { Holder = EngineFixture.Engine };
        s_acceptMoveField.SetValue(token, value: counted);
        return counted;
    }

    private static void SetExecuting(TokenExecutor executor)
        => typeof(TokenExecutor).GetProperty(nameof(TokenExecutor.State))!.SetValue(executor, value: TokenExecutorStates.Executing);

    private static ExecuteResult ExecuteThroughExecutor(TargetFixture fixture, TokenEvent token)
    {
        fixture.Map.SynchronizeBegin();
        try
        {
            return fixture.Executor.ExecuteTokenEvent(token);
        }
        finally
        {
            fixture.Map.SynchronizeEnd();
        }
    }
}
