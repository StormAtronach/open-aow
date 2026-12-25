using System.Reflection;
using System.Text;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using Aow.Platform;

namespace Aow.Game.Tests;

/// <summary>Issue 680: nothing that happens to an event window leaves the event queue locked.</summary>
public sealed partial class EventWindowBattle670Tests
{
    [InstalledCreateFact]
    public Task ABattleThatEndsWithNobodySeatedKeepsTheTurnWindow() => RunAlone(PlayEmptySeat);

    [InstalledCreateFact]
    public Task AWindowThatFailsLetsTheQueueGoOn() => RunAlone(PlayFailures);

    [InstalledCreateFact]
    public Task APlayerWhoFallsSeesTheDefeatFirst() => RunAlone(PlayFall);

    [InstalledCreateFact]
    public Task ALogThatTakesAnOpenWindowReportsTheFirstOne() => RunAlone(PlaySecondLogs);

    [InstalledCreateFact]
    public Task TheEmulationKeepsTheLocksOfTheOriginal() => RunAlone(PlayLockEmulation);

    // Two battles in a row in hot seat and by e-mail. The second one ends before anyone sits down.
    private static void PlayEmptySeat(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        map.RequestCombatType = true;
        ui.Engine.Registry.SetCombatResolveMode(GameSettings.CombatResolveMode.AlwaysTacticalBattle);
        List<string> messages = [];
        LegacyApplication.MessageHandler = messages.Add;
        List<string> failures = [];
        foreach (PlayerConnectionType connection in new[] { PlayerConnectionType.Local, PlayerConnectionType.Email })
        {
            foreach ((bool hasEvents, bool endsAtOnce) in new[] { (false, false), (true, false), (false, true), (true, true) })
            {
                map.ConnectionType = connection;
                string label = $"{connection}, events={hasEvents}, ends at once={endsAtOnce}";
                List<string> reported = [];
                messages.Clear();
                FightAsHuman(isFirst: true);
                if (hasEvents)
                {
                    QueueDamage(map, text: "First", reported: reported);
                    QueueMessage(map, text: "Second", reported: reported);
                }

                EndBattle(form, report: report);
                Check(label, isRight: OpenWindows(ui) is [TurnWindow] && map.SeatedPlayer is null, text: "the turn window opens after the first battle");
                FightAsHuman(isFirst: false);
                if (endsAtOnce)
                {
                    // A battle that ends before its first round asks for no player.
                    map.Combat!.CombatData.Round = 0;
                }

                EndBattle(form, report: report);
                Check(label, isRight: OpenWindows(ui) is [TurnWindow], text: "the turn window is open after the second battle");
                Check(label, isRight: map.SeatedPlayer is null, text: "nobody is seated");
                Check(label, isRight: messages.Count == 0, text: $"no error [{string.Join(" | ", values: messages)}]");
                ui.NewTurnDialog.NewTDlgKeyPress(32);
                Run(form, count: 5);
                Check(label, isRight: map.SeatedPlayer == human, text: "the key seats the player");
                Check(label, isRight: !OpenWindows(ui).Contains(TurnWindow), text: "the turn window opens once");
                CloseAll(form);
                Check(label, isRight: reported.SequenceEqual(hasEvents ? ["First", "Second"] : []), text: $"every event once [{string.Join(", ", values: reported)}]");
                Check(label, isRight: map.AILockCount == 0 && !map.HasPendingEventLogs, text: "the queue is free");
                Free(form, human: human);
            }
        }

        _ = report.AppendLine(string.Join(Environment.NewLine, values: failures));
        Assert.Empty(failures);

        void FightAsHuman(bool isFirst)
        {
            (ArmyHexSprite own, ArmyHexSprite enemy) = PlaceEnemies(map, viewer: human);
            Attack(map, attacker: own, target: enemy);
            WaitForBattle(form, report: report);
            _ = report.AppendLine($"first={isFirst}");
        }

        void Check(string label, bool isRight, string text)
        {
            if (!isRight)
            {
                failures.Add($"FAILED {label}: {text}. locks={map.AILockCount} seated={map.SeatedPlayer} open=[{string.Join(", ", values: OpenWindows(ui))}]");
            }
        }
    }

