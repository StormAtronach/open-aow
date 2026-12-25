using System.Reflection;
using System.Text;
using Aow.Game.Events;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.World.Map;
using Aow.Platform;
using Microsoft.Extensions.Logging;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 689. A defeat screen that fails gives the map back. The queue drops every log it clears, and the
/// first failure is the one that leaves.
/// </summary>
public sealed partial class EventWindowBattle670Tests
{
    private const string FirstCallback = "first callback";
    private const string SecondCallback = "second callback";

    [InstalledCreateFact]
    public Task AFailingDefeatScreenReturnsTheMapInAGameWithOnePerson() => RunAlone(PlayOnePerson);

    [InstalledCreateFact]
    public Task AFailingDefeatScreenEndsThatPlayersTurnInHotSeat() => RunAlone(PlayHotSeatDefeat);

    [InstalledCreateFact]
    public Task ASecondShowGameOverReleasesTheFirstReference() => RunAlone(PlaySecondShow);

    [InstalledCreateFact]
    public Task AClearOfTheEventQueueRunsEveryCallbackAndReleasesEveryLog() => RunAlone(PlayClear);

    [InstalledCreateFact]
    public Task AFailingResultsScreenStillEndsThePlayer() => RunAlone(PlayResults);

    [InstalledCreateFact]
    public Task AFailingCampaignMapLeavesTheTitleWithInput() => RunAlone(PlayCampaign);

    [InstalledCreateFact]
    public Task AFailingFastBattleReturnsTheOverlayAndTheReference() => RunAlone(PlayFastBattle);

    [InstalledCreateFact]
    public Task EmulationKeepsAFailingDefeatScreen() => RunAlone(PlayDefeatEmulation);

    [InstalledCreateFact]
    public Task EmulationKeepsAnUnguardedEventQueueClear() => RunAlone(PlayClearEmulation);

    [InstalledCreateFact]
    public Task EmulationKeepsTheFirstGameOverReference() => RunAlone(PlaySecondShowEmulation);

    private static void PlayOnePerson(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        Player player = map.Players.GetPlayers(human);
        List<string> failures = [];
        map.RequestCombatType = false;
        ForgetPyrePictures(ui);

        // Victory is the same show. The pictures fail before the panel opens.
        PropertyInfo status = typeof(Player).GetProperty(nameof(Player.GameOverStatus))!;
        status.SetValue(player, value: GameOverStatus.Won);
        GameOverEventLog victory = NewDefeat(map, player: human);
        int victoryRefs = victory.RefCount;
        Exception? victoryError = Record.Exception(() => ui.PyreScreen.ShowGameOver(victory, static _ => { }));
        Run(form, count: 3);
        Note(failures, label: "victory", isRight: victoryError is not null && OverlayIsClear(ui) && ui.PyreScreen.GameOverEvent is null && victory.RefCount == victoryRefs && !ui.PyreScreen.DeadPanel.Visible, text: $"error={victoryError?.GetType().Name} overlay={OverlayText(ui)} held={ui.PyreScreen.GameOverEvent is not null} refs={victory.RefCount} panel={ui.PyreScreen.DeadPanel.Visible}");
        status.SetValue(player, value: GameOverStatus.None);
        _ = victory.Release();

        int before = ExecuteMessageCount(report);
        DuringPlay(map, () => map.PlayerControl.GameOver(human, status: GameOverStatus.Lost));
        Run(form, count: 5);
        int messages = ExecuteMessageCount(report) - before;
        Note(failures, label: "one person", isRight: OverlayIsClear(ui) && ui.PyreScreen.GameOverEvent is null && !ui.PyreScreen.DeadPanel.Visible && map.AILockCount == 0 && player.Status == PlayerStatus.Terminated && map.GameStatus == StrategicMapGameStatus.Terminated && messages == 1, text: $"overlay={OverlayText(ui)} held={ui.PyreScreen.GameOverEvent is not null} panel={ui.PyreScreen.DeadPanel.Visible} locks={map.AILockCount} player={player.Status} game={map.GameStatus} messages={messages}");
        Finish(report, failures: failures);
    }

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
        Note(failures, label: "hot seat", isRight: fallen.Status == PlayerStatus.Terminated && map.Players.GetPlayers(second).Status == PlayerStatus.Playing && map.GameStatus != StrategicMapGameStatus.Terminated && OverlayIsClear(ui) && ui.PyreScreen.GameOverEvent is null && !ui.PyreScreen.DeadPanel.Visible && map.AILockCount == 0 && !map.HasPendingEventLogs && OpenWindows(ui).Count == 0 && messages == 1 && turnHasOwner, text: $"fallen={fallen.Status} other={other.Status} otherNow={map.Players.GetPlayers(second).Status} game={map.GameStatus} current={map.CurrentPlayer} tokens={tokens} overlay={OverlayText(ui)} held={ui.PyreScreen.GameOverEvent is not null} panel={ui.PyreScreen.DeadPanel.Visible} locks={map.AILockCount} pending={map.HasPendingEventLogs} seated={map.SeatedPlayer} open=[{string.Join(", ", values: OpenWindows(ui))}] messages={messages}");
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
        Note(failures, label: "two callbacks", isRight: error?.Message == FirstCallback && secondRan == 1 && logged.Contains(SecondCallback) && first.RefCount == 0 && second.RefCount == 0 && !map.HasPendingEventLogs, text: $"leaving={error?.Message} secondRan={secondRan} logged=[{string.Join(", ", values: logged)}] refs={first.RefCount},{second.RefCount} queued={map.HasPendingEventLogs}");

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
        Note(failures, label: "a callback and a release", isRight: both?.Message == FirstCallback && releaseRan == 1 && bothLogged.Contains(ReleaseFailure) && !map.HasPendingEventLogs && after.RefCount == 0, text: $"leaving={both?.Message} ran={releaseRan} logged=[{string.Join(", ", values: bothLogged)}] queued={map.HasPendingEventLogs} next={after.RefCount}");

