#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
using System.Reflection;
using System.Text;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Game.Draw;

using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Xunit.Abstractions;

namespace Aow.Game.Tests;

// Brief 9.6-3: the event log view virtuals against the two cascades they replaced. OldView copies
// TheMapExecuteEventLog (aowMapEvents.pas:198) and OldExecuteAI the logbook loop of
// TProcessEventlogAIPA (AI.pas:1626) from main 0ecacee, with each screen call replaced by the name
// of its view key, Done(Event) by "Acknowledge" and each AI call by the name of its class. The
// expectation table records what that cascade showed for every event log class in every state it
// consulted.
[Collection("Engine")]
[EngineState]
public sealed class EventLogViewTests(ITestOutputHelper output)
{
    private const sbyte Seated = 1;
    private const sbyte OtherPlayer = 2;
    private const int PrisonerId = 77;

    private static Type[] EventLogTypes() => [.. EngineClass.All
        .Where(c => typeof(EventLog).IsAssignableFrom(c.Type))
        .Select(c => c.Type).OrderBy(t => t.Name, comparer: StringComparer.Ordinal)];

    // The arms of the old cascade in their order.
    private static readonly Type[] s_oldArms =
    [
        typeof(CombatEventLog), typeof(ArmyEventLog), typeof(CityRebellionEventLog), typeof(DiplomaticActionEventLog),
        typeof(NegotiateRequestEventLog), typeof(GameOverEventLog), typeof(NewTurnEventLog), typeof(CombatTypeRequestEventLog),
        typeof(ShowBookEventLog), typeof(PlayerMagicEventLog), typeof(HeroUpgradeEventLog), typeof(HeroJoinEventLog),
        typeof(ArmyInfoEventLog), typeof(PrisonersJoinEventLog), typeof(EnterWizardsTowerEventLog), typeof(EnterArenaEventLog),
        typeof(MessageEventLog), typeof(TutorialMessageEventLog), typeof(FlagMessageEventLog), typeof(HelpMessageEventLog),
        typeof(SaveGameEventLog), typeof(SendEmailGameEventLog), typeof(SmtpEventLog), typeof(PasswordEventLog),
        typeof(ItemExplorationSiteEventLog), typeof(CityProductionEventLog), typeof(ProductionPlaceEventLog), typeof(UserEventLog),
    ];