    private static void PlayFailures(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        PlayerId other = Computer(map);
        Hero hero = map.UnitControl.Units.OfType<Hero>().First(unit => unit.Player == human && unit.ArmyOwner is not null);
        List<string> failures = [];

        // The window never opens, in a log of each of the two ways it can happen.
        AssertGoesOn("no window", make: () => new FailingLog(map), window: null);
        AssertGoesOn("no renderer", make: () => new WindowlessLog(map), window: null);

        // The handler fails after the dialog took the log. The next log of the same dialog opens.
        AssertGoesOn("half a window", make: NewHalfProposal, window: null);
        Check("half a window, its message", isRight: report.ToString().Split("during OnExecuteEventLog").Length == 3);
        AssertGoesOn("the same dialog", make: NewProposal, window: RelationsWindow);

        // A handler that is not the map control lets its exception out.
        map.ExecutingEventLog += ThrowOnce;
        AssertGoesOn("an exception that leaves", make: () => new MessageEventLog(null, holder: map), window: null);

        // The callback of the entry fails.
        AssertGoesOn("callback", make: () => new MessageEventLog(null, holder: map), window: MessageWindow, callbackFails: true);

        // Each of them waits for a battle too, and so does an entry that is not due after it.
        AssertGoesOn("no window after a battle", make: () => new FailingLog(map), window: null, isInBattle: true);
        AssertGoesOn("callback of an entry that is not due", make: NewPassedUpgrade, window: null, isInBattle: true, callbackFails: true);

        // The window of the entry reports done twice.
        ExecuteDoneEvent? done = null;
        MessageEventLog twice = new(null, holder: map);
        _ = twice.Message.Add("twice");
        map.ExecutingEventLog += Keep;
        List<string> reported = [];
        _ = twice.AddRef();
        Queue(map, log: twice, text: "Twice", reported: reported);
        Run(form, count: 5);
        map.ExecutingEventLog -= Keep;
        ui.MessageDialog.OKBtnClick();
        done!(twice);
        done(twice);
        Run(form, count: 5);
        Note(ui, label: "done three times", report: report);
        Check("done three times", isRight: map.AILockCount == 0 && reported.SequenceEqual(["Twice"]));
        Free(form, human: human);

        // A second log in the queue does not open before the first one is closed.
        QueueMessage(map, text: "Open", reported: reported);
        QueueDamage(map, text: "Waits", reported: reported);
        Run(form, count: 5);
        done(twice);
        Run(form, count: 5);
        Check("an old window reports again", isRight: OpenWindows(ui) is [MessageWindow] && map.AILockCount == 1);
        CloseAll(form);
        Check("the queue after it", isRight: map.AILockCount == 0 && reported.SequenceEqual(["Twice", "Open", "Waits"]));
        Free(form, human: human);
        _ = twice.Release();

        // An immediate log that asks something gets its answer once when its window fails.
        List<string> answers = [];
        FailingLog question = new(map);
        map.TriggerExecuteEventLog(question, immediate: true, done: _ => answers.Add("answer"));
        _ = question.Release();
        Run(form, count: 5);
        Check("an immediate log that fails", isRight: answers.SequenceEqual(["answer"]) && map.AILockCount == 0);
        _ = report.AppendLine(string.Join(Environment.NewLine, values: failures));
        Assert.Empty(failures);

        void Keep(object? sender, ExecuteEventLogEventArgs arguments) => done = arguments.Info.Done;

        void ThrowOnce(object? sender, ExecuteEventLogEventArgs arguments)
        {
            map.ExecutingEventLog -= ThrowOnce;
            throw new InvalidOperationException("the handler fails");
        }

        EventLog NewHalfProposal()
        {
            DiplomaticActionEventLog log = new(null, holder: map);
            log.SetDiplomaticAction(new DiplomaticAction(null) { Holder = map, Source = other, Target = human, Day = map.Day, Proposal = new SendMessage { Message = null! } });
            return log;
        }

        EventLog NewProposal()
            => new DiplomaticAction(null) { Holder = map, Source = other, Target = human, Day = map.Day, Proposal = new OfferPeace() }.CreateEventLog();

        EventLog NewPassedUpgrade()
        {
            hero.UpgradePending = false;
            return new HeroUpgradeEventLog(null, holder: map) { Player = human, UnitId = hero.UnitId, OldLevel = 1, NewLevel = 2, UpgradeDay = map.Day };
        }

        // The entry that fails is reported once, the one behind it opens, and the exit question works.
        void AssertGoesOn(string label, Func<EventLog> make, string? window, bool isInBattle = false, bool callbackFails = false)
        {
            List<string> closed = [];
            if (isInBattle)
            {
                StartBattle(form, report: report);
            }

            EventLog log = make();
            Attempt(() => map.TriggerExecuteEventLog(log, immediate: false, done: _ =>
            {
                closed.Add("Fails");
                if (callbackFails)
                {
                    throw new InvalidOperationException("the callback fails");
                }
            }));
            _ = log.Release();
            Attempt(() => QueueMessage(map, text: "Next", reported: closed));
            if (isInBattle)
            {
                Attempt(() => EndBattle(form, report: report));
            }

            Attempt(() => Run(form, count: 10));
            if (window is not null)
            {
                Check($"{label}, its window", isRight: OpenWindows(ui).SequenceEqual([window]));
                Attempt(() => CloseOpenWindows(ui));
                Attempt(() => Run(form, count: 5));
            }

            Note(ui, label: label, report: report);
            Check($"{label}, the next window", isRight: OpenWindows(ui) is [MessageWindow]);
            CloseAll(form);
            Check($"{label}, the end [{string.Join(", ", values: closed)}]", isRight: closed.SequenceEqual(["Fails", "Next"]) && map.AILockCount == 0 && !map.HasPendingEventLogs);
            Free(form, human: human);
        }

        void Attempt(Action action)
        {
            try
            {
                action();
            }
            catch (InvalidOperationException error)
            {
                _ = report.AppendLine($"thrown: {error.Message}");
            }
        }

        void Check(string label, bool isRight)
        {
            if (!isRight)
            {
                failures.Add($"FAILED {label}. locks={map.AILockCount} open=[{string.Join(", ", values: OpenWindows(ui))}]");
            }
        }
    }

