using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Events;
using Aow.Game.Invariants;
using Aow.Game.Layout;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Abilities.Passive;
using Aow.Game.Magic.Spells;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.UI;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Graphics;

namespace Aow.Game.Tests;

// A hero channels a unit spell that costs more than one turn of casting points. The ready
// event opens spell casting, targets are picked, and CanCast sees the prepared spell.
// Each cast fact then runs the queued token and checks the charge.
[Collection("Engine")]
[EngineState]
public sealed class PreparedUnitSpellCastTests
{
    // Spells.pfs stores Wind Walking at 44. The playtest dialog showed 88. This stand-in carries
    // a chosen base cost on the one registered object.
    private sealed class PricedWindWalking : WindWalking
    {
        public PricedWindWalking(EngineObject holder, int baseManaCost) : base(owner: null!, holder: holder)
        {
            BaseManaCost = baseManaCost;
            ManaUpkeep = 8;
        }
    }

    // Validate refuses a target with no hit points. A plain troop reports none.
    private sealed class LivingTroop : Troop
    {
        public LivingTroop() : base(owner: null) => Holder = EngineFixture.Engine;

        public override int GetHitPoints() => 1;
    }

    // The local input releases the caster after the dialog takes its own reference. This one keeps that reference.
    private sealed class HoldingPlayerInput : IPlayerInput
    {
        public UnitSpellCaster? Caster { get; private set; }

        public void ChooseSpellTargets(SpellCaster caster)
        {
            if (caster is UnitSpellCaster unitCaster)
            {
                Caster = unitCaster;
                _ = unitCaster.AddRef();
            }

            _ = caster.Release();
        }

        public void ChooseCombatSpellTarget(CombatSpellCaster caster) => _ = caster.Release();
    }

    private sealed class PreparedCast : IDisposable
    {
        private readonly ImageLibraryManager _images = new(owner: null);
        private readonly IDisposable _packScope;
        private readonly IDisposable _mapScope;
        private readonly FieldInfo _localInputField;
        private readonly object? _previousInput;
        private readonly HoldingPlayerInput _holding = new();
        private bool _disposed;

        private PreparedCast()
        {
            Pack = EngineFixture.CreateGamePack(_images);
            _packScope = EngineFixture.UsePack(Pack);
            Map = new StrategicMap(owner: null, holder: EngineFixture.Engine)
            {
                SeatedPlayer = PlayerId.Player1,
                Day = 2,
            };
            Map.SynchronizeBegin();
            _mapScope = EngineFixture.UseMap(Map);
            FieldInfo? field = MemberNames.Field(typeof(GameEngine), name: "LocalInput");
            _localInputField = field ?? throw new InvalidOperationException("GameEngine.LocalInput has no field.");
            _previousInput = _localInputField.GetValue(EngineFixture.Engine);
        }

        public StrategicMap Map { get; }
        public GamePack Pack { get; }
        public Hero Hero { get; private set; } = null!;
        public Player Human { get; private set; } = null!;
        public PricedWindWalking Spell { get; private set; } = null!;
        public HeroResource HeroResource { get; private set; } = null!;
        public UnitControl Units { get; private set; } = null!;
        public int SpellCastingActivations { get; private set; }
        public UnitSpellCaster? Caster { get; private set; }
        public List<Troop> Targets { get; } = [];

        public static PreparedCast Channel(int baseManaCost, bool doubleAir, int? pointsAtStart = null, bool untilReady = true)
        {
            PreparedCast prepared = new();
            try
            {
                prepared.Start(baseManaCost, doubleAir: doubleAir, pointsAtStart: pointsAtStart, untilReady: untilReady);
                return prepared;
            }
            catch
            {
                prepared.Dispose();
                throw;
            }
        }

        public void ExecuteReadyEvent()
        {
            SpellCastEventLog? ready = null;
            for (int i = 0; i < Human.EventLogbook.GetCount(); i++)
            {
                if (Human.EventLogbook[i] is SpellCastEventLog spellCast)
                {
                    ready = spellCast;
                }
            }

            if (ready is null)
            {
                throw new InvalidOperationException("The ready event is missing.");
            }

            if (Hero.CastingSpellId != ready.SpellId)
            {
                throw new InvalidOperationException("The ready event names another spell.");
            }

            _ = ready.Execute(mode: true, trigger: ExecuteTrigger.User, done: null!);
        }

        public void SetAirDoubled(bool doubled)
        {
            GlobalMagicControl magic = Map.GlobalMagicControl ?? throw new InvalidOperationException("The map has no global magic control.");
            bool now = magic.GetSphereManaDoubled(MagicSphere.Air);
            if (doubled && !now)
            {
                magic.IncrementDoubleSphereManaCount(MagicSphere.Air);
            }
            else if (!doubled && now)
            {
                magic.DecrementDoubleSphereManaCount(MagicSphere.Air);
            }
        }

        public void SetInput(IPlayerInput input) => _localInputField.SetValue(EngineFixture.Engine, value: input);

        public ArmyHexSprite AddTargetParty()
        {
            ArmyHexSprite party = new(owner: null) { Holder = EngineFixture.Engine };
            AddLivingTarget(party, unitId: 8);
            return party;
        }

        public void AddCompanion(ArmyHexSprite party) => AddLivingTarget(party, unitId: 9);

        // The token reads the first target's location before it enchants. An unplaced army
        // reports none. The hex stays inside the grid so the army update can read the field.
        // The full activate path needs race relations this map does not build, so the hex is
        // stored and the activated flag is set on its own.
        public void PlaceParty(ArmyHexSprite party)
        {
            Army partyArmy = party.Army ?? throw new InvalidOperationException("The party sprite has no army.");
            partyArmy.Location = new MapCoordinate(X: 1, Y: 1, MapLevel: 0);
            partyArmy.Status |= ArmyStatuses.Activated;
        }

