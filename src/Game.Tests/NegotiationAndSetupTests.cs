using Aow.Engine.Nodes;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.UI.Dialogs;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;

namespace Aow.Game.Tests;

// Negotiation refusal and setup failure follow-ups. Deviations.md sections 110 and 111.
[Collection("Engine")]
[EngineState]
public sealed class NegotiationAndSetupTests
{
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
    }

    private sealed class IndependentOwnerSprite(int priority) : HexSprite(null!), IFieldOwner
    {
        public override int GetShowPriority() => priority;

        public MoveAction GetMoveAction(PlayerId? player, MoveAction currentAction, MapFieldVisit visit) => currentAction;

        public PlayerId? GetFieldPlayer(MapFieldVisit visit) => PlayerId.Independent;

        public PlayerId? GetPlayerSeen(MapFieldVisit visit, bool seenAlways) => PlayerId.Independent;
    }

    private sealed class NegotiationFixture : IDisposable
    {
        private readonly IDisposable _scope;

        public NegotiationFixture(bool reject)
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
            Map.Players[1].SetGems(100);
            PlayerCommunicationControl communicationControl = new(Map);
            _ = communicationControl.Setup(2);
            communicationControl.GetPlayers(1)!.ConnectionMode = ConnectionMode.Local;
            _ = Map.PlayerCommunicator.ActivatePlayerCommunicationControl(communicationControl);
            Map.TokenManager!.Initialize(Map.PlayerCommunicator);
            MapField origin = level.GetField(1, 1);
            ArmyHexSprite armySprite = new(null) { Holder = EngineFixture.Engine };
            armySprite.SetOwner(origin);
            armySprite.Connect();
            armySprite.Army!.Player = PlayerId.Player1;
            MinimalUnit unit = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
            _ = armySprite.Army.AddChild(unit);
            unit.SetOwnerWithoutNotify(armySprite.Army);
            armySprite.Army.SetMapCoordinate(1, 1, 0);
            MapField targetField = level.GetField(2, 1);
            targetField.FieldFlags |= MapField.OwnerFlag;
            _ = targetField.AddHexSprite(new IndependentOwnerSprite(priority: 2_130_706_400), hexNumber: 0);
            Token = new NegotiateTokenEvent(null)
            {
                Holder = EngineFixture.Engine,
                Player = PlayerId.Player1,
                Object = NegotiateObject.Army,
                Gold = 40,
                Offer = reject ? NegotiateTokenEvent.NegotiateOffer.ForceOffer : NegotiateTokenEvent.NegotiateOffer.OfferBribe,
                ArmyId = armySprite.Army.CreateId(1),
                Location = new MapCoordinate(2, 1, 0),
                MovePoints = 50,
                Result = reject ? NegotiateTokenEvent.NegotiateResult.Reject : NegotiateTokenEvent.NegotiateResult.Accept,
            };
            Executor = Map.TokenManager.TokenExecutor;
        }

        public StrategicMap Map { get; }
        public NegotiateTokenEvent Token { get; }
        public TokenExecutor Executor { get; }

        public void SetExecuting() => typeof(TokenExecutor).GetProperty(nameof(TokenExecutor.State))!.SetValue(Executor, value: TokenExecutorStates.Executing);

        public void Dispose()
        {
            Token.Dispose();
            _scope.Dispose();
            Map.Dispose();
        }
    }

    private sealed class ThrowingLeader(CustomNode? owner) : Leader(owner)
    {
        public override void Assign(EngineObject? source, GameEngine? engine) => throw new InvalidOperationException("leader assign failed");
    }

    [Fact]
    public void AcceptWithStoredCostAboveCurrentPointsTakesNoGoldAndQueuesNoMove()
    {
        using NegotiationFixture fixture = new(reject: false);

        Assert.True(fixture.Token.Validate());
        fixture.Token.Accept();

        Assert.Equal(100, fixture.Map.Players[PlayerId.Player1].Gems);
        Assert.Equal(0, fixture.Executor.Events.Count);
    }

    [Fact]
    public void RejectWithStoredCostAboveCurrentPointsQueuesNoAttackAndDoesNotThrow()
    {
        using NegotiationFixture fixture = new(reject: true);
        fixture.SetExecuting();

        Assert.True(fixture.Token.Validate());
        fixture.Token.Reject();

        Assert.Equal(100, fixture.Map.Players[PlayerId.Player1].Gems);
        Assert.Equal(0, fixture.Executor.Events.Count);
    }

    [Fact]
    public void TransferFailureClosesTheSynchronizedBracket()
    {
        GameEngine engine = EngineFixture.Engine;
        WorldMapCampaign? previousCampaign = engine.Campaign;
        using StrategicMap map = new(null, holder: engine);
        using IDisposable scope = EngineFixture.UseMap(map);
        using WorldMapCampaign campaign = new(null!) { Holder = engine };
        SetCampaign(engine, campaign: campaign);
        map.Players[PlayerId.Player1].PlayerType = PlayerType.Human;
        map.Players[PlayerId.Player1].SetLeader(null);
        try
        {
            CampaignTransferSettings settings = new(null) { Holder = engine };
            _ = Assert.Throws<NullReferenceException>(settings.ExecuteSelection);
            Assert.False(map.Synchronized);
        }
        finally
        {
            SetCampaign(engine, campaign: previousCampaign);
        }
    }

    [Fact]
    public void LeaderAssignFailureClearsUpdatingFromLibrary()
    {
        using StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable scope = EngineFixture.UseMap(map);
        ThrowingLeader leader = new(null) { Holder = EngineFixture.Engine };
        map.Players[PlayerId.Player1].SetLeader(leader);
        SetupEvents events = new(new UIContext(EngineFixture.Engine));
        using SetupControl control = new(events);
        control.Settings.MapDay = 0;
        _ = new PlayerSetupSettings(control.Settings) { PlayerId = PlayerId.Player1 };

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(control.SetupMap);
        Assert.Equal("leader assign failed", error.Message);
        Assert.False(leader.Mode.Contains(HeroModes.UpdatingFromLibrary));
    }

    private static void SetCampaign(GameEngine engine, WorldMapCampaign? campaign)
        => typeof(GameEngine).GetProperty(nameof(GameEngine.Campaign))!.SetValue(engine, value: campaign);
}
