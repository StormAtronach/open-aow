using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Host;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Platform;
using Xunit.Abstractions;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 670 in the whole game with a display that shows nothing. A battle of a computer player starts while a
/// window of the event queue is open, and a party deserts with the pop-up option on and off. Each test runs in its
/// own process, so the engine stays off the shared fixture.
/// </summary>
public sealed class EventWindowBattle670Tests(ITestOutputHelper output)
{
    private const string CaseVariable = "AOW_BATTLE670_CASE";

    [InstalledCreateFact]
    public Task AWindowThatABattleHidesReportsDoneAndTheNextOneOpens() => RunAlone(PlayBattle);

    [InstalledCreateFact]
    public Task TheRebellionOptionDecidesTheDesertionWindow() => RunAlone(PlayDesertion);

    private async Task RunAlone(Action<MainForm, StringBuilder> play, [CallerMemberName] string name = "")
    {
        if (Environment.GetEnvironmentVariable(CaseVariable) == name)
        {
            Play(play);
            return;
        }

        ProcessStartInfo start = new("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("vstest");
        start.ArgumentList.Add(typeof(EventWindowBattle670Tests).Assembly.Location);
        start.ArgumentList.Add($"/TestCaseFilter:FullyQualifiedName~{nameof(EventWindowBattle670Tests)}.{name}");
        start.ArgumentList.Add("/logger:console;verbosity=detailed");
        start.Environment[CaseVariable] = name;
        using Process process = Process.Start(start)!;
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(240));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        string log = await stdout + await stderr;
        output.WriteLine(log);
        Assert.True(process.ExitCode == 0, userMessage: log);
    }

    private static void Play(Action<MainForm, StringBuilder> play)
    {
        DirectoryInfo user = Directory.CreateTempSubdirectory("openaow-o670-");
        StringBuilder report = new();
        try
        {
            LayeredFileSystem files = new(InstalledSave.Root, userDirectory: user.FullName);
            RtlHost.InstallHost(new QuietHost(InstalledSave.Root, files));
            HeadlessDisplayHost display = new(user.FullName, width: 640, height: 480) { CaptureWhen = static () => false };
            using MainForm form = MainForm.Create(display, argument: InstalledSave.Stage(user.FullName), mute: true, audioOutput: false);
            LegacyApplication.MessageHandler = text => report.AppendLine($"message: {text}");
            Run(form, count: 10);
            HeadlessHooks.SuppressAI = true;
            form.UI.NewTurnDialog.Window.Visible = false;
            Run(form, count: 5);
            play(form, report);
        }
        finally
        {
            Console.WriteLine(report);
            user.Delete(recursive: true);
        }
    }

    private static void PlayDesertion(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        (bool RequestsCombatType, bool IsOn)[] cases = [(false, false), (false, true), (true, false), (true, true)];
        foreach ((bool requestsCombatType, bool isOn) in cases)
        {
            map.RequestCombatType = requestsCombatType;
            WindowPopupEvents events = ui.Engine.Registry.GetClassicWindowPopupEvents();
            ui.Engine.Registry.SetClassicWindowPopupEvents(isOn ? events | WindowPopupEvents.Rebellion : events & ~WindowPopupEvents.Rebellion);
            (ArmyHexSprite army, _) = PlaceArmies(map, human, computer: PlayerId.Independent);

            // A party deserts inside the start of a turn, where the map is synchronized.
            map.SynchronizeBegin();
            try
            {
                army.Army.Desert(selection: 0b1);
            }
            finally
            {
                map.SynchronizeEnd();
            }

            Run(form, count: 5);
            EventLogbook book = map.Players.GetPlayers(human).EventLogbook;
            ArmyInfoEventLog filed = Enumerable.Range(0, count: book.GetCount()).Select(index => book[index]).OfType<ArmyInfoEventLog>().Last();
            bool isOpen = ui.ArmyInfoDialog.Window.Visible;
            _ = report.AppendLine($"hot seat={requestsCombatType} option={isOn} triggers={filed.Triggers} window={isOpen}");
            Assert.Equal(isOn, actual: isOpen);
            ui.ArmyInfoDialog.Window.Visible = false;
            Run(form, count: 5);

            // The start of the next turn in hot seat replays the logbook.
            Assert.Equal(requestsCombatType && isOn, actual: filed.Execute(immediate: false, trigger: ExecuteTrigger.NewTurn, done: null));
            Run(form, count: 5);
            ui.ArmyInfoDialog.Window.Visible = false;
            Run(form, count: 5);

            // A click in the logbook opens the window in every case.
            Assert.True(filed.Execute(immediate: false, trigger: ExecuteTrigger.User, done: null));
            Run(form, count: 5);
            Assert.True(ui.ArmyInfoDialog.Window.Visible);
            ui.ArmyInfoDialog.Window.Visible = false;
            Run(form, count: 5);
        }
    }