        public void OpenWithTargets(int count)
        {
            if (count is < 1 or > 2)
            {
                throw new InvalidOperationException("The fixture opens one or two targets.");
            }

            SetInput(_holding);
            ArmyHexSprite party = AddTargetParty();
            if (count == 2)
            {
                AddCompanion(party);
            }

            PlaceParty(party);
            Spell.TargetPartySelected(Hero, party: party);
            Caster = _holding.Caster ?? throw new InvalidOperationException("The caster did not open.");
            Caster.SetSelection(Caster.ValidSelection);
        }

        public int QueuedTokenCount()
        {
            TokenControl control = TokenControlOrThrow();
            return control.GetCount();
        }

        // The synthetic map is not a started game. The cheap invariant rules report the leader
        // and the party, and the default trace listener ends the process. The charge does not
        // depend on those rules.
        public ExecuteResult ProcessQueuedCast()
        {
            TokenManager manager = Map.TokenManager ?? throw new InvalidOperationException("The map has no token manager.");
            TokenExecutor executor = manager.TokenExecutor ?? throw new InvalidOperationException("The map has no token executor.");
            TokenControl control = TokenControlOrThrow();
            if (control.GetCount() != 1)
            {
                throw new InvalidOperationException("The cast queued " + control.GetCount().ToString(CultureInfo.InvariantCulture) + " tokens.");
            }

            TokenEvent tokenEvent = control[0];
            if (tokenEvent is not UnitSpellTokenEvent spellEvent)
            {
                throw new InvalidOperationException("Queued " + tokenEvent.GetType().Name + ".");
            }

            if (spellEvent.TargetUnitIds.Count == 0)
            {
                throw new InvalidOperationException("The queued token has no targets. ExecuteCount=" + executor.ExecuteCount.ToString(CultureInfo.InvariantCulture) + ".");
            }

            List<string> failures = [];
            TraceListener[] saved = new TraceListener[Trace.Listeners.Count];
            Trace.Listeners.CopyTo(saved, index: 0);
            RecordingTraceListener.Install(record: failures.Add);
            Action<string> previousMessage = LegacyApplication.MessageHandler;
            string? hostMessage = null;
            LegacyApplication.MessageHandler = message => hostMessage = message;
            string? shown = null;
            Map.ShowingMessage += (_, args) => shown = args.Info.Text;
            bool previousChecks = InvariantChecks.IsEnabled;
            InvariantChecks.IsEnabled = false;
            try
            {
                ExecuteResult result = spellEvent.Execute(executor);
                string? problem = failures.Count == 0 ? hostMessage ?? shown : string.Join(separator: "\n", values: failures);
                string detail = " targets=" + spellEvent.TargetUnitIds.Count.ToString(CultureInfo.InvariantCulture)
                    + " executeCount=" + executor.ExecuteCount.ToString(CultureInfo.InvariantCulture);
                return problem is null ? result : throw new InvalidOperationException(problem + detail);
            }
            finally
            {
                InvariantChecks.IsEnabled = previousChecks;
                LegacyApplication.MessageHandler = previousMessage;
                Trace.Listeners.Clear();
                Trace.Listeners.AddRange(saved);
            }
        }

        public string Describe(UnitSpellCaster caster, bool allowed, string reason)
        {
            Spell costSpell = Pack.SpellControl[caster.CasterSpellId] ?? throw new InvalidOperationException("The caster spell is not registered.");
            GlobalMagicControl magic = Map.GlobalMagicControl ?? throw new InvalidOperationException("The map has no global magic control.");
            return string.Join(
                separator: "\n",
                values:
                [
                    "heroCastingSpellId=" + SpellIdExtensions.ToOriginal(Hero.CastingSpellId).ToString(CultureInfo.InvariantCulture),
                    "casterSpellId=" + caster.CasterSpellId.Value.ToString(CultureInfo.InvariantCulture),
                    "idsEqual=" + (Hero.CastingSpellId == caster.CasterSpellId).ToString(),
                    "castingReady=" + Hero.CastingReady().ToString(),
                    "castingManaValue=" + Hero.CastingManaValue.ToString(CultureInfo.InvariantCulture),
                    "castingProgress=" + Hero.CastingProgress.ToString(CultureInfo.InvariantCulture),
                    "selectionMask=" + caster.SelectionMask.ToString(CultureInfo.InvariantCulture),
                    "selectionCount=" + caster.GetSelectionCount().ToString(CultureInfo.InvariantCulture),
                    "baseManaCost=" + costSpell.BaseManaCost.ToString(CultureInfo.InvariantCulture),
                    "castingMana=" + Hero.CastingMana(costSpell).ToString(CultureInfo.InvariantCulture),
                    "requiredMana=" + caster.GetRequiredMana().ToString(CultureInfo.InvariantCulture),
                    "gate=" + (caster.GetRequiredMana() - Hero.CastingMana(costSpell)).ToString(CultureInfo.InvariantCulture),
                    "castingPoints=" + Hero.GetCastingPoints().ToString(CultureInfo.InvariantCulture),
                    "castingPointsMax=" + Hero.GetCastingPointsMax().ToString(CultureInfo.InvariantCulture),
                    "playerMana=" + Human.MagicControl.Mana.ToString(CultureInfo.InvariantCulture),
                    "sphereDoubled=" + magic.GetSphereManaDoubled(costSpell.MagicSphere).ToString(),
                    "queuedTokens=" + QueuedTokenCount().ToString(CultureInfo.InvariantCulture),
                    "canCast=" + allowed.ToString(),
                    "reason=" + reason,
                    "spellCastingActivations=" + SpellCastingActivations.ToString(CultureInfo.InvariantCulture),
                ]);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _ = Caster?.Release();
            _localInputField.SetValue(EngineFixture.Engine, value: _previousInput);
            HeroResource?.Dispose();
            Map.Dispose();
            _mapScope.Dispose();
            _packScope.Dispose();
            _images.Dispose();
        }

