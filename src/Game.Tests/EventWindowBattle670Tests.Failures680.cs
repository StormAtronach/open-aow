using System.Collections;
using System.Text;
using Aow.Game.Events;
using Aow.Game.Session;
using Aow.Game.UI.Dialogs;
using Aow.Game.World.Map;
using Aow.Platform;
using Microsoft.Extensions.Logging;

namespace Aow.Game.Tests;

/// <summary>Issue 680: the failure that comes first is the one that is reported.</summary>
public sealed partial class EventWindowBattle670Tests
{
    private const string WindowFailure = "the window fails";
    private const string CallbackFailure = "the callback fails";
    private const string ReleaseFailure = "the release fails";

    [InstalledCreateFact]
    public Task AFailingCallbackDoesNotHideTheFailureBeforeIt() => RunAlone(PlayTwoFailures);

    private static void PlayTwoFailures(MainForm form, StringBuilder report)
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        PlayerId other = Computer(map);
        List<string> failures = [];

        // The exception of the window leaves the handler of the map.
        map.ExecutingEventLog += FailOnce;
        Check("a handler that lets it out", log: new MessageEventLog(null, holder: map), leaving: WindowFailure, logged: [CallbackFailure]);

        // The map control catches it. Every window that is half open closes, whatever its callback does.
        Check("half a window", log: NewHalfProposal(), leaving: null, logged: [CallbackFailure, WindowFailure]);
        Check("half a window beside the queue", log: NewHalfProposal(), leaving: null, logged: [CallbackFailure, WindowFailure], immediate: true);

        // The window reports the log done at once. The callback fails, and then the release of the log.
        Check("a log that fails to release", log: new UnreleasableLog(map), leaving: null, logged: [ReleaseFailure, CallbackFailure]);
        _ = report.AppendLine(string.Join(Environment.NewLine, values: failures));
        Assert.Empty(failures);

        void Check(string label, EventLog log, string? leaving, string[] logged, bool immediate = false)
        {
            // The map control logs a second failure of the same kind at debug level.
            TokenEventFailureTests.ErrorList errors = new(minimum: LogLevel.Debug);
            using ILoggerFactory factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(errors));
            Exception? error;
            using (RtlHost.IsolateLoggerFactory(factory))
            {
                error = Record.Exception(() => map.TriggerExecuteEventLog(log, immediate, done: static _ => throw new InvalidOperationException(CallbackFailure)));
            }

            string[] messages = [.. errors.Entries.Where(static entry => entry.Error is not null).Select(static entry => entry.Error!.Message)];
            List<string> open = OpenWindows(ui);
            string state = $"{label}: leaving=[{error?.Message}] logged=[{string.Join(", ", values: messages)}] open=[{string.Join(", ", values: open)}]";
            bool isRight = error?.Message == leaving && messages.SequenceEqual(logged) && open.All(static window => window == MessageWindow);
            CloseAll(form);
            Run(form, count: 5);
            isRight &= map.AILockCount == 0 && !map.HasPendingEventLogs;
            _ = report.AppendLine($"{(isRight ? "ok" : "WRONG")} {state} locks={map.AILockCount}");
            if (!isRight)
            {
                failures.Add($"FAILED {label}");
            }

            Free(form, human: human);
        }

        void FailOnce(object? sender, ExecuteEventLogEventArgs arguments)
        {
            map.ExecutingEventLog -= FailOnce;
            throw new InvalidOperationException(WindowFailure);
        }

        EventLog NewHalfProposal()
        {
            FailingLines lines = new(open: () =>
            {
                ui.ArmyInfoDialog.Window.Visible = true;
                ui.CityRebelDialog.RebelWindow.Visible = true;
            });
            DiplomaticAction action = new(null) { Holder = map, Source = other, Target = human, Day = map.Day, Proposal = new SendMessage { Message = lines } };

            // SetDiplomaticAction copies the action, and the copy reads the text.
            return new DiplomaticActionEventLog(null, holder: map) { Action = action };
        }
    }

    // The text of a message whose window fails while it reads the text. Two more windows open before that.
    private sealed class FailingLines(Action open) : IReadOnlyList<string>
    {
        public int Count => 1;

        public string this[int index] => throw new InvalidOperationException(WindowFailure);

        public IEnumerator<string> GetEnumerator()
        {
            open();
            throw new InvalidOperationException(WindowFailure);
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class UnreleasableLog(StrategicMap map) : MessageEventLog(null, holder: map)
    {
        public override EventView View() => EventView.Acknowledge;

        public override int Release() => throw new InvalidOperationException(ReleaseFailure);
    }
}
