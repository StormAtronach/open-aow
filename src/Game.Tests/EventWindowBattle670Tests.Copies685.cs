using System.Text;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.UI.Dialogs;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Platform;
using Casualty = Aow.Game.Tests.BattleWindowCopies685Tests.Casualty;
using Way = Aow.Game.Tests.BattleWindowCopies685Tests.Way;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 685: a quick battle that ends well, in the window that the game opens after it. The map stays as it is, the
/// window closes, and the next window of the queue opens.
/// </summary>
public sealed partial class EventWindowBattle670Tests
{
    [InstalledCreateFact]
    public Task TheWindowOfAQuickBattleShowsItAndCloses() => RunAlone(PlayQuickBattles);

    private static void PlayQuickBattles(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        ui.Engine.Registry.SetCombatResolveMode(GameSettings.CombatResolveMode.AlwaysFastBattle);
        FastBattleWindow dialog = ui.FastBattleWindow;
        List<string> messages = [];
        LegacyApplication.MessageHandler = messages.Add;
        List<string> failures = [];

        // A player who loses the leader is out of the game, so the leader is last.
        foreach (Casualty casualty in new[] { Casualty.Unit, Casualty.Hero, Casualty.Leader })
        {
            if (!Fight(casualty))
            {
                break;
            }

            CombatViewer viewer = (CombatViewer)MemberNames.Field(typeof(FastBattleWindow), name: "_viewer")!.GetValue(dialog)!;
            CombatLogbook logbook = viewer.Logbook;
            _ = logbook.AddRef();
            string before = BattleWindowCopies685Tests.DescribeMap(map);
            foreach (Way way in new[] { Way.Replay, Way.JumpToTheEnd, Way.JumpAround })
            {
                string label = $"{casualty}, {way}";
                if (!dialog.MainWindow.Visible)
                {
                    // The player opens the battle again from the logbook.
                    CombatEventLog log = new(null, holder: map);
                    log.SetCombatLogbook(logbook);
                    map.TriggerExecuteEventLog(log, immediate: false, done: null);
                    _ = log.Release();
                    Run(form, count: 5);
                }

                Check(label, isRight: dialog.MainWindow.Visible, text: "the window is open");
                List<string> reported = [];
                QueueMessage(map, text: "Next", reported: reported);
                try
                {
                    Watch(way);
                    Check(label, isRight: viewer.Position == viewer.EndPosition, text: $"the battle is at its end, {viewer.Position} of {viewer.EndPosition}");
                    CheckMap($"{label}, the window is open", before: before);
                    dialog.CloseButClick();
                    Run(form, count: 5);
                }
                catch (Exception error)
                {
                    failures.Add($"FAILED {label}: {error}");
                }

                CheckMap($"{label}, the window closed", before: before);
                Check(label, isRight: OpenWindows(ui) is [MessageWindow or ReceivedWindow], text: "the next window opens");
                CloseAll(form);
                Check(label, isRight: reported.SequenceEqual(["Next"]) && map.AILockCount == 0 && !map.HasPendingEventLogs, text: "the queue is free");
                Check(label, isRight: messages.Count == 0, text: $"no error [{string.Join(" | ", values: messages)}]");
                messages.Clear();
                Free(form, human: human);
            }

            _ = logbook.Release();
        }

        _ = report.AppendLine(string.Join(Environment.NewLine, values: failures));
        Assert.Empty(failures);

        bool Fight(Casualty casualty)
        {
            (ArmyHexSprite own, ArmyHexSprite enemy) = PlaceEnemies(map);
            Troop victim = BattleWindowCopies685Tests.NewVictim(map, casualty, player: enemy.Army.Player!.Value);
            Assert.True(enemy.Army.AddUnit(victim));
            for (int i = 0; i < 6; i++)
            {
                Unit unit = OneArmyPerHex682Tests.NewUnit(map, name: "Red Dragon");
                Assert.True(own.Army.AddUnit(unit));
                unit.SetMovePoints(unit.Moves);
            }

            Attack(map, attacker: own, target: enemy, selection: 255);
            for (int i = 0; i < 100 && !dialog.MainWindow.Visible; i++)
            {
                Run(form, count: 5);
                if (!dialog.MainWindow.Visible)
                {
                    // The message about the defeat of the other player comes first.
                    CloseOpenWindows(ui);
                }
            }

            // The winners move to the hex of the battle.
            Run(form, count: 60);
            Note(ui, label: $"{casualty}", report: report);
            BattleWindowCopies685Tests.AssertDied(map, victim, casualty);
            Check($"{casualty}", isRight: dialog.MainWindow.Visible, text: $"the window opens after the battle [{string.Join(" | ", values: messages)}]");
            messages.Clear();
            return dialog.MainWindow.Visible;
        }

        void Watch(Way way)
        {
            switch (way)
            {
                case Way.Replay:
                    dialog.InitialViewClick();
                    dialog.SequenceSpeedSlider.Position = 19;
                    for (int i = 0; i < 5_000 && MemberNames.Field(typeof(FastBattleWindow), name: "_phase")!.GetValue(dialog) is not 3; i++)
                    {
                        Run(form, count: 1);
                    }

                    break;
                case Way.JumpToTheEnd:
                    dialog.FinalViewClick();
                    break;
                case Way.JumpAround:
                    dialog.InitialViewClick();
                    dialog.FinalViewClick();
                    Run(form, count: 2);
                    dialog.SequencePositionSlider.Position = 1;
                    Run(form, count: 2);
                    dialog.InitialViewClick();
                    Run(form, count: 2);
                    dialog.FinalViewClick();
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(way));
            }

            Run(form, count: 3);
        }

        void CheckMap(string label, string before)
        {
            string after = BattleWindowCopies685Tests.DescribeMap(map);
            Check(label, isRight: after == before, text: $"the map is the same [{string.Join(" | ", values: after.Split('\n').Except(before.Split('\n')))}] [{string.Join(" | ", values: before.Split('\n').Except(after.Split('\n')))}]");
        }

        void Check(string label, bool isRight, string text)
        {
            if (!isRight)
            {
                failures.Add($"FAILED {label}: {text}. locks={map.AILockCount} open=[{string.Join(", ", values: OpenWindows(ui))}]");
            }
        }
    }
}