        ReleaseFailsAtOne releaseOnly = new(map);
        map.TriggerExecuteEventLog(releaseOnly, immediate: false, done: static _ => { });
        _ = releaseOnly.Release();
        (Exception? releaseError, string[] releaseLogged) = Capture(map.ClearExecuteEventLogBuffer);
        Note(failures, label: "a release", isRight: releaseError?.Message == ReleaseFailure && !map.HasPendingEventLogs, text: $"leaving={releaseError?.Message} logged=[{string.Join(", ", values: releaseLogged)}] queued={map.HasPendingEventLogs}");
        Finish(report, failures: failures);
    }

    private static void PlayResults(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        PlayerId second = SeatSecondHuman(map);
        Assert.Contains((byte)PlayerIdExtensions.ToOriginal(second), collection: map.Players.LocalHumanPlayers);
        GameOverEventLog log = NewDefeat(map, player: human);
        ui.PyreScreen.ShowGameOver(log, static _ => { });
        typeof(ResultsWindow).GetProperty(nameof(ResultsWindow.Players))!.SetValue(ui.ResultsWindow, value: null);
        Exception? error = Record.Exception(ui.PyreScreen.FinishScreen);
        Run(form, count: 5);
        Player fallen = map.Players.GetPlayers(human);
        List<string> failures = [];
        Note(failures, label: "results", isRight: error is not null && fallen.Status == PlayerStatus.Terminated && map.Players.GetPlayers(second).Status == PlayerStatus.Playing && map.GameStatus != StrategicMapGameStatus.Terminated && OverlayIsClear(ui) && ui.PyreScreen.GameOverEvent is null && !ui.ResultsWindow.ResultsPanel.Visible && log.RefCount == 1, text: $"error={error?.GetType().Name}:{error?.Message} fallen={fallen.Status} other={map.Players.GetPlayers(second).Status} game={map.GameStatus} overlay={OverlayText(ui)} held={ui.PyreScreen.GameOverEvent is not null} results={ui.ResultsWindow.ResultsPanel.Visible} refs={log.RefCount}");
        Finish(report, failures: failures);
    }

    private static void PlayCampaign(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        WorldMapCampaign campaign = new(null);
        typeof(GameEngine).GetProperty(nameof(GameEngine.Campaign))!.SetValue(ui.Engine, value: campaign);
        Exception? error = Record.Exception(() => WorldMap.ShowCampaignMap(ui.WorldMap));
        List<string> failures = [];
        Note(failures, label: "campaign", isRight: error is not null && OverlayIsClear(ui) && !ui.WorldMap.WorldPanel.Visible && ui.TitleWindow.MainWindow.Visible, text: $"error={error?.GetType().Name}:{error?.Message} overlay={OverlayText(ui)} world={ui.WorldMap.WorldPanel.Visible} title={ui.TitleWindow.MainWindow.Visible}");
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