    private static void PlayFall(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        Player player = map.Players.GetPlayers(human);
        PropertyInfo status = typeof(Player).GetProperty(nameof(Player.GameOverStatus))!;
        List<string> reported = [];

        // A player who watches the game after the own defeat still gets what arrives now.
        status.SetValue(player, value: GameOverStatus.Lost);
        QueueMessage(map, text: "Watching", reported: reported);
        Run(form, count: 5);
        StartBattle(form, report: report);
        EndBattle(form, report: report);
        Assert.Equal([MessageWindow], OpenWindows(ui));
        ui.MessageDialog.OKBtnClick();
        Run(form, count: 5);
        Assert.Equal(["Watching"], reported);
        AssertIdle(ui);
        status.SetValue(player, value: GameOverStatus.None);

        // A player who falls in the battle.
        QueueDamage(map, text: "Damage", reported: reported);
        QueueMessage(map, text: "Message", reported: reported);
        Run(form, count: 5);
        StartBattle(form, report: report);
        QueueMessage(map, text: "In the battle", reported: reported);
        map.CombatMapDestroyed += FallOnce;
        EndBattle(form, report: report);
        _ = report.AppendLine($"pyre={ui.PyreScreen.DeadPanel.Visible} reported=[{string.Join(", ", values: reported)}] status={player.Status}");
        Assert.True(ui.PyreScreen.DeadPanel.Visible);
        Assert.Empty(OpenWindows(ui));
        Assert.Equal(["Watching", "Damage", "Message", "In the battle"], reported);
        ui.PyreScreen.FinishScreen();
        Run(form, count: 5);
        Assert.Equal(1, map.AILockCount);

        void FallOnce(object? sender, EventArgs arguments)
        {
            map.CombatMapDestroyed -= FallOnce;
            map.PlayerControl.GameOver(human, status: GameOverStatus.Lost);
        }
    }