        private TokenControl TokenControlOrThrow()
        {
            TokenManager manager = Map.TokenManager ?? throw new InvalidOperationException("The map has no token manager.");
            return manager.GetTokenControl(PlayerId.Player1) ?? throw new InvalidOperationException("Player 1 has no token control.");
        }

        private void AddLivingTarget(ArmyHexSprite party, int unitId)
        {
            Troop target = new LivingTroop { UnitId = unitId, Player = PlayerId.Player1 };
            Army partyArmy = party.Army ?? throw new InvalidOperationException("The party sprite has no army.");
            partyArmy.Player = PlayerId.Player1;
            if (!partyArmy.AddUnit(target))
            {
                throw new InvalidOperationException("The target did not join the party.");
            }

            Units.RegisterUnit(target);
            Targets.Add(target);
        }

        private void Start(int baseManaCost, bool doubleAir, int? pointsAtStart, bool untilReady)
        {
            EnsureGrid();
            Spell = new PricedWindWalking(holder: EngineFixture.Engine, baseManaCost: baseManaCost);
            Pack.SpellControl.RegisterSpell(Spell);
            SpellCastingAbility spellCasting = new(owner: null!, holder: EngineFixture.Engine);
            Pack.AbilityControl.RegisterAbility(spellCasting);
            Pack.AbilityControl.RegisterAbility(new WindWalkingEnchantment(owner: null!, holder: EngineFixture.Engine));
            // The army update after the enchantment expands reads these two by id.
            Pack.AbilityControl.RegisterAbility(new VisionAbility(owner: null!, holder: EngineFixture.Engine));
            Pack.AbilityControl.RegisterAbility(new LeadershipAbility(owner: null!, holder: EngineFixture.Engine));

            Player? human = Map.Players.GetPlayers(PlayerId.Player1);
            Human = human ?? throw new InvalidOperationException("Player 1 is missing.");
            Human.PlayerType = PlayerType.Human;
            Human.MagicControl.SetMana(500);
            // Morale on an activated party reads the player's race alignment.
            if (Pack.RaceResources.Count == 0)
            {
                _ = new RaceResource(Pack.RaceResources);
            }

            Human.PlayerRace = 0;
            if (Map.TokenManager is null)
            {
                throw new InvalidOperationException("The map has no token manager.");
            }

            // Cast queues a token only for a local player whose token control exists.
            LocalPlayerCommunicationControl communication = new(EngineFixture.Engine);
            communication.Setup(Map.Players.Count);
            for (int i = 0; i < Map.Players.Count; i++)
            {
                Player? seated = Map.Players.GetPlayers(i) ?? throw new InvalidOperationException("A player slot is missing.");
                communication.SetConnectionMode(
                    mode: seated.PlayerType == PlayerType.Human ? ConnectionMode.Local : ConnectionMode.Global,
                    index: PlayerId.FromInt32(i));
            }

            _ = Map.PlayerCommunicator.ActivatePlayerCommunicationControl(communication);
            communication.Release();
            Map.TokenManager.Initialize(Map.PlayerCommunicator);

            if (doubleAir)
            {
                SetAirDoubled(doubled: true);
            }

            Leader leader = new(owner: null) { Holder = EngineFixture.Engine, UnitId = 7 };
            Hero = leader;
            leader.SetPlayer(PlayerId.Player1);
            HeroResource = new HeroResource(owner: null) { Holder = EngineFixture.Engine };
            leader.HeroResource = HeroResource;
            UnitControl? units = Map.UnitControl;
            Units = units ?? throw new InvalidOperationException("The map has no unit control.");
            Units.RegisterUnit(leader);
            Human.Leader = leader;
            if (!Hero.ExpandAbility(AbilityId.SpellCasting))
            {
                throw new InvalidOperationException("Spell Casting did not expand.");
            }

            MultiLevelAbilityData castingData = Hero.GetAbilityData<MultiLevelAbilityData>(AbilityId.SpellCasting);
            castingData.Level = 5;
            Map.AbilityActivated += (_, args) =>
            {
                if (args.Activation.AbilityId == AbilityId.SpellCasting && args.Activation.UnitId == Hero.UnitId)
                {
                    SpellCastingActivations++;
                }
            };

            if (pointsAtStart is int points)
            {
                Hero.SetCastingPoints(points);
            }

            if (!Hero.ExecuteStartCasting(SpellId.WindWalking))
            {
                throw new InvalidOperationException("Wind Walking did not start channeling.");
            }

            if (!untilReady)
            {
                return;
            }

            for (int turn = 0; turn < 5 && !Hero.CastingReady(); turn++)
            {
                Hero.NewTurn(PlayerId.Player1);
            }

            if (!Hero.CastingReady())
            {
                throw new InvalidOperationException("Wind Walking did not become ready.");
            }
        }