    private static void PlayBattle(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        void Note(string label)
        {
            IEnumerable<string> open = ui.General.Manager.Children.OfType<WindowControl>().Where(static window => window.Visible && window.Modal).Select(static window => $"{window.Owner?.GetType().Name}.{window.Name}");
            _ = report.AppendLine($"{label}: battle={map.CombatMap is not null} locks={map.AILockCount} queued={map.HasPendingEventLogs} open=[{string.Join(", ", values: open)}]");
        }

        ui.Engine.Registry.SetCombatResolveMode(GameSettings.CombatResolveMode.AlwaysTacticalBattle);
        _ = report.AppendLine($"mode={map.PlayMode} connection={map.ConnectionType} humans={map.Players.HumanPlayers.Count} ask={map.RequestCombatType} seated={map.SeatedPlayer} current={map.CurrentPlayer}");
        Note(label: "loaded");

        // The turn of a computer player next to a new army of the human.
        PlayerId human = map.SeatedPlayer!.Value;
        PlayerId computer = Enumerable.Range(1, count: map.Players.Count - 1).Select(static index => PlayerId.FromInt32(index)).First(player => map.Players.GetPlayers(player).PlayerType is not (PlayerType.Human or PlayerType.Independent or PlayerType.Free) && map.Players.GetPlayers(player).Status == PlayerStatus.Playing);
        map.Players.SetDiplomaticRelation(human, otherPlayer: computer, relation: DiplomaticRelation.War);
        (ArmyHexSprite defender, ArmyHexSprite attacker) = PlaceArmies(map, human, computer);
        map.CurrentPlayer = computer;
        map.TokenManager.TokenExecutor.ActivateTokenControl(PlayerIdExtensions.ToOriginal(computer));

        List<string> reported = [];
        ArmyEventLog damage = NewDamage(map, army: defender, text: "First");
        Assert.True(damage.Execute(immediate: false, trigger: ExecuteTrigger.User, done: _ => reported.Add("First")));
        _ = damage.Release();
        ArmyEventLog second = NewDamage(map, army: defender, text: "Second");
        Assert.True(second.Execute(immediate: false, trigger: ExecuteTrigger.User, done: _ => reported.Add("Second")));
        _ = second.Release();
        ArmyEventLog third = NewDamage(map, army: defender, text: "Third");
        Run(form, count: 3);
        Note(label: "damage window open");
        Assert.True(ui.ArmyEventDialog.ArmyEventWindow.Visible, userMessage: report.ToString());

        MovePath path = [];
        _ = path.AddMapCoordinate(defender.HexX, defender.HexY, mapLevel: defender.HexLevel);
        _ = path.AddMapCoordinate(attacker.HexX, attacker.HexY, mapLevel: attacker.HexLevel);
        ArmyCombatMoveTokenEvent move = ArmyHexSprite.CreateArmyCombatMoveTokenEvent(attacker, selection: 1, path: path, mode: ArmyMoveModes.None);
        Assert.NotNull(move);
        map.TokenManager.GetTokenControl(computer).AddEvent(move);
        _ = move.Release();
        for (int i = 0; i < 200 && map.CombatMap is null; i++)
        {
            Run(form, count: 1);
        }

        Note(label: "battle started");
        Assert.NotNull(map.CombatMap);
        Assert.Equal(["First"], reported);
        for (int i = 0; i < 6; i++)
        {
            Run(form, count: 1);
            Note(label: $"battle frame {i}");
        }

        Assert.True(ui.ArmyEventDialog.ArmyEventWindow.Visible);
        ui.General.CombatUnit = new TacticalBattleUnitHexSprite(null) { Holder = ui.Engine };
        map.CombatMap.EndCombat();
        for (int i = 0; i < 50 && map.CombatMap is not null; i++)
        {
            Run(form, count: 1);
        }

        Run(form, count: 10);
        Note(label: "battle over");
        Assert.Null(map.CombatMap);
        Assert.Null(ui.General.CombatUnit);
        Assert.True(third.Execute(immediate: false, trigger: ExecuteTrigger.User, done: _ => reported.Add("Third")));
        _ = third.Release();
        Run(form, count: 10);
        Note(label: "third queued");
        ui.ArmyEventDialog.ArmyEventWindow.Visible = false;
        Run(form, count: 10);
        Note(label: "after a close");
        ui.ArmyEventDialog.ArmyEventWindow.Visible = false;
        Run(form, count: 10);
        Note(label: "after a second close");
        Assert.Equal(["First", "Second", "Third"], reported);
        Assert.False(map.HasPendingEventLogs);
        Assert.Equal(0, map.AILockCount);
    }