    // aowMapEvents.pas:198 TheMapExecuteEventLog, past the transient windows.
    private static string OldView(EventLog eventValue)
    {
        if (eventValue is CombatEventLog)
        {
            return "Combat";
        }

        if (eventValue is ArmyEventLog)
        {
            return "ArmyEvent";
        }

        if (eventValue is CityRebellionEventLog)
        {
            return "CityRebellion";
        }

        if (eventValue is DiplomaticActionEventLog)
        {
            return "DiplomaticAction";
        }

        if (eventValue is NegotiateRequestEventLog negotiateRequestEventLog)
        {
            if (negotiateRequestEventLog.Object == NegotiateObject.City)
            {
                return "CityNegotiation";
            }

            if (negotiateRequestEventLog.Object == NegotiateObject.Army)
            {
                ArmyHexSprite armyHexSprite = (ArmyHexSprite)EngineFixture.Engine.StrategicMap.MapContainer.GetField(negotiateRequestEventLog.Hex.X, negotiateRequestEventLog.Hex.Y, negotiateRequestEventLog.Hex.MapLevel).FindOwnedChild(131607);
                if (armyHexSprite is not null)
                {
                    int joinSelection = armyHexSprite.Army.GetJoinSelection(negotiateRequestEventLog.Player);
                    return armyHexSprite.Army.Hero(joinSelection, types: RosterTables.AllHeroTypes) is null ? "PartyJoin" : "HeroNegotiation";
                }
            }
            return "None";
        }
        if (eventValue is GameOverEventLog)
        {
            return EngineFixture.Engine.StrategicMap.SeatedPlayer == eventValue.Player ? "GameOver" : "ReceivedMessage";
        }

        if (eventValue is NewTurnEventLog)
        {
            return "NewTurn";
        }

        if (eventValue is CombatTypeRequestEventLog)
        {
            return "CombatType";
        }

        if (eventValue is ShowBookEventLog)
        {
            return "InformationBook";
        }

        if (eventValue is PlayerMagicEventLog playerMagicEventLog)
        {
            return playerMagicEventLog.Mode switch
            {
                PlayerMagicEventLog.EventMode.SpellResearched => "SpellResearched",
                PlayerMagicEventLog.EventMode.OutOfMana => "OutOfMana",
                PlayerMagicEventLog.EventMode.StartResearch => "StartResearch",
                _ => "None",
            };
        }
        if (eventValue is HeroUpgradeEventLog)
        {
            return "HeroUpgrade";
        }

        if (eventValue is HeroJoinEventLog)
        {
            return "HeroJoin";
        }

        if (eventValue is ArmyInfoEventLog armyInfoEventLog)
        {
            return armyInfoEventLog.ArmyView.Hero(armyInfoEventLog.Selection, types: RosterTables.AllHeroTypes) is null ? "ArmyInfo" : "HeroInfo";
        }
        if (eventValue is PrisonersJoinEventLog prisonersJoinEventLog)
        {
            Troop troopObject = EngineFixture.Engine.StrategicMap.UnitControl.FindUnit(prisonersJoinEventLog.FirstUnitId);
            return troopObject is Hero ? "PrisonerHero" : "PrisonersJoin";
        }
        return eventValue is EnterWizardsTowerEventLog
            ? "WizardsTower"
            : eventValue is EnterArenaEventLog
            ? "Arena"
            : eventValue is MessageEventLog
            ? "Message"
            : eventValue is TutorialMessageEventLog
            ? "Tutorial"
            : eventValue is FlagMessageEventLog
            ? "FlagMessage"
            : eventValue is HelpMessageEventLog
            ? "Help"
            : eventValue is SaveGameEventLog
            ? "SaveGame"
            : eventValue is SendEmailGameEventLog
            ? "SendEmailGame"
            : eventValue is SmtpEventLog
            ? "SMTP"
            : eventValue is PasswordEventLog
            ? "Password"
            : eventValue is ItemExplorationSiteEventLog
            ? "ItemsFound"
            : eventValue is CityProductionEventLog
            ? "CityProduction"
            : eventValue is ProductionPlaceEventLog ? "ProductionPlace" : eventValue is UserEventLog ? "Acknowledge" : "None";
    }

    // AI.pas:1626 TProcessEventlogAIPA.Process, the call for one log.
    private static string OldExecuteAI(EventLog log)
    {
        return log is HeroEmergeEventLog
            ? nameof(HeroEmergeEventLog)
            : log is DiplomaticActionEventLog ? nameof(DiplomaticActionEventLog) : "None";
    }