        // Exploration hides the party hex, so the cast effect plays no sound and draws no image.
        private void EnsureGrid()
        {
            MapContainer container = new(Map) { Holder = EngineFixture.Engine, Map = Map };
            Map.MapContainer = container;
            EngineFixture.Engine.ActivateEngineObject(container);
            MapLevel level = new(container) { Holder = EngineFixture.Engine, HexLevel = 0 };
            level.CreateMapFieldList(3, 3);
            container.Width = 3;
            container.Height = 3;
            container.LevelCount = 1;
            EngineFixture.Engine.ActivateEngineObject(level);
            for (int x = 0; x < 3; x++)
            {
                for (int y = 0; y < 3; y++)
                {
                    level.GetField(x, y).SetTerrain(TerrainType.Grass);
                }
            }

            Map.ExplorationEnabled = true;
        }
    }

    [Fact]
    public void ReadyWindWalkingWithOneTargetCreditsThePreparedCost()
    {
        // Gate asks for 0. The processed token charges 0.
        using PreparedCast prepared = PreparedCast.Channel(baseManaCost: 88, doubleAir: false);
        prepared.ExecuteReadyEvent();
        Assert.Equal(1, prepared.SpellCastingActivations);
        prepared.OpenWithTargets(count: 1);
        UnitSpellCaster caster = prepared.Caster ?? throw new InvalidOperationException("The caster did not open.");
        string reason = "";
        bool allowed = caster.CanCast(ref reason);
        string log = prepared.Describe(caster, allowed: allowed, reason: reason);
        Assert.True(allowed, userMessage: log);
        Assert.Equal(string.Empty, reason);
        Assert.Equal(0, GateAmount(prepared, caster: caster));
        Assert.Equal(88, caster.GetRequiredMana());
        Assert.Equal(12, prepared.Hero.GetCastingPoints());
        AssertProcessed(prepared, caster: caster, mana: 412, points: 12, log: log);
    }

    // Shipped Wind Walking costs 44. Earth Mastery doubles Air, so channeling stores 88 and the player
    // pays 88 at the start. On the ready turn that charge covers the one target. The token takes no
    // further points and no further mana.
    [Fact]
    public void DoubledAirWindWalkingCastsOnTheReadyTurnWithoutAnotherCharge()
    {
        // Gate asks for 0. The processed token charges 0.
        using PreparedCast prepared = PreparedCast.Channel(baseManaCost: 44, doubleAir: true);
        prepared.ExecuteReadyEvent();
        prepared.OpenWithTargets(count: 1);
        UnitSpellCaster caster = prepared.Caster ?? throw new InvalidOperationException("The caster did not open.");
        string reason = "";
        bool allowed = caster.CanCast(ref reason);
        string log = prepared.Describe(caster, allowed: allowed, reason: reason);
        Assert.True(allowed, userMessage: log);
        Assert.Equal(string.Empty, reason);
        Assert.Equal(0, GateAmount(prepared, caster: caster));
        Assert.Equal(88, caster.GetRequiredMana());
        Assert.Equal(44, prepared.Spell.BaseManaCost);
        Assert.Equal(88, prepared.Hero.CastingProgress);
        Assert.Equal(1, caster.GetSelectionCount());
        Assert.Equal(12, prepared.Hero.GetCastingPoints());
        Assert.Equal(412, prepared.Human.MagicControl.Mana);
        string combatReason = "";
        Assert.True(prepared.Hero.CanCastCombatSpell(SpellId.WindWalking, reason: ref combatReason), userMessage: combatReason);
        Assert.Equal(string.Empty, combatReason);
        AssertProcessed(prepared, caster: caster, mana: 412, points: 12, log: log);
    }

    // The following turn restores the Spell Casting V maximum of 50 points.
    // The stored charge still covers the one target, so the token takes nothing more.
    [Fact]
    public void DoubledAirWindWalkingCastsOnTheTurnAfterReady()
    {
        // Gate asks for 0. The processed token charges 0.
        using PreparedCast prepared = PreparedCast.Channel(baseManaCost: 44, doubleAir: true);
        prepared.ExecuteReadyEvent();
        Assert.Equal(12, prepared.Hero.GetCastingPoints());
        Assert.Equal(88, prepared.Hero.CastingProgress);
        Assert.True(prepared.Hero.CastingReady());
        prepared.Hero.NewTurn(PlayerId.Player1);
        Assert.True(prepared.Hero.CastingReady());
        Assert.Equal(88, prepared.Hero.CastingProgress);
        Assert.Equal(88, prepared.Hero.CastingManaValue);
        Assert.Equal(50, prepared.Hero.GetCastingPoints());
        Assert.True(prepared.Hero.CastingSpellId == SpellId.WindWalking);
        prepared.OpenWithTargets(count: 1);
        UnitSpellCaster caster = prepared.Caster ?? throw new InvalidOperationException("The caster did not open.");
        string reason = "";
        bool allowed = caster.CanCast(ref reason);
        string log = prepared.Describe(caster, allowed: allowed, reason: reason);
        Assert.True(allowed, userMessage: log);
        Assert.Equal(string.Empty, reason);
        Assert.Equal(0, GateAmount(prepared, caster: caster));
        Assert.Equal(88, caster.GetRequiredMana());
        Assert.Equal(44, prepared.Spell.BaseManaCost);
        Assert.Equal(1, caster.GetSelectionCount());
        Assert.Equal(50, prepared.Hero.GetCastingPoints());
        Assert.Equal(412, prepared.Human.MagicControl.Mana);
        AssertProcessed(prepared, caster: caster, mana: 412, points: 50, log: log);
    }

