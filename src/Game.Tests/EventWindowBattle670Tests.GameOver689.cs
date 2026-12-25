using System.Reflection;
using System.Text;
using Aow.Formats;
using Aow.Game.Audio;
using Aow.Game.Events;
using Aow.Game.Host;
using Aow.Game.Net;
using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.UI.Windows;
using Aow.Game.World.Map;
using Aow.Platform;
using Microsoft.Extensions.Logging;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 689. A screen at the end of a game that fails ends as the continue button ends it. The queue drops
/// every log it clears, and a failure there does not stop the end of a turn.
/// </summary>
public sealed partial class EventWindowBattle670Tests
{
    private const string FirstCallback = "first callback";
    private const string SecondCallback = "second callback";

    [InstalledCreateFact]
    public Task AFailingScreenLeavesAsTheContinueButtonDoes() => RunAlone(PlayWaysOut);

    [InstalledCreateFact]
    public Task AFailingScreenOfACampaignKeepsTheCampaignAndItsWins() => RunAlone(PlayCampaign);

    [InstalledCreateFact]
    public Task AnEndThatFailsReturnsToTheTitle() => RunAlone(PlayFailingEnd);

    [InstalledCreateFact]
    public Task ASecondReportOfTheDefeatDoesNothing() => RunAlone(PlaySecondReport);

    [InstalledCreateFact]
    public Task ATurnEndsWhenAWaitingCallbackFails() => RunAlone(PlayFailingCallbackAtTheEndOfATurn);

    [InstalledCreateFact]
    public Task AFailingShowDropsTheOverlayOfTheWindowThatItClosed() => RunAlone(PlayClosedWindow);

    [InstalledCreateFact]
    public Task AFailingDefeatScreenGivesTheScreenSizeBack() => RunAlone(PlayScreenSize);

    [InstalledCreateFact]
    public Task AFailingDefeatScreenEndsThatPlayersTurnInHotSeat() => RunAlone(PlayHotSeatDefeat);

    [InstalledCreateFact]
    public Task ASecondShowGameOverReleasesTheFirstReference() => RunAlone(PlaySecondShow);

    [InstalledCreateFact]
    public Task AClearOfTheEventQueueRunsEveryCallbackAndReleasesEveryLog() => RunAlone(PlayClear);

    [InstalledCreateFact]
    public Task AFailingFastBattleReturnsTheOverlayAndTheReference() => RunAlone(PlayFastBattle);

    [InstalledCreateFact]
    public Task EmulationKeepsAFailingDefeatScreen() => RunAlone(PlayDefeatEmulation);

    [InstalledCreateFact]
    public Task EmulationKeepsAnUnguardedEventQueueClear() => RunAlone(PlayClearEmulation);

    [InstalledCreateFact]
    public Task EmulationKeepsTheFirstGameOverReference() => RunAlone(PlaySecondShowEmulation);

    private enum WayOut
    {
        Title,
        NextPerson,
        SendTurn,
        CampaignMap,
    }

    // Each kind of game, with the defeat or victory screen that fails and with the results screen that fails.
    private static void PlayWaysOut(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        string file = ui.Engine.StrategicMap.FileName;
        List<string> failures = [];
        (string Name, WayOut Expected, Func<StrategicMap, PlayerId, PlayerId?> Prepare, GameOverStatus Status)[] games =
        [
            ("one person, lost", WayOut.Title, OnePerson, GameOverStatus.Lost),
            ("one person, won", WayOut.Title, OnePerson, GameOverStatus.Won),
            ("hot seat", WayOut.NextPerson, static (map, _) => SeatSecondHuman(map), GameOverStatus.Lost),
            ("last person of a hot seat", WayOut.Title, LastPerson, GameOverStatus.Lost),
            ("e-mail", WayOut.SendTurn, Email, GameOverStatus.Lost),
            ("simultaneous", WayOut.Title, static (map, _) => Simultaneous(map), GameOverStatus.Lost),
            ("simultaneous with a turn time", WayOut.Title, SimultaneousTimed, GameOverStatus.Lost),
            ("network, one turn after the other", WayOut.Title, Network, GameOverStatus.Lost),
            ("network, simultaneous", WayOut.Title, NetworkSimultaneous, GameOverStatus.Lost),
        ];
        foreach ((string name, WayOut expected, Func<StrategicMap, PlayerId, PlayerId?> prepare, GameOverStatus status) in games)
        {
            foreach (bool isResults in new[] { false, true })
            {
                StrategicMap map = Restart(form, file: file);
                PlayerId human = map.SeatedPlayer!.Value;
                PlayerId? second = prepare(map, human);
                Run(form, count: 3);
                int before = MessageCount(report);
                int disconnectsBefore = DisconnectCount(report);

                // The port has no code that leaves a network session, and says so when the player falls. That is
                // before the first screen, and it is the same without a failure.
                int disconnects = map.ConnectionType == PlayerConnectionType.Network ? 1 : 0;
                string label = $"{name}, {(isResults ? "results" : "first screen")}";
                EndGame(form, status: status, isResults: isResults);
                Note(failures, label: label, isRight: DisconnectCount(report) - disconnectsBefore == disconnects, text: $"disconnects={DisconnectCount(report) - disconnectsBefore}");
                CheckWay(form, report: report, failures: failures, label: label, expected: expected, extraMessages: MessageCount(report) - before - disconnects - (isResults ? 0 : 1), fallen: human, second: second);
            }
        }

        Finish(report, failures: failures);

        static PlayerId? OnePerson(StrategicMap map, PlayerId human)
        {
            map.RequestCombatType = false;
            return null;
        }

        static PlayerId? LastPerson(StrategicMap map, PlayerId human)
        {
            Player other = map.Players.GetPlayers(SeatSecondHuman(map));
            other.Status = PlayerStatus.Terminated;
            map.Players.Update();
            return null;
        }

        static PlayerId? Email(StrategicMap map, PlayerId human)
        {
            map.ConnectionType = PlayerConnectionType.Email;
            map.SetupPlayerControl(PlayMode.Turn, connection: PlayerConnectionType.Email);
            return SeatSecondHuman(map);
        }

        static PlayerId? Simultaneous(StrategicMap map)
        {
            map.SetupPlayerControl(PlayMode.Simultaneous, connection: PlayerConnectionType.Local);
            return null;
        }

        // The minute is over when the player falls. A game without a seat then throws in each frame.
        static PlayerId? SimultaneousTimed(StrategicMap map, PlayerId human)
        {
            _ = Simultaneous(map);
            map.TurnTime = 1;
            map.ResetTurnTimer();
            map.EnableTurnTimer();
            return null;
        }

        static PlayerId? Network(StrategicMap map, PlayerId human)
        {
            _ = OnePerson(map, human);
            map.ConnectionType = PlayerConnectionType.Network;
            return null;
        }

        static PlayerId? NetworkSimultaneous(StrategicMap map, PlayerId human)
        {
            _ = Simultaneous(map);
            map.ConnectionType = PlayerConnectionType.Network;
            return null;
        }
    }