    // What the old cascade showed, class by class, in every state it consulted (the states of
    // States below). Recorded from OldView before the cascade went.
    private static readonly Dictionary<string, string> s_expected = new(StringComparer.Ordinal)
    {
        ["ArmyEventLog"] = "-=ArmyEvent",
        ["ArmyInfoEventLog"] = "selection=unit=ArmyInfo selection=hero=HeroInfo selection=none=ArmyInfo",
        ["CityProductionEventLog"] = "-=CityProduction",
        ["CityRebellionEventLog"] = "-=CityRebellion",
        ["CombatEventLog"] = "-=Combat",
        ["CombatTypeRequestEventLog"] = "-=CombatType",
        ["DiplomaticActionEventLog"] = "-=DiplomaticAction",
        ["EndTurnEventLog"] = "-=None",
        ["EnterArenaEventLog"] = "-=Arena",
        ["EnterCaveEventLog"] = "-=Message",
        ["EnterWizardsTowerEventLog"] = "-=WizardsTower",
        ["EventLog"] = "-=None",
        ["FlagMessageEventLog"] = "-=FlagMessage",
        ["GameOverEventLog"] = "seated=GameOver other=ReceivedMessage",
        ["GlobalEnchantmentEventLog"] = "-=None",
        ["HelpMessageEventLog"] = "-=Help",
        ["HeroEmergeEventLog"] = "-=None",
        ["HeroJoinEventLog"] = "-=HeroJoin",
        ["HeroUpgradeEventLog"] = "-=HeroUpgrade",
        ["ItemExplorationSiteEventLog"] = "-=ItemsFound",
        ["JoinEventLog"] = "-=None",
        ["LocationTextEventLog"] = "-=None",
        ["MessageEventLog"] = "-=Message",
        ["NegotiateRequestEventLog"] = "noHero=None noCity=CityNegotiation noArmy,army=none=None noArmy,army=staying=PartyJoin noArmy,army=hero=HeroNegotiation",
        ["NewDayEventLog"] = "-=None",
        ["NewTurnEventLog"] = "-=NewTurn",
        ["PasswordEventLog"] = "-=Password",
        ["PlayerConnectionEventLog"] = "-=Message",
        ["PlayerMagicEventLog"] = "SpellResearched=SpellResearched OutOfMana=OutOfMana StartResearch=StartResearch 3=None",
        ["PrisonersJoinEventLog"] = "prisoner=absent=PrisonersJoin prisoner=unit=PrisonersJoin prisoner=hero=PrisonerHero",
        ["ProductionEventLog"] = "-=None",
        ["ProductionPlaceEventLog"] = "-=ProductionPlace",
        ["RazeStructureEventLog"] = "-=Message",
        ["RestartGameEventLog"] = "-=Message",
        ["SmtpEventLog"] = "-=SMTP",
        ["SaveGameEventLog"] = "-=SaveGame",
        ["SendEmailGameEventLog"] = "-=SendEmailGame",
        ["ShowBookEventLog"] = "-=InformationBook",
        ["SpellCastEventLog"] = "-=None",
        ["TextEventLog"] = "-=None",
        ["TutorialMessageEventLog"] = "-=Tutorial",
        ["UserEventLog"] = "-=Acknowledge",
    };

    // A hero whose wish to join the seated player the test sets.
    private sealed class JoiningHero : Hero
    {
        private readonly bool _joins;

        internal JoiningHero(bool joins) : base(null)
        {
            _joins = joins;
            HeroResource = new HeroResource(null) { Holder = EngineFixture.Engine, HeroType = HeroType.Hero };
        }

        public override bool CanJoin(PlayerId? player) => _joins;
        public override bool OfferToJoin(PlayerId? player) => _joins;
        public override bool GetTransporter() => false;
    }

    // Records the player each AI answer comes for.
    private sealed class RecordingAction() : DiplomaticAction(null!)
    {
        internal List<sbyte> Players { get; } = [];

        public override void ExecuteAI(PlayerId? player) => Players.Add((sbyte)PlayerIdExtensions.ToOriginal(player));
    }

    // Counts the unit lookups. An empty dictionary returns a miss without hashing, so the table holds one seed.
    private sealed class CountingInt32Comparer : IEqualityComparer<int>
    {
        internal int Finds { get; private set; }

        public bool Equals(int left, int right) => left == right;

        public int GetHashCode(int value)
        {
            Finds++;
            return value;
        }
    }

    // One consulted state. The name lists the state, "-" for a class that consults none.
    private sealed record State(string Name, Action<EventLog, Scene> Apply)
    {
        public override string ToString() => Name;
    }

