using Aow.Game.Events;
using Aow.Game.Session;
using Aow.Rtl.Host;

namespace Aow.Game.World.Map;

/// <summary>
/// The event queue around a tactical battle (docs/specs/deviations.md section 164). The windows of the
/// queue belong to the world map, so the queue waits while the battle runs and goes on after it in the
/// same order. A window that the battle closed opens again.
/// </summary>
public sealed partial class StrategicMap
{
    private bool _isBattleHoldingEventLogs;
    private bool _isBattleHidingWindows;
    private bool _isClosing;

    // The emulation leaves the queue running, as the original does.
    private void HoldEventLogsForBattle() => _isBattleHoldingEventLogs = !GateSwitches.EmulateOriginalBugs;

    /// <summary>
    /// Hides the windows of the world map for a battle. A window that reports done here was closed by the
    /// battle and not by the player, so its log keeps its place in the queue.
    /// </summary>
    internal void HideWindowsForBattle(Action hideWindows)
    {
        _isBattleHidingWindows = _isBattleHoldingEventLogs;
        try
        {
            hideWindows();
        }
        finally
        {
            _isBattleHidingWindows = false;
        }
    }

    // The window that hands the seat back opens first. The entries that wait belong to the player it seats.
    private void QueueTurnContinues(NewTurnEventLog log)
    {
        if (!_isBattleHoldingEventLogs)
        {
            TriggerExecuteEventLog(log, immediate: false, done: ShowSeatedPlayerCallback);
            return;
        }

        // A battle that started behind a window for this turn leaves the window open, and it seats the player.
        if (_executeEventLogCallBacks.HasOpenTurn(log.TurnPlayer))
        {
            return;
        }

        _ = log.AddRef();
        _executeEventLogCallBacks.InsertFirst(new ExecuteEventLogInfo { Log = log, Done = ShowSeatedPlayerCallback, Seat = SeatedPlayer, WasSeatPlaying = IsPlaying(SeatedPlayer) });
    }

    // A map that closes during a battle opens no window.
    private void ReleaseEventLogsAfterBattle()
    {
        if (!_isBattleHoldingEventLogs || _isClosing)
        {
            return;
        }

        _isBattleHoldingEventLogs = false;
        for (int i = 0; i < _executeEventLogCallBacks.GetCount(); i++)
        {
            _executeEventLogCallBacks.GetItem(i).HasWaitedForBattle = true;
        }

        if (AILockCount == 0)
        {
            ExecuteNextEventLog();
        }
    }

    // The place of the next entry to open, or -1.
    private int FindNextEventLog()
        => _isBattleHoldingEventLogs ? _executeEventLogCallBacks.FindForBattle()
            : _executeEventLogCallBacks.GetCount() != 0 ? 0 : -1;

    private bool IsStillDue(in ExecuteEventLogInfo info)
        => !info.HasWaitedForBattle || info.Log.IsDueAfterBattle(info.Seat, hasFallen: info.WasSeatPlaying && !IsPlaying(info.Seat));

    private bool IsPlaying(PlayerId? seat) => seat is not null && Players.GetPlayers(seat).GameOverStatus == GameOverStatus.None;
}