    // A cost of 20 starts above 0 points. One turn leaves 30. Two targets ask for one extra 20.
    [Fact]
    public void TwoTargetsWithAnUnchangedCostAskForOneCurrentCostAndTheTokenChargesIt()
    {
        // Gate asks for 20. The processed token charges 20.
        using PreparedCast prepared = PreparedCast.Channel(baseManaCost: 20, doubleAir: false, pointsAtStart: 0);
        prepared.ExecuteReadyEvent();
        prepared.OpenWithTargets(count: 2);
        UnitSpellCaster caster = prepared.Caster ?? throw new InvalidOperationException("The caster did not open.");
        string reason = "";
        bool allowed = caster.CanCast(ref reason);
        string log = prepared.Describe(caster, allowed: allowed, reason: reason);
        Assert.Equal(2, caster.GetSelectionCount());
        Assert.Equal(40, caster.GetRequiredMana());
        Assert.Equal(20, prepared.Hero.CastingMana(prepared.Spell));
        Assert.Equal(20, prepared.Hero.CastingProgress);
        Assert.Equal(20, GateAmount(prepared, caster: caster));
        Assert.Equal(30, prepared.Hero.GetCastingPoints());
        Assert.Equal(480, prepared.Human.MagicControl.Mana);
        Assert.True(allowed, userMessage: log);
        Assert.Equal(string.Empty, reason);
        AssertProcessed(prepared, caster: caster, mana: 460, points: 10, log: log);
    }

    // Channeling stored 44. Mastery after that raises the live cost to 88. The ready turn has 6 points.
    [Fact]
    public void DoublingGainedAfterReadyCastsOnTheReadyTurnAndTheTokenChargesNothing()
    {
        // Gate asks for 0. The processed token charges 0.
        using PreparedCast prepared = PreparedCast.Channel(baseManaCost: 44, doubleAir: false, pointsAtStart: 0);
        prepared.ExecuteReadyEvent();
        Assert.Equal(44, prepared.Hero.CastingProgress);
        Assert.Equal(6, prepared.Hero.GetCastingPoints());
        Assert.Equal(456, prepared.Human.MagicControl.Mana);
        prepared.SetAirDoubled(doubled: true);
        prepared.OpenWithTargets(count: 1);
        UnitSpellCaster caster = prepared.Caster ?? throw new InvalidOperationException("The caster did not open.");
        string reason = "";
        bool allowed = caster.CanCast(ref reason);
        string log = prepared.Describe(caster, allowed: allowed, reason: reason);
        Assert.Equal(88, prepared.Hero.CastingMana(prepared.Spell));
        Assert.Equal(88, caster.GetRequiredMana());
        Assert.Equal(0, GateAmount(prepared, caster: caster));
        Assert.True(allowed, userMessage: log);
        Assert.Equal(string.Empty, reason);
        AssertProcessed(prepared, caster: caster, mana: 456, points: 6, log: log);
    }

    // Channeling stored the doubled 88. Mastery then drops the live cost to 44. One target asks for nothing more.
    [Fact]
    public void DoublingLostAfterReadyWithOneTargetChargesNothing()
    {
        // Gate asks for 0. The processed token charges 0.
        using PreparedCast prepared = PreparedCast.Channel(baseManaCost: 44, doubleAir: true);
        prepared.ExecuteReadyEvent();
        prepared.SetAirDoubled(doubled: false);
        prepared.OpenWithTargets(count: 1);
        UnitSpellCaster caster = prepared.Caster ?? throw new InvalidOperationException("The caster did not open.");
        string reason = "";
        bool allowed = caster.CanCast(ref reason);
        string log = prepared.Describe(caster, allowed: allowed, reason: reason);
        Assert.Equal(44, prepared.Hero.CastingMana(prepared.Spell));
        Assert.Equal(88, prepared.Hero.CastingProgress);
        Assert.Equal(44, caster.GetRequiredMana());
        Assert.Equal(0, GateAmount(prepared, caster: caster));
        Assert.Equal(12, prepared.Hero.GetCastingPoints());
        Assert.Equal(412, prepared.Human.MagicControl.Mana);
        Assert.True(allowed, userMessage: log);
        Assert.Equal(string.Empty, reason);
        AssertProcessed(prepared, caster: caster, mana: 412, points: 12, log: log);
    }

    // Two targets at the fallen cost ask for one current cost, 44. That is above the 12 points left.
    [Fact]
    public void DoublingLostAfterReadyWithTwoTargetsRefusesAtTwelvePoints()
    {
        // Gate asks for 44 and refuses. No token is queued, so the processed charge is 0.
        using PreparedCast prepared = PreparedCast.Channel(baseManaCost: 44, doubleAir: true);
        prepared.ExecuteReadyEvent();
        prepared.SetAirDoubled(doubled: false);
        prepared.OpenWithTargets(count: 2);
        UnitSpellCaster caster = prepared.Caster ?? throw new InvalidOperationException("The caster did not open.");
        string reason = "";
        bool allowed = caster.CanCast(ref reason);
        string log = prepared.Describe(caster, allowed: allowed, reason: reason);
        Assert.Equal(2, caster.GetSelectionCount());
        Assert.Equal(44, prepared.Hero.CastingMana(prepared.Spell));
        Assert.Equal(88, caster.GetRequiredMana());
        Assert.Equal(44, GateAmount(prepared, caster: caster));
        Assert.Equal(12, prepared.Hero.GetCastingPoints());
        Assert.False(allowed, userMessage: log);
        Assert.Equal(EngineFixture.Engine.TranslateResourceString(GameText.NotEnoughChannelingPointsText), reason);
        Assert.False(caster.Cast(), userMessage: log);
        Assert.Equal(0, prepared.QueuedTokenCount());
        Assert.Equal(412, prepared.Human.MagicControl.Mana);
        Assert.Equal(12, prepared.Hero.GetCastingPoints());
        Assert.Equal(SpellId.WindWalking, prepared.Hero.CastingSpellId);
        Assert.False(prepared.Targets[0].GetAbilityEnabled(AbilityId.WindWalking));
        Assert.False(prepared.Targets[1].GetAbilityEnabled(AbilityId.WindWalking));
    }