    // For each window: an entry of the queue is open, and an immediate log takes the window.
    private static void PlaySecondLogs(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        PlayerId other = Computer(map);
        Hero hero = map.UnitControl.Units.OfType<Hero>().First(unit => unit.Player == human && unit.ArmyOwner is not null);
        Army army = map.Players.GetPlayers(human).Armies.GetArmy(0);
        (_, ArmyHexSprite wanderers) = PlaceArmies(map, human, computer: PlayerId.Independent);
        PlayerStructureList structures = map.Players.GetPlayers(human).Structures;
        City city = Enumerable.Range(0, count: structures.Count).Select(structures.GetStructure).OfType<City>().First();

        // The log of a fast battle.
        ui.Engine.Registry.SetCombatResolveMode(GameSettings.CombatResolveMode.AlwaysFastBattle);
        CombatLogbook? logbook = null;
        map.ExecutingEventLog += KeepLogbook;
        (ArmyHexSprite defender, ArmyHexSprite attacker) = PlaceEnemies(map);
        Attack(map, attacker: defender, target: attacker);
        for (int i = 0; i < 100 && logbook is null; i++)
        {
            Run(form, count: 1);
        }

        map.ExecutingEventLog -= KeepLogbook;
        CloseAll(form);
        Free(form, human: human);
        Assert.NotNull(logbook);

        List<string> failures = [];
        Try("NewTurn", make: () => new NewTurnEventLog(null, holder: map) { TurnPlayer = human, Mode = NewTurnEventLogMode.Dialog, DialogStyle = NewTurnEventLogDialogStyles.Closeable, Text = "turn" });
        Try("Message", make: NewMessage);
        Try("ArmyEvent", make: () => NewDamage(map, army: army, text: "damage"));
        Try("ArmyInfo", make: () => NewInformation(selection: 0));
        Try("HeroInfo", make: () => NewInformation(selection: 255));
        Try("CityRebellion", make: () => new CityRebellionEventLog(null, holder: map) { CityName = "city" });
        Try("Combat", make: () =>
        {
            CombatEventLog log = new(null, holder: map);
            log.SetCombatLogbook(logbook);
            return log;
        });
        Try("DiplomaticAction", make: () => new DiplomaticAction(null) { Holder = map, Source = other, Target = human, Day = map.Day, Proposal = new OfferPeace() }.CreateEventLog());
        Try("ReceivedMessage", make: () => NewDefeat(map, player: other));
        Try("CityNegotiation", make: () => new NegotiateRequestEventLog(null, holder: map) { Player = human, Object = NegotiateObject.City, Hex = new MapCoordinate(city.HexX, city.HexY, city.HexLevel) });
        Try("PrisonersJoin", make: () =>
        {
            PrisonersJoinEventLog log = new(null, holder: map) { Player = human };
            log.SetupJoinArmy(wanderers.Army, player: human, joinMode: default);
            return log;
        });
        Try("PrisonerHero", make: () =>
        {
            PrisonersJoinEventLog log = new(null, holder: map) { Player = human, FirstUnitId = hero.UnitId };
            log.UnitIds.Add(hero.UnitId);
            return log;
        });
        Try("HeroUpgrade", make: () =>
        {
            hero.UpgradePending = true;
            return new HeroUpgradeEventLog(null, holder: map) { Player = human, UnitId = hero.UnitId, OldLevel = hero.GetLevel() - 1, NewLevel = hero.GetLevel(), UpgradeDay = map.Day };
        });
        Try("StartResearch", make: () => new PlayerMagicEventLog(null, holder: map) { Mode = PlayerMagicEventLog.EventMode.StartResearch });
        Try("SpellResearched", make: () => new PlayerMagicEventLog(null, holder: map) { Mode = PlayerMagicEventLog.EventMode.SpellResearched });
        Try("OutOfMana", make: () => new PlayerMagicEventLog(null, holder: map) { Mode = PlayerMagicEventLog.EventMode.OutOfMana });
        Try("InformationBook", make: () => new ShowBookEventLog(null, holder: map));
        Try("CombatType", make: () => new CombatTypeRequestEventLog(null, holder: map) { AttackerPlayer = (sbyte)PlayerIdExtensions.ToOriginal(human), DefenderPlayer = 0, Location = new MapCoordinate(10, 10, 0) });
        Try("ItemsFound", make: () => new ItemExplorationSiteEventLog(null, holder: map) { Title = "items", Location = new MapCoordinate(10, 10, 0) });
        Try("WizardsTower", make: () => new EnterWizardsTowerEventLog(null, holder: map) { Tower = new WizardsTower(null) { Holder = map } });
        Try("Arena", make: () =>
        {
            Arena arena = new(null) { Holder = map };
            arena.SetOwnerWithoutNotify(map.MapContainer.GetField(10, 10, 0));
            EnterArenaEventLog log = new(null, holder: map) { Arena = arena, Trainable = 1 };
            log.UnitIds.Add(hero.UnitId);
            return log;
        });
        Try("Password", make: () => new PasswordEventLog(null, holder: map));
        Try("SaveGame", make: () => new SaveGameEventLog(null, holder: map) { DefaultName = "name", Title = "title" });
        Try("SendEmailGame", make: () => new SendEmailGameEventLog(null, holder: map) { SendPlayer = human });
        Try("Smtp", make: () => new SmtpEventLog(null, holder: map));
        Try("Tutorial", make: () => new TutorialMessageEventLog(null, holder: map));
        Try("FlagMessage", make: () => new FlagMessageEventLog(null, holder: map));
        Try("Help", make: () => new HelpMessageEventLog(null, holder: map));
        _ = report.AppendLine(string.Join(Environment.NewLine, values: failures));
        Assert.Empty(failures);

        void KeepLogbook(object? sender, ExecuteEventLogEventArgs arguments)
        {
            if (arguments.Info.Log is CombatEventLog combat)
            {
                logbook = combat.Logbook;
            }
        }

        EventLog NewMessage()
        {
            MessageEventLog log = new(null, holder: map);
            _ = log.Message.Add("message");
            return log;
        }

        EventLog NewInformation(int selection)
        {
            ArmyInfoEventLog log = new(null, holder: map) { Player = human, Selection = selection };
            log.ArmyView.Setup(hero.ArmyOwner!, selection: 255);
            return log;
        }

        void Try(string kind, Func<EventLog> make)
        {
            List<string> reported = [];
            string state = "";
            try
            {
                Queue(map, log: make(), text: "first", reported: reported);
                Run(form, count: 5);
                state += $"opened=[{string.Join(", ", values: OpenWindows(ui))}]";
                EventLog second = make();
                map.TriggerExecuteEventLog(second, immediate: true, done: _ => reported.Add("second"));
                _ = second.Release();
                Run(form, count: 5);
                state += $" after the second=[{string.Join(", ", values: reported)}] open=[{string.Join(", ", values: OpenWindows(ui))}]";
                CloseAll(form);
            }
            catch (Exception error)
            {
                state += $" {error.GetType().Name}: {error.Message}";
            }

            bool isRight = reported.SequenceEqual(["first", "second"]) && map.AILockCount == 0 && !map.HasPendingEventLogs;
            _ = report.AppendLine($"{(isRight ? "ok" : "LOST")} {kind}: {state} reported=[{string.Join(", ", values: reported)}] locks={map.AILockCount} queued={map.HasPendingEventLogs}");
            if (!isRight)
            {
                failures.Add($"FAILED {kind}");
            }

            Free(form, human: human);
        }
    }