    private static IEnumerable<State> States(Type type)
    {
        if (typeof(NegotiateRequestEventLog).IsAssignableFrom(type))
        {
            yield return new State("noHero", (e, s) => s.Negotiate(e, what: NegotiateObject.Hero, joins: null));
            yield return new State("noCity", (e, s) => s.Negotiate(e, what: NegotiateObject.City, joins: null));
            yield return new State("noArmy,army=none", (e, s) => s.Negotiate(e, what: NegotiateObject.Army, joins: null));
            yield return new State("noArmy,army=staying", (e, s) => s.Negotiate(e, what: NegotiateObject.Army, joins: false));
            yield return new State("noArmy,army=hero", (e, s) => s.Negotiate(e, what: NegotiateObject.Army, joins: true));
        }
        else if (typeof(GameOverEventLog).IsAssignableFrom(type))
        {
            yield return new State("seated", (e, _) => e.Player = PlayerId.Player1);
            yield return new State("other", (e, _) => e.Player = PlayerId.Player2);
        }
        else if (typeof(PlayerMagicEventLog).IsAssignableFrom(type))
        {
            foreach (PlayerMagicEventLog.EventMode mode in new[] { PlayerMagicEventLog.EventMode.SpellResearched, PlayerMagicEventLog.EventMode.OutOfMana, PlayerMagicEventLog.EventMode.StartResearch, (PlayerMagicEventLog.EventMode)3 })
            {
                yield return new State(mode.ToString(), (e, _) => ((PlayerMagicEventLog)e).Mode = mode);
            }
        }
        else if (typeof(ArmyInfoEventLog).IsAssignableFrom(type))
        {
            // The army view holds a unit and a hero, the selection picks either or neither.
            yield return new State("selection=unit", (e, s) => s.SelectArmyView(e, selection: 1));
            yield return new State("selection=hero", (e, s) => s.SelectArmyView(e, selection: 2));
            yield return new State("selection=none", (e, s) => s.SelectArmyView(e, selection: 0));
        }
        else if (typeof(PrisonersJoinEventLog).IsAssignableFrom(type))
        {
            yield return new State("prisoner=absent", (e, s) => s.Prisoner(e, troop: null));
            yield return new State("prisoner=unit", (e, s) => s.Prisoner(e, troop: new Unit(null) { Holder = EngineFixture.Engine }));
            yield return new State("prisoner=hero", (e, s) => s.Prisoner(e, troop: new Hero(null) { Holder = EngineFixture.Engine }));
        }
        else
        {
            yield return new State("-", (_, _) => { });
        }
    }

    private sealed class Scene : IDisposable
    {
        private readonly IDisposable _previousMapScope = EngineFixture.UseMap(StrategicMap.Current);
        private readonly List<EngineObject> _created = [];
        private readonly StrategicMap _map;
        private readonly MapField _field;

        internal CountingInt32Comparer UnitFinds { get; } = new();

        private readonly Dictionary<int, Troop> _units;

        internal Scene()
        {
            _map = new StrategicMap(null, holder: EngineFixture.Engine)
            {
                SeatedPlayer = PlayerId.Player1,
                UnitControl = new UnitControl(null) { Holder = EngineFixture.Engine }
            };
            _units = [with(UnitFinds)];
            _units.Add(key: -1, value: new Unit(null) { Holder = EngineFixture.Engine });
            _map.UnitControl.UnitTable = _units;
            MapContainer container = new(null) { Holder = EngineFixture.Engine };
            MapLevel level = new(container);
            level.CreateMapFieldList(1, 1);
            _map.MapContainer = container;
            _field = container.GetField(0, 0, 0);
            EngineFixture.SetMap(_map);
        }

        internal EventLog Create(Type type)
        {
            EventLog log = (EventLog)EngineClass.Of(type).CreateInstance(null, holder: EngineFixture.Engine);
            Assert.IsType(type, @object: log);
            _created.Add(log);
            return log;
        }

        // The negotiation at the field, with no army there (Joins null) or an army of one hero.
        internal void Negotiate(EventLog log, NegotiateObject what, bool? joins)
        {
            NegotiateRequestEventLog request = (NegotiateRequestEventLog)log;
            request.Object = what;
            request.Player = PlayerId.Player1;
            request.Hex = new MapCoordinate(0, 0, 0);
            while (_field.FindOwnedChild(ArmyHexSprite.ClassId) is HexSprite standing)
            {
                _ = _field.RemoveHexSprite(standing);
            }
            if (joins is bool joinsLocal)
            {
                ArmyHexSprite army = new(_field);
                _ = army.Army.AddChild(new JoiningHero(joinsLocal));
                Assert.Same(army, _field.FindOwnedChild(ArmyHexSprite.ClassId));
            }
        }