    // The next turn restores 50 points. The gate asks for the same 44, and the token takes exactly that.
    [Fact]
    public void DoublingLostAfterReadyWithTwoTargetsPassesAtFiftyAndTheTokenChargesTheCurrentCost()
    {
        // Gate asks for 44. The processed token charges 44.
        using PreparedCast prepared = PreparedCast.Channel(baseManaCost: 44, doubleAir: true);
        prepared.ExecuteReadyEvent();
        prepared.SetAirDoubled(doubled: false);
        prepared.Hero.NewTurn(PlayerId.Player1);
        prepared.OpenWithTargets(count: 2);
        UnitSpellCaster caster = prepared.Caster ?? throw new InvalidOperationException("The caster did not open.");
        string reason = "";
        bool allowed = caster.CanCast(ref reason);
        string log = prepared.Describe(caster, allowed: allowed, reason: reason);
        Assert.Equal(50, prepared.Hero.GetCastingPoints());
        Assert.Equal(2, caster.GetSelectionCount());
        Assert.Equal(44, prepared.Hero.CastingMana(prepared.Spell));
        Assert.Equal(88, caster.GetRequiredMana());
        Assert.Equal(44, GateAmount(prepared, caster: caster));
        Assert.Equal(412, prepared.Human.MagicControl.Mana);
        Assert.True(allowed, userMessage: log);
        Assert.Equal(string.Empty, reason);
        AssertProcessed(prepared, caster: caster, mana: 368, points: 6, log: log);
    }

    [Fact]
    public void ReadyWindWalkingStaysCastableThroughCombatAndInstantChecks()
    {
        using PreparedCast prepared = PreparedCast.Channel(baseManaCost: 88, doubleAir: false);
        string instantReason = "";
        Assert.True(prepared.Hero.CanCastSpellInstantly(SpellId.WindWalking, mana: prepared.Hero.CastingMana(prepared.Spell), reason: ref instantReason), userMessage: instantReason);
        Assert.Equal(string.Empty, instantReason);
        string combatReason = "";
        Assert.True(prepared.Hero.CanCastCombatSpell(SpellId.WindWalking, reason: ref combatReason), userMessage: combatReason);
        Assert.Equal(string.Empty, combatReason);
        Assert.Equal(12, prepared.Hero.GetCastingPoints());
        Assert.Equal(88, prepared.Hero.CastingMana(prepared.Spell));
    }

    [Fact]
    public void DialogRequiredManaAgreesWithCanCastWhenThePreparedCostIsCredited()
        => AssertDialogAgrees(baseManaCost: 88, doubleAir: false, castAllowed: true, manaAfter: 412, pointsAfter: 12);

    [Fact]
    public void DialogRequiredManaAgreesWithCanCastWhenAirIsDoubled()
        => AssertDialogAgrees(baseManaCost: 44, doubleAir: true, castAllowed: true, manaAfter: 412, pointsAfter: 12);

    [Fact]
    public void DialogRequiredManaAgreesWithCanCastOnTheTurnAfterTheDoubledSpellIsReady()
        => AssertDialogAgrees(baseManaCost: 44, doubleAir: true, castAllowed: true, manaAfter: 412, pointsAfter: 50, nextTurn: true);

    // Two targets after mastery falls ask for 44 points. Twelve points refuse the cast. The label stays the full cost.
    [Fact]
    public void DialogRequiredManaStaysRedWhenTwoTargetsLoseDoublingAndTwelvePointsRemain()
        => AssertDialogAgrees(baseManaCost: 44, doubleAir: true, castAllowed: false, manaAfter: 412, pointsAfter: 12, targetCount: 2, loseAirDoubling: true);

    // The spell book cost line appends CastingTurns. The owner's ready Wind Walking reads instant.
    [Fact]
    public void ReadyDoubledWindWalkingEntryReadsInstant()
    {
        using PreparedCast prepared = PreparedCast.Channel(baseManaCost: 44, doubleAir: true);
        Assert.Equal(12, prepared.Hero.GetCastingPoints());
        Assert.Equal(88, prepared.Hero.CastingProgress);
        Assert.Equal(88, prepared.Hero.CastingMana(prepared.Spell));
        Assert.True(prepared.Hero.CastingReady());
        Assert.EndsWith(InstantText(), SpellEntryCost(prepared));
    }

    // Mastery after the start raises the live cost above the stored progress. The entry still reads instant.
    [Fact]
    public void DoublingGainedReadyEntryReadsInstant()
    {
        using PreparedCast prepared = PreparedCast.Channel(baseManaCost: 44, doubleAir: false, pointsAtStart: 0);
        prepared.SetAirDoubled(doubled: true);
        Assert.Equal(6, prepared.Hero.GetCastingPoints());
        Assert.Equal(44, prepared.Hero.CastingProgress);
        Assert.Equal(88, prepared.Hero.CastingMana(prepared.Spell));
        Assert.True(prepared.Hero.CastingReady());
        Assert.EndsWith(InstantText(), SpellEntryCost(prepared));
    }