    // The player falls or wins. The first screen fails, or it opens, the player clicks and the results screen fails.
    private static void EndGame(MainForm form, GameOverStatus status, bool isResults)
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        PropertyInfo part = isResults ? typeof(ResultsWindow).GetProperty(nameof(ResultsWindow.Players))! : typeof(UIGraphics).GetProperty(nameof(UIGraphics.PyreFrames))!;
        object owner = isResults ? ui.ResultsWindow : ui.Graphics;
        object? kept = part.GetValue(owner);
        if (!isResults)
        {
            part.SetValue(owner, value: null);
        }

        DuringPlay(map, () => map.PlayerControl.GameOver(human, status: status));
        Run(form, count: 1);
        if (isResults)
        {
            Run(form, count: 4);
            Assert.True(ui.PyreScreen.DeadPanel.Visible);
            part.SetValue(owner, value: null);
            Assert.NotNull(Record.Exception(ui.PyreScreen.FinishScreen));
        }

        // The minute of a game with a turn time is over.
        if (map.TurnTimerEnabled && ReferenceEquals(map, ui.Engine.StrategicMapOrNull))
        {
            map.ZeroTurnTimer();
        }

        Run(form, count: 8);
        part.SetValue(owner, value: kept);
    }

    private static void CheckWay(MainForm form, StringBuilder report, List<string> failures, string label, WayOut expected, int extraMessages, PlayerId? fallen, PlayerId? second)
    {
        UIContext ui = form.UI;
        StrategicMap? map = ui.Engine.StrategicMapOrNull;
        Window title = ui.TitleWindow.MainWindow;
        bool isTitle = map is null && ui.TitleScene.Window.Visible && !title.Visible && ui.Engine.Campaign is null && OverlayIsClear(ui);
        bool isMap = map is not null && !title.Visible && !ui.TitleScene.Window.Visible && fallen is not null && map.Players.GetPlayers(fallen).Status == PlayerStatus.Terminated && map.GameStatus != StrategicMapGameStatus.Terminated && map.CurrentPlayer == second;
        bool isRight = expected switch
        {
            WayOut.Title => isTitle,
            WayOut.NextPerson => isMap && OpenWindows(ui) is [TurnWindow] && OverlayIsClear(ui) && map!.AILockCount == 1,
            WayOut.SendTurn => isMap && OpenWindows(ui) is [nameof(SendEmailGameDialog)] && map!.AILockCount == 1,
            WayOut.CampaignMap => map is null && title.Visible && ui.WorldMap.WorldPanel.Visible && ui.Engine.Campaign is not null && ui.General.Manager.OverlayPriority == 249,
            _ => false,
        };
        isRight = isRight && !ui.PyreScreen.DeadPanel.Visible && !ui.ResultsWindow.ResultsPanel.Visible && ui.PyreScreen.GameOverEvent is null && MusicIsBack(ui);

        // The frames after it are quiet.
        int before = MessageCount(report);
        Exception? error = Record.Exception(() => Run(form, count: 10));
        int later = MessageCount(report) - before;
        string text = $"expected={expected} extra={extraMessages} later={later} thrown={error?.GetType().Name} game={(map is null ? "closed" : map.GameStatus)} current={map?.CurrentPlayer} seated={map?.SeatedPlayer} locks={map?.AILockCount} open=[{string.Join(", ", values: OpenWindows(ui))}] titleScene={ui.TitleScene.Window.Visible} titleWindow={title.Visible} world={ui.WorldMap.WorldPanel.Visible} results={ui.ResultsWindow.ResultsPanel.Visible} overlay={OverlayText(ui)} campaign={ui.Engine.Campaign is not null} held={ui.PyreScreen.GameOverEvent is not null} music={AudioHost.SoundSystem?.MusicVolume}/{ui.SoundDialog.MusicVolumeSlider.Position}";
        _ = report.AppendLine($"{label}: {text}");
        Note(failures, label: label, isRight: isRight && extraMessages == 0 && later == 0 && error is null, text: text);
    }

    // Loads the save again. From the title it is the load that a player does there.
    private static StrategicMap Restart(MainForm form, string file)
    {
        UIContext ui = form.UI;
        foreach (WindowControl window in ui.General.Manager.Children.OfType<WindowControl>().Where(static window => window.Visible && window.Modal).ToList())
        {
            window.Visible = false;
        }

        ui.FileDialogWindow.LoadSelectedGame(file);
        HeadlessHooks.SuppressAI = true;
        Run(form, count: 5);
        ui.NewTurnDialog.Window.Visible = false;
        Run(form, count: 5);
        StrategicMap map = ui.Engine.StrategicMap;
        _ = Assert.NotNull(map.SeatedPlayer);
        Assert.Equal(0, actual: map.AILockCount);
        return map;
    }

    private static bool MusicIsBack(UIContext ui)
        => AudioHost.SoundSystem is { } sound && sound.MusicVolume == ui.SoundDialog.MusicVolumeSlider.Position;

    private static int DisconnectCount(StringBuilder report)
        => report.ToString().Split("message: Exception occurred during OnPlayerTerminated event").Length - 1;

    private static int MessageCount(StringBuilder report)
        => report.ToString().Split("message: ").Length - 1;

    private static void PlayHotSeatDefeat(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        PlayerId second = SeatSecondHuman(map);
        Assert.Contains((byte)PlayerIdExtensions.ToOriginal(second), collection: map.Players.LocalHumanPlayers);
        Assert.True(map.RequestCombatType);
        ForgetPyrePictures(ui);
        int before = ExecuteMessageCount(report);
        DuringPlay(map, () => map.PlayerControl.GameOver(human, status: GameOverStatus.Lost));
        Run(form, count: 8);
        Player fallen = map.Players.GetPlayers(human);
        Player other = map.Players.GetPlayers(second);
        int tokens = map.TokenManager.TokenControls[human].GetCount();
        bool turnHasOwner = map.GameStatus == StrategicMapGameStatus.Terminated || (map.CurrentPlayer != human && map.Players.GetPlayers(map.CurrentPlayer).Status == PlayerStatus.Playing) || tokens > 0;
        int messages = ExecuteMessageCount(report) - before;

        // The handoff opens the next person's turn window, and that window holds the queue lock.
        // The windows of that turn wait behind it. Closing them is the click that takes the turn.
        // The failed defeat leaves no lock once those windows are closed.
        for (int i = 0; i < 6 && OpenWindows(ui).Count > 0; i++)
        {
            foreach (WindowControl window in ui.General.Manager.Children.OfType<WindowControl>().Where(static window => window.Visible && window.Modal).ToList())
            {
                window.Visible = false;
            }

            Run(form, count: 4);
        }

        List<string> failures = [];
        Note(failures, label: "hot seat", isRight: fallen.Status == PlayerStatus.Terminated && map.Players.GetPlayers(second).Status == PlayerStatus.Playing && map.GameStatus != StrategicMapGameStatus.Terminated && OverlayIsClear(ui) && ui.PyreScreen.GameOverEvent is null && !ui.PyreScreen.DeadPanel.Visible && map.AILockCount == 0 && !map.HasPendingEventLogs && OpenWindows(ui).Count == 0 && messages == 1 && turnHasOwner && MusicIsBack(ui), text: $"fallen={fallen.Status} other={other.Status} otherNow={map.Players.GetPlayers(second).Status} game={map.GameStatus} current={map.CurrentPlayer} tokens={tokens} overlay={OverlayText(ui)} held={ui.PyreScreen.GameOverEvent is not null} panel={ui.PyreScreen.DeadPanel.Visible} locks={map.AILockCount} pending={map.HasPendingEventLogs} seated={map.SeatedPlayer} open=[{string.Join(", ", values: OpenWindows(ui))}] messages={messages}");
        Finish(report, failures: failures);
    }

    private static void PlaySecondShow(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        List<string> failures = [];
        int firstDone = 0;
        GameOverEventLog first = NewDefeat(map, player: human);
        GameOverEventLog second = NewDefeat(map, player: human);
        ui.PyreScreen.ShowGameOver(first, _ => firstDone++);
        ui.PyreScreen.ShowGameOver(second, static _ => { });
        Note(failures, label: "a different log", isRight: first.RefCount == 1 && second.RefCount == 2 && ReferenceEquals(ui.PyreScreen.GameOverEvent, second) && firstDone == 0, text: $"first={first.RefCount} second={second.RefCount} held={ui.PyreScreen.GameOverEvent == first} done={firstDone}");

        GameOverEventLog only = NewDefeat(map, player: human);
        ui.PyreScreen.ShowGameOver(only, static _ => { });
        _ = only.Release();
        Exception? error = Record.Exception(() => ui.PyreScreen.ShowGameOver(only, static _ => { }));
        Note(failures, label: "the same log", isRight: error is null && only.RefCount == 1 && ReferenceEquals(ui.PyreScreen.GameOverEvent, only), text: $"error={error?.GetType().Name} refs={only.RefCount} held={ReferenceEquals(ui.PyreScreen.GameOverEvent, only)}");
        Finish(report, failures: failures);
    }

    private static void PlayClear(MainForm form, StringBuilder report)
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        List<string> failures = [];
        map.LockExecuteEventLog();
        int secondRan = 0;
        MessageEventLog first = new(null, holder: map);
        MessageEventLog second = new(null, holder: map);
        map.TriggerExecuteEventLog(first, immediate: false, done: static _ => throw new InvalidOperationException(FirstCallback));
        _ = first.Release();
        map.TriggerExecuteEventLog(second, immediate: false, done: _ =>
        {
            secondRan++;
            throw new InvalidOperationException(SecondCallback);
        });
        _ = second.Release();
        (Exception? error, string[] logged) = Capture(map.ClearExecuteEventLogBuffer);
        Note(failures, label: "two callbacks", isRight: error is null && secondRan == 1 && logged.SequenceEqual([FirstCallback, SecondCallback]) && first.RefCount == 0 && second.RefCount == 0 && !map.HasPendingEventLogs, text: $"leaving={error?.Message} secondRan={secondRan} logged=[{string.Join(", ", values: logged)}] refs={first.RefCount},{second.RefCount} queued={map.HasPendingEventLogs}");

        int releaseRan = 0;
        ReleaseFailsAtOne callbackAndRelease = new(map);
        MessageEventLog after = new(null, holder: map);
        map.TriggerExecuteEventLog(callbackAndRelease, immediate: false, done: _ =>
        {
            releaseRan++;
            throw new InvalidOperationException(FirstCallback);
        });
        _ = callbackAndRelease.Release();
        map.TriggerExecuteEventLog(after, immediate: false, done: static _ => { });
        _ = after.Release();
        (Exception? both, string[] bothLogged) = Capture(map.ClearExecuteEventLogBuffer);
        Note(failures, label: "a callback and a release", isRight: both is null && releaseRan == 1 && bothLogged.SequenceEqual([FirstCallback, ReleaseFailure]) && !map.HasPendingEventLogs && after.RefCount == 0, text: $"leaving={both?.Message} ran={releaseRan} logged=[{string.Join(", ", values: bothLogged)}] queued={map.HasPendingEventLogs} next={after.RefCount}");
        Finish(report, failures: failures);
    }

    // The first entry is open, and the callback of the one behind it fails when the end of the turn clears the queue.
    private static void PlayFailingCallbackAtTheEndOfATurn(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        PlayerId? human = map.SeatedPlayer;
        map.RequestCombatType = false;
        List<string> reported = [];
        QueueMessage(map, text: "Open", reported: reported);
        MessageEventLog failing = new(null, holder: map);
        map.TriggerExecuteEventLog(failing, immediate: false, done: _ =>
        {
            reported.Add("Fails");
            throw new InvalidOperationException(FirstCallback);
        });
        _ = failing.Release();
        QueueMessage(map, text: "Last", reported: reported);
        Run(form, count: 5);
        Assert.Equal([MessageWindow], OpenWindows(ui));
        int before = MessageCount(report);
        bool isAccepted = map.EndTurn();
        Run(form, count: 8);
        int messages = MessageCount(report) - before;
        List<string> failures = [];
        Note(failures, label: "end of the turn", isRight: isAccepted && map.CurrentPlayer != human && messages == 0 && reported.SequenceEqual(["Open", "Fails", "Last"]) && !map.HasPendingEventLogs, text: $"accepted={isAccepted} current={map.CurrentPlayer} messages={messages} reported=[{string.Join(", ", values: reported)}] queued={map.HasPendingEventLogs}");
        Finish(report, failures: failures);
    }

    // The campaign of the light side is installed with the running map as its first mission.
    private static void PlayCampaign(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        string file = ui.Engine.StrategicMap.FileName;
        PropertyInfo pawn = typeof(WorldMap).GetProperty(nameof(WorldMap.PlayerPawnImage))!;
        object? kept = pawn.GetValue(ui.WorldMap);
        List<string> failures = [];
        foreach ((GameOverStatus status, bool isResults, bool isMapBroken) in new[]
        {
            (GameOverStatus.Lost, false, false), (GameOverStatus.Lost, true, false), (GameOverStatus.Lost, false, true),
            (GameOverStatus.Won, false, false), (GameOverStatus.Won, true, false), (GameOverStatus.Won, true, true), (GameOverStatus.Won, false, true),
        })
        {
            StartMission();
            WorldMapCampaign campaign = ui.WorldMap.Campaign;
            int mission = campaign.CurrentScenarioId;
            BreakCampaignMap(isMapBroken);
            int before = MessageCount(report);
            EndGame(form, status: status, isResults: isResults);
            string label = $"{status}, {(isResults ? "results" : "first screen")}{(isMapBroken ? ", campaign map" : "")}";
            CheckWay(form, report: report, failures: failures, label: label, expected: isMapBroken ? WayOut.Title : WayOut.CampaignMap, extraMessages: MessageCount(report) - before - (isResults ? 0 : 1), fallen: null, second: null);
            BreakCampaignMap(isBroken: false);
            if (!isMapBroken)
            {
                Note(failures, label: label, isRight: campaign.CompletedScenarios.Contains(mission) == (status == GameOverStatus.Won), text: $"completed=[{string.Join(", ", values: campaign.CompletedScenarios)}] mission={mission}");
            }
        }

        // The last mission was won and its campaign map failed. The save that the win wrote has the win.
        string[] saves = [.. Directory.GetFiles(Path.GetDirectoryName(RtlHost.Files.HostPath(file))!).Where(static name => DocumentKind.CampaignSave.HasExtension(Path.GetExtension(name)))];
        _ = report.AppendLine($"campaign saves: [{string.Join(", ", values: saves.Select(Path.GetFileName))}]");
        string save = saves[0];

        // A campaign that is loaded, with a campaign map that fails and without.
        BreakCampaignMap(isBroken: true);
        Assert.NotNull(Record.Exception(() => ui.FileDialogWindow.LoadSelectedGame(save)));
        Run(form, count: 5);
        CheckWay(form, report: report, failures: failures, label: "campaign load", expected: WayOut.Title, extraMessages: 0, fallen: null, second: null);
        BreakCampaignMap(isBroken: false);
        ui.FileDialogWindow.LoadSelectedGame(save);
        Run(form, count: 5);
        CheckWay(form, report: report, failures: failures, label: "campaign load again", expected: WayOut.CampaignMap, extraMessages: 0, fallen: null, second: null);
        Note(failures, label: "the win in the save", isRight: ui.WorldMap.CampaignOrNull is { CompletedScenarios.Count: > 0 }, text: $"completed={ui.WorldMap.CampaignOrNull?.CompletedScenarios.Count}");

        // A campaign that starts. The map is read before the screens of the start.
        BreakCampaignMap(isBroken: true);
        Assert.NotNull(Record.Exception(ui.CampaignJoinDialog.FinishSelection));
        Run(form, count: 5);
        CheckWay(form, report: report, failures: failures, label: "campaign start", expected: WayOut.Title, extraMessages: 0, fallen: null, second: null);
        BreakCampaignMap(isBroken: false);

        // The campaign map fails before the game closes, because the campaign is gone.
        Assert.NotNull(Record.Exception(ui.CampaignJoinDialog.FinishSelection));
        Run(form, count: 5);
        CheckWay(form, report: report, failures: failures, label: "no campaign", expected: WayOut.Title, extraMessages: 0, fallen: null, second: null);
        Finish(report, failures: failures);

        void BreakCampaignMap(bool isBroken) => pawn.SetValue(ui.WorldMap, value: isBroken ? null : kept);

        void StartMission()
        {
            // The start of a mission hides the campaign map.
            ui.WorldMap.WorldPanel.Visible = false;
            StrategicMap map = Restart(form, file: file);
            map.RequestCombatType = false;
            typeof(StrategicMap).GetProperty(nameof(StrategicMap.GameType))!.SetValue(map, value: GameType.Campaign);
            string name = FileBoundary.ReadName($"{ui.Engine.StartupDirectory}Scenario\\Campaign\\Keepers.cam");
            ui.Engine.LoadCampaign(name);
            WorldMapCampaign campaign = ui.WorldMap.Campaign;
            campaign.CurrentScenarioId = campaign.Scenarios.IndexOfId(WorldMapCampaign.GetCampaignScenario(campaign, index: 0).GetPath(0));
            campaign.ScenarioStarted = true;
        }
    }

    // The end itself fails: the game cannot take the player out, because the log names a player that it does not have.
    private static void PlayFailingEnd(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        string file = ui.Engine.StrategicMap.FileName;
        List<string> failures = [];
        foreach (string screen in new[] { "first screen", "results", "continue button" })
        {
            StrategicMap map = Restart(form, file: file);
            PlayerId human = map.SeatedPlayer!.Value;
            _ = SeatSecondHuman(map);
            GameOverEventLog log = NewDefeat(map, player: human);
            if (screen == "first screen")
            {
                log.Player = PlayerId.FromOriginal(99);
                Assert.NotNull(Record.Exception(() => ui.PyreScreen.ShowGameOver(log, static _ => { })));
            }
            else
            {
                ui.PyreScreen.ShowGameOver(log, static _ => { });
                Run(form, count: 2);
                log.Player = PlayerId.FromOriginal(99);
                PropertyInfo players = typeof(ResultsWindow).GetProperty(nameof(ResultsWindow.Players))!;
                object? kept = players.GetValue(ui.ResultsWindow);
                if (screen == "results")
                {
                    players.SetValue(ui.ResultsWindow, value: null);
                    Assert.NotNull(Record.Exception(ui.PyreScreen.FinishScreen));
                    players.SetValue(ui.ResultsWindow, value: kept);
                }
                else
                {
                    ui.PyreScreen.FinishScreen();
                    Run(form, count: 2);
                    Assert.NotNull(Record.Exception(ui.ResultsWindow.ContinueBtnClick));
                }
            }

            Run(form, count: 5);
            CheckWay(form, report: report, failures: failures, label: $"the end fails, {screen}", expected: WayOut.Title, extraMessages: 0, fallen: human, second: null);
        }

        Finish(report, failures: failures);
    }

    // The original ends the turn of the person who plays at the second report.
    private static void PlaySecondReport(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        string file = ui.Engine.StrategicMap.FileName;
        List<string> failures = [];
        StrategicMap map = ui.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        PlayerId second = SeatSecondHuman(map);
        EndGame(form, status: GameOverStatus.Lost, isResults: false);
        GameOverEventLog log = NewDefeat(map, player: human);
        int terminated = map.TokenManager.TokenControls[second].GetCount();
        log.Handled();
        int tokens = map.TokenManager.TokenControls[second].GetCount();
        Run(form, count: 8);
        Note(failures, label: "hot seat", isRight: map.CurrentPlayer == second && tokens == terminated && map.Players.GetPlayers(second).Status == PlayerStatus.Playing, text: $"current={map.CurrentPlayer} second={second} tokens={terminated}->{tokens}");
        _ = log.Release();

        map = Restart(form, file: file);
        human = map.SeatedPlayer!.Value;
        map.SetupPlayerControl(PlayMode.Simultaneous, connection: PlayerConnectionType.Local);
        int ended = 0;
        map.GameEnded += (_, _) => ended++;
        GameOverEventLog simultaneous = NewDefeat(map, player: human);
        simultaneous.Handled();
        simultaneous.Handled();
        Note(failures, label: "simultaneous", isRight: ended == 1 && map.SeatedPlayer is null, text: $"ended={ended} seated={map.SeatedPlayer}");
        Finish(report, failures: failures);
    }

    // A window is open for a log. A second log of the same dialog closes it and fails.
    private static void PlayClosedWindow(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        List<string> failures = [];

        // No such player: the question fails behind the overlay and before its window.
        Try("question", first: () => NewQuestion((sbyte)PlayerIdExtensions.ToOriginal(human)), second: () => NewQuestion(99), prepare: static () => { }, repair: static () => { });

        PropertyInfo button = typeof(SpellBook).GetProperty(nameof(SpellBook.GlobalButton))!;
        object? kept = button.GetValue(ui.SpellBook);
        Try("book", first: NewResearch, second: NewResearch, prepare: () => button.SetValue(ui.SpellBook, value: null), repair: () => button.SetValue(ui.SpellBook, value: kept));

        // Another window is open, and the log that fails leaves it alone. Its overlay stays with it.
        CombatTypeRequestEventLog open = NewQuestion((sbyte)PlayerIdExtensions.ToOriginal(human));
        map.TriggerExecuteEventLog(open, immediate: false, done: static _ => { });
        _ = open.Release();
        Run(form, count: 5);
        string before = OverlayText(ui);
        FailingLog other = new(map);
        map.TriggerExecuteEventLog(other, immediate: true, done: static _ => { });
        _ = other.Release();
        Run(form, count: 3);
        Note(failures, label: "another window", isRight: OverlayText(ui) == before && before == "49/49" && OpenWindows(ui).Count == 1, text: $"overlay={before} -> {OverlayText(ui)} open=[{string.Join(", ", values: OpenWindows(ui))}]");
        Finish(report, failures: failures);

        CombatTypeRequestEventLog NewQuestion(sbyte attacker) => new(null, holder: map) { AttackerPlayer = attacker, DefenderPlayer = 0, Location = new MapCoordinate(10, 10, 0) };

        PlayerMagicEventLog NewResearch() => new(null, holder: map) { Mode = PlayerMagicEventLog.EventMode.StartResearch, Player = human };

        void Try(string label, Func<EventLog> first, Func<EventLog> second, Action prepare, Action repair)
        {
            EventLog shown = first();
            map.TriggerExecuteEventLog(shown, immediate: false, done: static _ => { });
            _ = shown.Release();
            Run(form, count: 5);
            Assert.False(OverlayIsClear(ui));
            prepare();
            EventLog failing = second();
            int before = MessageCount(report);
            map.TriggerExecuteEventLog(failing, immediate: true, done: static _ => { });
            _ = failing.Release();
            repair();
            Run(form, count: 5);
            Note(failures, label: label, isRight: MessageCount(report) - before == 1 && OverlayIsClear(ui) && OpenWindows(ui).Count == 0, text: $"messages={MessageCount(report) - before} overlay={OverlayText(ui)} open=[{string.Join(", ", values: OpenWindows(ui))}]");
            ui.General.Manager.OverlayPriority = 0;
            Free(form, human: human);
        }
    }

    // Full screen with resolution switches. The switch to the size of the title fails behind the resize.
    private static void PlayScreenSize(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        _ = SeatSecondHuman(map);
        HeadlessDisplayHost host = (HeadlessDisplayHost)form.Display.Host;
        host.DesktopSize = (1_280, 960);
        host.Fullscreen = true;
        ui.Engine.Registry.SetAllowResolutionSwitches(true);
        VideoDialog.SetVideoSize(ui.VideoDialog, width: 1_280, height: 960);
        VideoDialog.SetVideoMode(ui.VideoDialog, fullScreen: VideoDialog.ScreenMode.Windowed);
        VideoDialog.SetVideoMode(ui.VideoDialog, fullScreen: VideoDialog.ScreenMode.Game);
        Run(form, count: 5);
        Assert.Equal((1_280, 960), (form.Display.BackSurfaceWidth, form.Display.BackSurfaceHeight));
        FieldInfo modes = typeof(VideoDialog).GetField("_displayModes", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)!;
        object? kept = modes.GetValue(ui.VideoDialog);
        modes.SetValue(ui.VideoDialog, value: null);
        DuringPlay(map, () => map.PlayerControl.GameOver(human, status: GameOverStatus.Lost));
        (int Width, int Height) failed = (form.Display.BackSurfaceWidth, form.Display.BackSurfaceHeight);
        modes.SetValue(ui.VideoDialog, value: kept);
        Run(form, count: 5);
        List<string> failures = [];
        Note(failures, label: "screen size", isRight: failed == (640, 480) && (form.Display.BackSurfaceWidth, form.Display.BackSurfaceHeight) == (1_280, 960) && !ui.VideoDialog.ModeChanged, text: $"failed={failed} now={form.Display.BackSurfaceWidth}x{form.Display.BackSurfaceHeight} changed={ui.VideoDialog.ModeChanged}");
        Finish(report, failures: failures);
    }

    private static void PlayFastBattle(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        CombatEventLog log = new(null, holder: map);
        List<string> reported = [];
        int before = ExecuteMessageCount(report);
        map.TriggerExecuteEventLog(log, immediate: false, done: _ => reported.Add("done"));
        _ = log.Release();
        Run(form, count: 5);
        EventLog? held = (EventLog?)typeof(FastBattleWindow).GetField("_event", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(ui.FastBattleWindow);
        int messages = ExecuteMessageCount(report) - before;
        List<string> failures = [];
        Note(failures, label: "fast battle", isRight: reported.SequenceEqual(["done"]) && messages == 1 && OverlayIsClear(ui) && held is null && log.RefCount == 0 && !ui.FastBattleWindow.MainWindow.Visible && map.AILockCount == 0, text: $"reported=[{string.Join(", ", values: reported)}] messages={messages} overlay={OverlayText(ui)} held={held is not null} refs={log.RefCount} window={ui.FastBattleWindow.MainWindow.Visible} locks={map.AILockCount}");

        // The fast battle of an earlier log is open. The next one closes it and fails, so its overlay is gone too.
        CombatEventLog earlier = new(null, holder: map);
        CombatEventLog failing = new(null, holder: map);
        typeof(FastBattleWindow).GetField("_event", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(ui.FastBattleWindow, value: earlier);
        _ = earlier.AddRef();
        ui.General.Manager.OverlayPriority = 49;
        Run(form, count: 2);
        Assert.Equal("49/49", actual: OverlayText(ui));
        Exception? error = Record.Exception(() => FastBattleWindow.ShowCombatEvent(ui.FastBattleWindow, eventValue: failing, done: static _ => { }));
        Run(form, count: 2);
        Note(failures, label: "second fast battle", isRight: error is not null && OverlayIsClear(ui) && earlier.RefCount == 1 && failing.RefCount == 1, text: $"error={error?.GetType().Name} overlay={OverlayText(ui)} refs={earlier.RefCount},{failing.RefCount}");
        _ = earlier.Release();
        _ = failing.Release();
        Finish(report, failures: failures);
    }

    private static void PlayDefeatEmulation(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        PlayerId second = SeatSecondHuman(map);
        Emulate();
        ForgetPyrePictures(ui);
        DuringPlay(map, () => map.PlayerControl.GameOver(human, status: GameOverStatus.Lost));
        Run(form, count: 5);
        Player fallen = map.Players.GetPlayers(human);
        _ = report.AppendLine($"emulated defeat: fallen={fallen.Status} other={map.Players.GetPlayers(second).Status} overlay={OverlayText(ui)} held={ui.PyreScreen.GameOverEvent is not null} locks={map.AILockCount}");
        Assert.Equal(PlayerStatus.Playing, actual: fallen.Status);
        Assert.Equal(249, actual: ui.General.Manager.PendingOverlayPriority);
        Assert.NotNull(ui.PyreScreen.GameOverEvent);
    }

    private static void PlayClearEmulation(MainForm form, StringBuilder report)
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        Emulate();
        map.LockExecuteEventLog();
        int secondRan = 0;
        MessageEventLog first = new(null, holder: map);
        MessageEventLog second = new(null, holder: map);
        map.TriggerExecuteEventLog(first, immediate: false, done: static _ => throw new InvalidOperationException(FirstCallback));
        _ = first.Release();
        map.TriggerExecuteEventLog(second, immediate: false, done: _ => secondRan++);
        _ = second.Release();
        Exception? error = Record.Exception(map.ClearExecuteEventLogBuffer);
        _ = report.AppendLine($"emulated clear: leaving={error?.Message} secondRan={secondRan} refs={first.RefCount},{second.RefCount} queued={map.HasPendingEventLogs}");
        Assert.Equal(FirstCallback, actual: error?.Message);
        Assert.Equal(0, actual: secondRan);
        Assert.Equal(1, actual: first.RefCount);
        Assert.Equal(1, actual: second.RefCount);
        Assert.True(map.HasPendingEventLogs);
    }

    private static void PlaySecondShowEmulation(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        Emulate();
        GameOverEventLog first = NewDefeat(map, player: human);
        GameOverEventLog second = NewDefeat(map, player: human);
        ui.PyreScreen.ShowGameOver(first, static _ => { });
        ui.PyreScreen.ShowGameOver(second, static _ => { });
        _ = report.AppendLine($"emulated second show: first={first.RefCount} second={second.RefCount}");
        Assert.Equal(2, actual: first.RefCount);
        Assert.Equal(2, actual: second.RefCount);
        _ = second.Release();
        ui.PyreScreen.ShowGameOver(second, static _ => { });
        Assert.Equal(2, actual: second.RefCount);
    }

    private static PlayerId SeatSecondHuman(StrategicMap map)
    {
        PlayerId secondId = Computer(map);
        Player second = map.Players.GetPlayers(secondId);
        second.PlayerType = PlayerType.Human;
        second.Status = PlayerStatus.Playing;
        if (map.PlayerCommunicator.PlayerCommunicationControlOrNull is { } control)
        {
            control.GetPlayers(PlayerIdExtensions.ToOriginal(secondId)).ConnectionMode = ConnectionMode.Local;
        }

        map.Players.Update();
        map.RequestCombatType = true;
        return secondId;
    }

    // GameOver writes the logbook, and that write runs during play.
    private static void DuringPlay(StrategicMap map, Action body)
    {
        map.SynchronizeBegin();
        try
        {
            body();
        }
        finally
        {
            map.SynchronizeEnd();
        }
    }

    private static void ForgetPyrePictures(UIContext ui)
        => typeof(UIGraphics).GetProperty(nameof(UIGraphics.PyreFrames))!.SetValue(ui.Graphics, value: null);

    private static void Emulate()
    {
        Environment.SetEnvironmentVariable(GateSwitches.EmulateOriginalBugsVariable, value: "1");
        GateSwitches.Enter(nameof(EventWindowBattle670Tests), arguments: []);
    }

    private static bool OverlayIsClear(UIContext ui)
        => ui.General.Manager.OverlayPriority == 0 && ui.General.Manager.PendingOverlayPriority == 0;

    private static string OverlayText(UIContext ui)
        => $"{ui.General.Manager.OverlayPriority}/{ui.General.Manager.PendingOverlayPriority}";

    private static int ExecuteMessageCount(StringBuilder report)
        => report.ToString().Split("OnExecuteEventLog").Length - 1;

    private static (Exception? Error, string[] Logged) Capture(Action action)
    {
        TokenEventFailureTests.ErrorList errors = new(minimum: LogLevel.Warning);
        Exception? error;
        using (ILoggerFactory factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Warning).AddProvider(errors)))
        {
            using (RtlHost.IsolateLoggerFactory(factory))
            {
                error = Record.Exception(action);
            }
        }

        string[] logged = [.. errors.Entries.Where(static entry => entry.Error is not null).Select(static entry => entry.Error!.Message)];
        return (error, logged);
    }

    private static void Note(List<string> failures, string label, bool isRight, string text)
    {
        if (!isRight)
        {
            failures.Add($"FAILED {label}: {text}");
        }
    }

    private static void Finish(StringBuilder report, List<string> failures)
    {
        _ = report.AppendLine(string.Join(Environment.NewLine, values: failures));
        Assert.Empty(failures);
    }

    // Release throws when the queue's reference is the last one.
    private sealed class ReleaseFailsAtOne(StrategicMap map) : MessageEventLog(null, holder: map)
    {
        public override int Release()
            => RefCount == 1 ? throw new InvalidOperationException(ReleaseFailure) : base.Release();
    }
}