        internal void SelectArmyView(EventLog log, byte selection)
        {
            ArmyInfoEventLog info = (ArmyInfoEventLog)log;
            if (info.ArmyView.Units.Count == 0)
            {
                _ = info.ArmyView.AddChild(new Unit(null) { Holder = EngineFixture.Engine });
                _ = info.ArmyView.AddChild(new JoiningHero(false));
            }
            info.Selection = selection;
        }

        internal void Prisoner(EventLog log, Troop? troop)
        {
            _ = _units.Remove(PrisonerId);
            if (troop is not null)
            {
                _units.Add(key: PrisonerId, value: troop);
            }

            ((PrisonersJoinEventLog)log).FirstUnitId = PrisonerId;
        }

        public void Dispose()
        {
            _previousMapScope.Dispose();
            foreach (EngineObject log in _created)
            {
                _ = Record.Exception(log.Dispose);
            }
        }
    }

    [Fact]
    public void EveryEventLogClassIsCovered()
    {
        Type[] types = EventLogTypes();
        Assert.Equal(42, types.Length);
        Assert.Contains(typeof(EventLog), collection: types);
        Assert.Equal(types.Select(t => t.Name).Order(StringComparer.Ordinal), s_expected.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void ViewMatchesTheOldCascade()
    {
        List<string> mismatches = [];
        StringBuilder table = new();
        using Scene scene = new();
        foreach (Type type in EventLogTypes())
        {
            EventLog log = scene.Create(type);
            List<string> row = [];
            foreach (State state in States(type))
            {
                state.Apply(log, scene);
                string old = OldView(log);
                EventView view = log.View();
                if (view.Name != old)
                {
                    mismatches.Add($"{type.Name} {state}: {view.Name}, old cascade {old}");
                }

                if (view != EventView.None)
                {
                    Assert.True(MapEvents.EventRenderers.TryGet(view, out _), userMessage: $"{type.Name} {state}: no renderer for {view}");
                }

                row.Add($"{state}={view.Name}");
            }
            string line = string.Join(" ", values: row);
            if (line != s_expected[type.Name])
            {
                mismatches.Add($"{type.Name}: {line}, recorded {s_expected[type.Name]}");
            }

            _ = table.AppendLine($"{type.Name}: {line}");
        }
        output.WriteLine(table.ToString());
        Assert.Empty(mismatches);
    }

    // No arm of the old cascade tests a base before one of its subclasses, so its first match is the
    // nearest ancestor with an arm. Each class resolves View to an override on that ancestor, or to
    // TEventLog where no ancestor has an arm.
    [Fact]
    public void ViewResolvesToTheNearestOldArm()
    {
        for (int i = 0; i < s_oldArms.Length; i++)
        {
            for (int j = i + 1; j < s_oldArms.Length; j++)
            {
                Assert.False(s_oldArms[i].IsAssignableFrom(s_oldArms[j]), userMessage: $"{s_oldArms[i].Name} precedes its subclass {s_oldArms[j].Name}");
            }
        }

        StringBuilder resolved = new();
        foreach (Type type in EventLogTypes())
        {
            Type declaring = type.GetMethod(nameof(EventLog.View))!.DeclaringType!;
            Type? arm = null;
            for (Type? t = type; t != null && arm == null; t = t.BaseType)
            {
                if (s_oldArms.Contains(t))
                {
                    arm = t;
                }
            }

            Assert.Equal(arm ?? typeof(EventLog), declaring);
            _ = resolved.AppendLine($"{type.Name}: View {declaring.Name}, old arm {arm?.Name ?? "none"}, ExecuteAI {type.GetMethod(nameof(EventLog.ExecuteAI), types: [typeof(PlayerId?)])!.DeclaringType!.Name}");
        }
        output.WriteLine(resolved.ToString());
    }

    [Fact]
    public void ExecuteAIReachesTheTwoOverridesOnly()
    {
        using Scene scene = new();
        List<string> mismatches = [];
        foreach (Type type in EventLogTypes())
        {
            Type declaring = type.GetMethod(nameof(EventLog.ExecuteAI), types: [typeof(PlayerId?)])!.DeclaringType!;
            EventLog log = scene.Create(type);
            string old = OldExecuteAI(log);
            string actual = declaring == typeof(EventLog) ? "None" : declaring.Name;
            if (actual != old)
            {
                mismatches.Add($"{type.Name}: {actual}, old cascade {old}");
            }
        }
        Assert.Empty(mismatches);

        DiplomaticActionEventLog diplomatic = (DiplomaticActionEventLog)scene.Create(typeof(DiplomaticActionEventLog));
        RecordingAction action = new();
        diplomatic.Action = action;
        diplomatic.ExecuteAI(PlayerId.Player3);
        Assert.Equal(new[] { (sbyte)3 }, action.Players);

        // The hero emerge AI looks up its hero first. No unit holds the id, so it stops there.
        HeroEmergeEventLog emerge = (HeroEmergeEventLog)scene.Create(typeof(HeroEmergeEventLog));
        emerge.UnitId = 4321;
        int finds = scene.UnitFinds.Finds;
        emerge.ExecuteAI(PlayerId.Player3);
        Assert.Equal(finds + 1, scene.UnitFinds.Finds);

        // Every other class leaves the unit table alone.
        foreach (Type? type in EventLogTypes().Where(t => t != typeof(HeroEmergeEventLog) && t != typeof(DiplomaticActionEventLog)))
        {
            finds = scene.UnitFinds.Finds;
            scene.Create(type).ExecuteAI(PlayerId.Player3);
            Assert.Equal(finds, scene.UnitFinds.Finds);
        }
    }

    // Acknowledge reports the event done at once. None calls no renderer. The port reports it done too
    // (deviations.md section 166), the original leaves it undone.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheScreenAcknowledgesUserEventsAndSkipsNone(bool emulate)
    {
        using EmulatedOriginalBugs emulation = new(emulate);
        using Scene scene = new();
        using UIContext ui = new(EngineFixture.Engine);
        using Component owner = new();
        ui.Add(new General(ui)).Manager = new WindowManager(owner);
        MapEvents screen = new(ui);
        List<EventLog> withoutRenderer = [];
        List<EventLog> done = [];
        EventLog user = scene.Create(typeof(UserEventLog));
        screen.TheMapExecuteEventLog(user, mode: true, done: done.Add);
        Assert.Equal(new[] { user }, done);
        foreach (Type type in EventLogTypes())
        {
            EventLog log = scene.Create(type);
            if (log.View() != EventView.None)
            {
                continue;
            }

            withoutRenderer.Add(log);
            screen.TheMapExecuteEventLog(log, mode: true, done: done.Add);
        }

        Assert.NotEmpty(withoutRenderer);
        Assert.Equal(emulate ? [user] : [user, .. withoutRenderer], done);
    }

    [Fact]
    public void TheScreenRegistersEveryOriginalView()
    {
        Assert.Equal(35, MapEvents.EventRenderers.All.Count);
        Assert.False(MapEvents.EventRenderers.TryGet(EventView.None, out _));
        EventView[] keys = [.. typeof(EventView).GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(property => property.PropertyType == typeof(EventView))
            .Select(property => (EventView)property.GetValue(null)!)];
        Assert.Equal(36, keys.Length);
        Assert.Equal(keys.Length, keys.Select(k => k.Name).Distinct().Count());
        foreach (EventView? key in keys.Where(k => k != EventView.None))
        {
            Assert.True(MapEvents.EventRenderers.TryGet(key, out _), userMessage: $"no renderer for {key}");
        }

        InvalidOperationException duplicate = Assert.Throws<InvalidOperationException>(() =>
            MapEvents.EventRenderers.Add(EventView.Message, static (_, _, _, _) => { }));
        Assert.Contains("map event view", duplicate.Message);
    }
}