    // A ready prepared spell is cast on this turn, for the owner's cost and for a cost that rose after the start.
    [Fact]
    public void CastingTurnsReturnsZeroWhileThePreparedSpellIsReady()
    {
        using PreparedCast ready = PreparedCast.Channel(baseManaCost: 44, doubleAir: true);
        Assert.Equal(12, ready.Hero.GetCastingPoints());
        Assert.Equal(88, ready.Hero.CastingMana(ready.Spell));
        Assert.True(ready.Hero.CastingReady());
        Assert.Equal(0, ready.Hero.CastingTurns(ready.Spell));

        using PreparedCast gained = PreparedCast.Channel(baseManaCost: 44, doubleAir: false, pointsAtStart: 0);
        gained.SetAirDoubled(doubled: true);
        Assert.Equal(6, gained.Hero.GetCastingPoints());
        Assert.Equal(44, gained.Hero.CastingProgress);
        Assert.Equal(88, gained.Hero.CastingMana(gained.Spell));
        Assert.True(gained.Hero.CastingReady());
        Assert.Equal(0, gained.Hero.CastingTurns(gained.Spell));
    }

    // Cost 88 against a maximum of 50. At the start, 0 points are stored, so two turns remain.
    // One turn stores 50 and one turn remains. The spell is not ready in either state.
    [Fact]
    public void CastingTurnsKeepsTheFormulaWhilePreparationIsNotReady()
    {
        using PreparedCast started = PreparedCast.Channel(baseManaCost: 88, doubleAir: false, pointsAtStart: 0, untilReady: false);
        Assert.False(started.Hero.CastingReady());
        Assert.Equal(0, started.Hero.GetCastingPoints());
        Assert.Equal(0, started.Hero.CastingManaValue);
        Assert.Equal(88, started.Hero.CastingProgress);
        Assert.Equal(2, started.Hero.CastingTurns(started.Spell));
        started.Hero.NewTurn(PlayerId.Player1);
        Assert.False(started.Hero.CastingReady());
        Assert.Equal(50, started.Hero.CastingManaValue);
        Assert.Equal(1, started.Hero.CastingTurns(started.Spell));
    }

    // ShowSpellEntry writes the cost line for mode 0. The hero is the book field the entry reads.
    private static string SpellEntryCost(PreparedCast prepared)
    {
        Action<string> previousMessage = LegacyApplication.MessageHandler;
        LegacyApplication.MessageHandler = static _ => { };
        string previousImagePath = ImageLibraries.BaseImageLibraryPath;
        ImageLibraries.BaseImageLibraryPath = EngineFixture.Root + Path.DirectorySeparatorChar;
        using UIContext ui = new(EngineFixture.Engine);
        try
        {
            LayoutSession session = new();
            _ = ui.Load(session, module: new UIGraphics());
            _ = ui.Load(session, module: new UIFonts());
            _ = ui.Load(session, module: new General(ui));
            _ = ui.Load(session, module: new MagicWindow(ui));
            SpellBook spellBook = ui.Load(session, module: new SpellBook(ui));
            FieldInfo heroField = MemberNames.Field(typeof(SpellBook), name: "_hero")
                ?? throw new InvalidOperationException("SpellBook._hero has no field.");
            heroField.SetValue(spellBook, value: prepared.Hero);
            spellBook.Mode = 0;
            spellBook.ShowSpellEntry(
                prepared.Spell,
                panel: spellBook.Spell1Panel,
                button: spellBook.Spell1Button,
                name: spellBook.Spell1SpellLabel,
                spellClass: spellBook.Spell1ClassLabel,
                cost: spellBook.Spell1CostLabel,
                memo: spellBook.Spell1Memo,
                icon: spellBook.Spell1Icon);
            return spellBook.Spell1CostLabel.Text;
        }
        finally
        {
            ui.SpellBook?.Dispose();
            ui.MagicWindow?.Dispose();
            ui.General?.Dispose();
            ImageLibraries.BaseImageLibraryPath = previousImagePath;
            LegacyApplication.MessageHandler = previousMessage;
        }
    }

    private static string InstantText() => EngineFixture.Engine.TranslateResourceString("Instant");

    private static int GateAmount(PreparedCast prepared, UnitSpellCaster caster)
    {
        Spell costSpell = prepared.Pack.SpellControl[caster.CasterSpellId] ?? throw new InvalidOperationException("The caster spell is not registered.");
        return caster.GetRequiredMana() - prepared.Hero.CastingMana(costSpell);
    }