    // The emulation leaves the entry behind a failed window and behind a replaced one.
    private static void PlayLockEmulation(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        Environment.SetEnvironmentVariable(GateSwitches.EmulateOriginalBugsVariable, value: "1");
        GateSwitches.Enter(nameof(EventWindowBattle670Tests), arguments: []);
        List<string> reported = [];
        Queue(map, log: new FailingLog(map), text: "Fails", reported: reported);
        Run(form, count: 5);
        Assert.Empty(reported);
        Assert.Equal(1, map.AILockCount);
        Assert.True(map.HasPendingEventLogs);
        Free(form, human: human);
        Assert.Equal(["Fails"], reported);

        QueueMessage(map, text: "Replaced", reported: reported);
        Run(form, count: 5);
        MessageEventLog second = new(null, holder: map);
        _ = second.Message.Add("second");
        map.TriggerExecuteEventLog(second, immediate: true, done: null);
        _ = second.Release();
        CloseAll(form);
        Assert.Equal(["Fails"], reported);
        Assert.Equal(1, map.AILockCount);
        _ = report.AppendLine("the emulation keeps both locks");
    }

    private static void CloseOpenWindows(UIContext ui)
    {
        foreach (WindowControl window in ui.General.Manager.Children.OfType<WindowControl>().Where(static window => window.Visible && window.Modal).ToList())
        {
            window.Visible = false;
        }
    }

    // Closes window after window as a player does.
    private static void CloseAll(MainForm form)
    {
        for (int i = 0; i < 15 && OpenWindows(form.UI).Count != 0; i++)
        {
            CloseOpenWindows(form.UI);
            Run(form, count: 5);
        }
    }

    // Takes the queue out of a lock, so one case that fails does not hide the next one.
    private static void Free(MainForm form, PlayerId human)
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        CloseAll(form);
        map.ClearExecuteEventLogBuffer();
        for (int i = 0; i < 10 && map.AILockCount != 0; i++)
        {
            PropertyInfo locks = typeof(StrategicMap).GetProperty(nameof(StrategicMap.AILockCount))!;
            locks.SetValue(map, value: 0);
            Run(form, count: 3);
        }

        if (map.SeatedPlayer != human)
        {
            map.SetSeatedPlayer(human);
        }

        // A dialog that kept the log of a lost entry forgets it.
        foreach (UIModule dialog in (UIModule[])[form.UI.ArmyEventDialog, form.UI.RelationWindow, form.UI.HeroInfoDialog, form.UI.ArenaDialog, form.UI.FastBattleWindow])
        {
            foreach (FieldInfo field in dialog.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic).Where(static field => typeof(EventLog).IsAssignableFrom(field.FieldType)))
            {
                field.SetValue(dialog, value: null);
            }
        }
    }

    private sealed class FailingLog(StrategicMap map) : MessageEventLog(null, holder: map)
    {
        public override EventView View() => throw new InvalidOperationException("The window of this log does not open.");
    }

    private sealed class WindowlessLog(StrategicMap map) : MessageEventLog(null, holder: map)
    {
        public override EventView View() => EventView.None;
    }
}