    private static void Run(MainForm form, int count)
    {
        for (int i = 0; i < count; i++)
        {
            form.Run((int)form.Display.PresentedFrames + 1);
        }
    }

    private static ArmyEventLog NewDamage(StrategicMap map, ArmyHexSprite army, string text)
    {
        ArmyEventLog log = new(null, holder: map) { ArmyText = text, Player = army.Army.Player, ArmyIcon = 2 };
        log.ArmyView.Setup(army.Army, selection: 255);
        for (int i = 0; i < army.Army.Units.Count; i++)
        {
            log.DamageValues.Add(1);
            log.DamageTypes.Add(7);
        }

        return log;
    }

    // Two new armies of walking units on free grass that the human sees, beside each other.
    private static (ArmyHexSprite Defender, ArmyHexSprite Attacker) PlaceArmies(StrategicMap map, PlayerId human, PlayerId computer)
    {
        MapLevel level = map.MapContainer.GetMapLevel(0);
        for (int y = 5; y < level.Height - 5; y++)
        {
            for (int x = 5; x < level.Width - 5; x++)
            {
                int nextX = 0;
                int nextY = 0;
                HexGeometry.CenterHexNumberToHex(x, y, hexNumber: 1, ref nextX, ref nextY);
                if (IsFree(x, y) && IsFree(nextX, nextY))
                {
                    return (Place(human, x, y), Place(computer, nextX, nextY));
                }
            }
        }

        throw new InvalidOperationException("The map has no two free hexes of grass.");

        bool IsFree(int x, int y)
        {
            MapField field = level.GetField(x, y);
            return !map.FoggedForPlayer(x, y, L: 0, player: human) && field.TryGetTerrain(out TerrainType terrain) && terrain == TerrainType.Grass && field.GetArmyHexSprite() is null && field.FindNoneTransparentHexSprite<Structure>() is null;
        }

        ArmyHexSprite Place(PlayerId player, int x, int y)
        {
            UnitResourceList resources = map.GetEngine().GamePack.UnitResources;
            for (int i = 0; i < resources.Count; i++)
            {
                if (resources.GetUnitResourceOrNull(i) is not { } resource)
                {
                    continue;
                }

                Unit unit = new(null) { Holder = map, Player = player };
                unit.SetUnitResource(resource);
                if (unit.GetMoveTypes() != MoveTypes.Walking)
                {
                    continue;
                }

                ArmyHexSprite army = new(null) { Holder = map };
                army.Army.SetPlayer(player);
                Assert.True(army.Army.AddUnit(unit));
                unit.SetMovePoints(unit.Moves);
                Assert.True(map.PlaceHex(army, x, y, L: 0));
                return army;
            }

            throw new InvalidOperationException("No unit walks.");
        }
    }

    private sealed class QuietHost(string gameRoot, LayeredFileSystem files) : IRtlHost, IDialogService, IClock
    {
        public IFileSystem Files => files;
        public IDialogService Dialogs => this;
        public IClock Clock => this;
        public ISettingsStore Settings { get; } = Quiet();
        public string ExecutableName { get; } = files.ExpandPath(Path.Combine(gameRoot, "AoW.exe"));
        public string GameRoot { get; } = gameRoot;
        public DateTime Now => new(year: 2020, month: 1, day: 2, hour: 3, minute: 4, second: 5, kind: DateTimeKind.Utc);
        public uint TickCount => 0;
        public double ElapsedMilliseconds => 0;

        public void WaitMilliseconds(int milliseconds) => ArgumentOutOfRangeException.ThrowIfNegative(milliseconds);
        public int Show(DialogRequest request) => request.DefaultResult;

        private static MemorySettingsStore Quiet()
        {
            MemorySettingsStore settings = new();
            settings.Write(@"\Software\Triumph Studios\Age of Wonders\General\Skip Intro", value: true);
            settings.Write(@"\Software\Triumph Studios\Age of Wonders\Sound\Music Enabled", value: false);
            settings.Write(@"\Software\Triumph Studios\Age of Wonders\Sound\Sound Effects Enabled", value: false);
            return settings;
        }
    }
}