    private static void AssertProcessed(PreparedCast prepared, UnitSpellCaster caster, int mana, int points, string log)
    {
        Assert.True(caster.Cast(), userMessage: log);
        Assert.Equal(ExecuteResult.Done, prepared.ProcessQueuedCast());
        Assert.Equal(mana, prepared.Human.MagicControl.Mana);
        Assert.Equal(points, prepared.Hero.GetCastingPoints());
        Assert.Null(prepared.Hero.CastingSpellId);
        Assert.NotEmpty(prepared.Targets);
        foreach (Troop target in prepared.Targets)
        {
            Assert.True(target.GetAbilityEnabled(AbilityId.WindWalking), userMessage: log);
            UnitEnchantment enchantment = target.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.WindWalking).Enchantment
                ?? throw new InvalidOperationException("Wind Walking has no enchantment.");
            Assert.Equal(8, enchantment.Upkeep);
            Assert.Equal(PlayerIdExtensions.ToOriginal(PlayerId.Player1), enchantment.Source);
        }
    }

    private static void AssertDialogAgrees(
        int baseManaCost,
        bool doubleAir,
        bool castAllowed,
        int manaAfter,
        int pointsAfter,
        bool nextTurn = false,
        int targetCount = 1,
        bool loseAirDoubling = false)
    {
        Action<string> previousMessage = LegacyApplication.MessageHandler;
        LegacyApplication.MessageHandler = static _ => { };
        string previousImagePath = ImageLibraries.BaseImageLibraryPath;
        ImageLibraries.BaseImageLibraryPath = EngineFixture.Root + Path.DirectorySeparatorChar;
        using PreparedCast prepared = PreparedCast.Channel(baseManaCost, doubleAir: doubleAir);
        if (loseAirDoubling)
        {
            prepared.SetAirDoubled(doubled: false);
        }

        if (nextTurn)
        {
            prepared.Hero.NewTurn(PlayerId.Player1);
        }

        using UIContext ui = new(EngineFixture.Engine);
        CastUnitSpellDialog? dialog = null;
        try
        {
            LayoutSession session = new();
            _ = ui.Load(session, module: new UIGraphics());
            _ = ui.Load(session, module: new UIFonts());
            _ = ui.Load(session, module: new General(ui));
            _ = ui.Add(new MapEvents(ui));
            dialog = ui.Load(session, module: new CastUnitSpellDialog(ui));
            prepared.SetInput(new LocalPlayerInput(() => ui));
            ArmyHexSprite party = prepared.AddTargetParty();
            if (targetCount == 2)
            {
                prepared.AddCompanion(party);
            }

            prepared.PlaceParty(party);
            prepared.Spell.TargetPartySelected(prepared.Hero, party: party);
            UnitSpellCaster caster = dialog.Caster ?? throw new InvalidOperationException("The dialog has no caster.");
            ClickFirstUnit(dialog.Unit1CheckBox);
            if (targetCount == 2)
            {
                ClickFirstUnit(dialog.Unit2CheckBox);
            }

            string reason = "";
            bool allowed = caster.CanCast(ref reason);
            int required = caster.GetRequiredMana();
            string text = dialog.SelectionInfoLabel.Text;
            Color color = dialog.SelectionInfoLabel.TextColor;
            string described = prepared.Describe(caster, allowed: allowed, reason: reason);
            string? shown = null;
            prepared.Map.ShowingMessage += (_, args) => shown = args.Info.Text;
            dialog.CastButClick();
            string log = string.Join(
                separator: "\n",
                values:
                [
                    described,
                    "labelText=" + text,
                    "labelColor=" + color.R.ToString(CultureInfo.InvariantCulture) + "," + color.G.ToString(CultureInfo.InvariantCulture) + "," + color.B.ToString(CultureInfo.InvariantCulture),
                    "windowVisible=" + dialog.Window.Visible.ToString(),
                    "shownMessage=" + shown,
                    "queuedTokens=" + prepared.QueuedTokenCount().ToString(CultureInfo.InvariantCulture),
                ]);
            Assert.Equal("Required Mana: " + required.ToString(CultureInfo.InvariantCulture), text);
            if (castAllowed)
            {
                Assert.True(allowed, userMessage: log);
                Assert.Equal(string.Empty, reason);
                Assert.Equal(Color.Black, color);
                Assert.False(dialog.Window.Visible);
                Assert.Null(shown);
                Assert.Equal(ExecuteResult.Done, prepared.ProcessQueuedCast());
                Assert.Equal(manaAfter, prepared.Human.MagicControl.Mana);
                Assert.Equal(pointsAfter, prepared.Hero.GetCastingPoints());
                Assert.Null(prepared.Hero.CastingSpellId);
                foreach (Troop target in prepared.Targets)
                {
                    Assert.True(target.GetAbilityEnabled(AbilityId.WindWalking), userMessage: log);
                    UnitEnchantment enchantment = target.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.WindWalking).Enchantment
                        ?? throw new InvalidOperationException("Wind Walking has no enchantment.");
                    Assert.Equal(8, enchantment.Upkeep);
                    Assert.Equal(PlayerIdExtensions.ToOriginal(PlayerId.Player1), enchantment.Source);
                }
            }
            else
            {
                Assert.False(allowed, userMessage: log);
                Assert.Equal(EngineFixture.Engine.TranslateResourceString(GameText.NotEnoughChannelingPointsText), reason);
                Assert.Equal(new Color(149, 0, 0), color);
                Assert.True(dialog.Window.Visible);
                Assert.Equal(reason, shown);
                Assert.Equal(0, prepared.QueuedTokenCount());
                Assert.Equal(manaAfter, prepared.Human.MagicControl.Mana);
                Assert.Equal(pointsAfter, prepared.Hero.GetCastingPoints());
                Assert.Equal(SpellId.WindWalking, prepared.Hero.CastingSpellId);
                foreach (Troop target in prepared.Targets)
                {
                    Assert.False(target.GetAbilityEnabled(AbilityId.WindWalking));
                }
            }
        }
        finally
        {
            if (dialog is not null && dialog.Caster is not null)
            {
                dialog.ClearCaster();
            }

            ImageLibraries.BaseImageLibraryPath = previousImagePath;
            LegacyApplication.MessageHandler = previousMessage;
        }
    }

    private static void ClickFirstUnit(CheckBox box)
    {
        if (!box.Valid || box.WinHeight <= 0)
        {
            InterfaceImageLibrary library = new(owner: null);
            for (int imageIndex = 0; imageIndex < 27; imageIndex++)
            {
                Picture16 image = new(library);
                image.SetWidth(8);
                image.SetHeight(8);
                library.SetImage(imageIndex, image: image);
            }

            box.ImageLibraryIcon = library;
            box.Validate();
            box.SetSize();
        }

        Assert.True(box.Valid);
        Assert.True(box.Visible);
        Assert.True(box.WinHeight > 0);
        Assert.NotNull(box.Window);
        // The hit test uses the checkbox window, which is the unit panel, and the inside edge is inclusive on the low side.
        int x = box.Window.AbsoluteLeft + box.WinLeft;
        int y = box.Window.AbsoluteTop + box.WinTop;
        box.CheckMouseDown(MouseButton.Left, shift: ShiftStates.None, x, y);
    }
}
