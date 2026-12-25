// Translated from NetworkE.pas.
using Aow.Engine;

using Aow.Game.Commands;
using Aow.Game.Invariants;
using Aow.Game.Session;
using Aow.Rtl;
using static Aow.Rtl.LegacyApplication;

namespace Aow.Game.Net;

// _activeTokenControl, _prefetchTokenControl, _activeTokenControlIndex, Events, TokenControls, _tokenCounter, _round,
// _executeCount, _state, EventsExecuted, TokenControlActivating, OnSyncError, OnGetSyncValue,
// OnExecuteTokenEvent, _executing, _lockCount, SystemEvents, _holdTokenControl, TokenManager
public sealed class TokenExecutor : IDisposable
{
    internal TokenEventList Events { get; }
    internal List<TokenControl> TokenControls { get; }

    internal event EventHandler? EventsExecuted;

    internal event EventHandler? TokenControlActivating;

    private NotifyEvent<object>? _syncError;

    internal void ReportSyncError(object sender) => _syncError?.Invoke(sender);

    internal bool ChecksSync => _syncError is not null;

    internal void SetSyncErrorHandler(NotifyEvent<object>? handler) => _syncError = handler;

    private GetSyncValueEvent? _getSyncValue;

    internal void SetGetSyncValueHandler(GetSyncValueEvent? handler) => _getSyncValue = handler;

    private Action<TokenEvent>? _executeTokenEvent;

    internal void SetExecuteTokenEventHandler(Action<TokenEvent> handler) => _executeTokenEvent = handler;

    private int _lockCount;

    internal TokenEventList SystemEvents { get; }

    internal TokenManager? TokenManager { get; }

    // The six token stream events below are a port addition for the recordings of issue 343. They
    // are static, with the executor as the sender, so an executor keeps the fields of the original
    // (the construction snapshots compare them). A fault in any of the six events or the execute
    // callback is logged through HostLog.FallbackAtCallSite and the event still executes and is
    // deleted, so no subscriber stops the game through them. The invariant checker
    // (InvariantChecks.BeginTokenEvent and EndTokenEvent) is the one barrier.

    /// <summary>
    /// A token event entered a token control, the system events or the executing batch of the
    /// sending executor. An event added while <see cref="Executing"/> is true comes from the
    /// execution of another event.
    /// </summary>
    public static event EventHandler<TokenEventAddedEventArgs>? TokenEventAdded;

    /// <summary>Raised before each execution of a token event, before <see cref="Executing"/> is set.</summary>
    public static event EventHandler<TokenEventExecutingEventArgs>? TokenEventExecuting;

    /// <summary>Raised after each execution of a token event, after <see cref="Executing"/> is cleared.</summary>
    public static event EventHandler<TokenEventExecutedEventArgs>? TokenEventExecuted;

    /// <summary>
    /// An executing event validated itself and acts on the result: a move and a multiple move at
    /// their first execution (MoveT.PAS:2027 and 3309), a structure event at its first execution
    /// (Structur.PAS:3077) and a negotiation at its one execution (Diplomacy.pas:247).
    /// </summary>
    public static event EventHandler<TokenEventValidatedEventArgs>? TokenEventValidated;

    /// <summary>Raised once before each <see cref="Process"/> call begins.</summary>
    public static event EventHandler? ProcessStarting;

    /// <summary>Raised once after each <see cref="Process"/> call completes.</summary>
    public static event EventHandler? ProcessCompleted;

    internal void ReportValidated(TokenEvent tokenEvent, bool isValid)
    {
        try
        {
            TokenEventValidated?.Invoke(this, new TokenEventValidatedEventArgs { TokenEvent = tokenEvent, IsValid = isValid });
        }
        catch (Exception error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
        }
    }

    internal void ReportAdded(TokenEvent tokenEvent, TokenEventQueue queue, PlayerId? player)
    {
        try
        {
            TokenEventAdded?.Invoke(this, new TokenEventAddedEventArgs { TokenEvent = tokenEvent, Queue = queue, Player = player });
        }
        catch (Exception error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
        }
    }

    // NetworkE.pas:1429
    public ExecuteResult ExecuteTokenEvent(TokenEvent tokenEvent)
    {
        try
        {
            TokenEventExecuting?.Invoke(this, new TokenEventExecutingEventArgs { TokenEvent = tokenEvent });
        }
        catch (Exception error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
        }

        InvariantChecks.BeginTokenEvent();
        ExecuteResult result = ExecuteResult.Done;
        bool isCompleted = false;
        try
        {
            Executing = true;
            try
            {
                try
                {
                    _executeTokenEvent?.Invoke(tokenEvent);
                }
                catch (Exception error)
                {
                    HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
                }

                try
                {
                    result = tokenEvent.Execute(this);
                }
                catch (Exception error)
                {
                    HostLog.CaughtFailureAtSite(RtlHost.Logger, error: error, text: $"Exception occured during {tokenEvent.GetType().Name}");
                    ShowMessage($"Exception occured during {tokenEvent.GetType().Name}");
                    result = ExecuteResult.Done;
                }

                ExecuteCount += 1;
            }
            finally
            {
                Executing = false;
            }

            try
            {
                TokenEventExecuted?.Invoke(this, new TokenEventExecutedEventArgs { TokenEvent = tokenEvent, Result = result });
            }
            catch (Exception error)
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            }

            isCompleted = true;
        }
        finally
        {
            // An event that finished is checked against the invariants (issue 404). An event that
            // runs on in the next frame, or one that another event executes, leaves its work half done.
            InvariantChecks.EndTokenEvent(TokenManager?.Owner?.StrategicMapOrNull, tokenEvent: tokenEvent, result: result, shouldCheck: isCompleted && result != ExecuteResult.Retry);
        }

        return result;
    }

    // NetworkE.pas:1350
    public TokenExecutor(TokenManager? manager)
    {
        TokenManager = manager;
        // A construction test passes no manager.
        Events = new TokenEventList(null) { Holder = manager?.Owner };
        TokenControls = [];
        SystemEvents = new TokenEventList(null) { Holder = manager?.Owner };
    }

    // NetworkE.pas:1361
    public void Dispose()
    {
        Reset();
        Events.Dispose();
        TokenControls.Clear();
        EventsExecuted = null;
        TokenControlActivating = null;
        SystemEvents.Dispose();
    }

    // NetworkE.pas:1372
    public int GetSyncValue()
    {
        int result;
        if (_getSyncValue is not null)
        {
            _getSyncValue(out result);
        }
        else
        {
            result = 0;
        }

        return result;
    }

    // NetworkE.pas:1380
    public TokenControl GetTokenControl(PlayerId? index) => TokenControls[PlayerIdExtensions.ToOriginal(index)];

    // NetworkE.pas:1385
    public void AddTokenControl(TokenControl tokenControl) => TokenControls.Add(tokenControl);

    // NetworkE.pas:1390
    public void DeleteTokenControl(int index) => TokenControls.RemoveAt(index);

    // NetworkE.pas:1395
    public void RemoveTokenControl(TokenControl tokenControl) => TokenControls.Remove(tokenControl);

    // NetworkE.pas:1400
    public void InsertTokenControl(int index, TokenControl tokenControl) => TokenControls.Insert(index, item: tokenControl);

    // NetworkE.pas:1405
    public void Reset()
    {
        TokenControls.Clear();
        ActiveTokenControl = null;
        ActiveTokenControlIndex = -1;
        State = TokenExecutorStates.None;
        Round = 0;
        TokenCounter = 0;
    }

    /// <summary>
    /// Restores executor counters when resuming a recorded segment from a mid-game save (issue 343,
    /// step 3). Leaves the active token controls and queues untouched.
    /// </summary>
    public void RestoreCounters(int tokenCounter, int round, int executeCount)
    {
        TokenCounter = tokenCounter;
        Round = round;
        ExecuteCount = executeCount;
    }

    // NetworkE.pas:1416
    // { Numbers an event that has no token counter yet (or an old one) and queues it }
    public void PrefetchTokenEvent(TokenEvent tokenEvent)
    {
        if (State.Contains(TokenExecutorStates.Prefetching))
        {
            if (tokenEvent.TokenCounter >= TokenCounter || tokenEvent.TokenCounter == -1)
            {
                tokenEvent.TokenCounter = Events.Count + TokenCounter;
                Events.Add(tokenEvent);
            }

            ExecuteCount = 0;
        }
    }

    // NetworkE.pas:1444
    public TokenEvent? ExecutingTokenEvent => State.Contains(TokenExecutorStates.Executing) && Events.Count != 0 ? Events[0] : null;

    // NetworkE.pas:1452
    public bool InsertExecuteEvent(TokenEvent tokenEvent)
    {
        if (State.Contains(TokenExecutorStates.Executing))
        {
            Events.Add(tokenEvent);
            ReportAdded(tokenEvent, queue: TokenEventQueue.Executor, player: null);
            return true;
        }
        else
        {
            return false;
        }
    }

    // NetworkE.pas:1463
    public void Initialize(int index)
    {
        State = TokenExecutorStates.None;
        if (index < TokenControls.Count)
        {
            ActiveTokenControl = TokenControls[index];
            ActiveTokenControlIndex = index;
            Round = 0;
        }
    }

    // NetworkE.pas:1474
    public void ActivateTokenControl(int index)
    {
        ActiveTokenControl = TokenControls[index];
        ActiveTokenControl.Active = true;
        ActiveTokenControlIndex = index;
        EventHandler? handlers = TokenControlActivating;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(TokenControlActivating));
        handlers?.Invoke(this, e: EventArgs.Empty);
        if (State.Contains(TokenExecutorStates.Executing))
        {
            State |= TokenExecutorStates.TokenControlActivated;
        }
    }

    // NetworkE.pas:1485
    // { The next active token control after the current one; a wrap starts the next round }
    public void ActivateNextTokenControl()
    {
        int visitedCount = 0;
        while (true)
        {
            ActiveTokenControlIndex += 1;
            visitedCount += 1;
            if (TokenControls.Count <= ActiveTokenControlIndex)
            {
                ActiveTokenControlIndex = 0;
                Round += 1;
            }

            if (TokenControls[ActiveTokenControlIndex].Active || visitedCount > TokenControls.Count)
            {
                break;
            }
        }

        if (TokenControls[ActiveTokenControlIndex].Active)
        {
            ActivateTokenControl(ActiveTokenControlIndex);
        }
    }

    // NetworkE.pas:1503
    public void Lock() => _lockCount += 1;

    // NetworkE.pas:1508
    public void Unlock() => _lockCount -= 1;

    // NetworkE.pas:1513
    public bool Locked => _lockCount != 0;

    // NetworkE.pas:1519
    // { The system events run between the token controls' events; True while some remain }
    public bool ProcessSystemTokenEvents()
    {
        if (!State.Contains(TokenExecutorStates.Executing) && SystemEvents.Count > 0 && _lockCount == 0)
        {
            if (SystemEvents[0].TokenCounter == -1)
            {
                ExecuteCount = 0;
                SystemEvents[0].TokenCounter = TokenCounter;
            }

            ExecuteResult result = ExecuteTokenEvent(SystemEvents[0]);
            if (result is ExecuteResult.Done or ExecuteResult.DoneHalt)
            {
                SystemEvents.Delete(0);
                TokenCounter += 1;
                ExecuteCount = 0;
            }

            return SystemEvents.Count != 0;
        }
        else
        {
            return false;
        }
    }

    // NetworkE.pas:1543
    public void AddSystemEvent(TokenEvent tokenEvent)
    {
        SystemEvents.Add(tokenEvent);
        ReportAdded(tokenEvent, queue: TokenEventQueue.System, player: null);
    }

    // NetworkE.pas:1550
    // { Lets the active token control prefetch its events, executes them and activates the next token
    //   control, for at most one round of token controls }
    public void Process()
    {
        try
        {
            ProcessStarting?.Invoke(this, e: EventArgs.Empty);
        }
        catch (Exception error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
        }

        if (ActiveTokenControl is not null && !ProcessSystemTokenEvents())
        {
            int processedCount = 0;
            bool isPrefetched = true;
            ExecuteResult result = ExecuteResult.Done;
            while (_lockCount == 0 && isPrefetched && result == ExecuteResult.Done && processedCount < TokenControls.Count)
            {
                if (!State.Contains(TokenExecutorStates.Executing))
                {
                    State |= TokenExecutorStates.Prefetching;
                    Events.Clear();
                    try
                    {
                        isPrefetched = ActiveTokenControl.PrefetchTokenEvents(this);
                    }
                    finally
                    {
                        State &= ~TokenExecutorStates.Prefetching;
                    }

                    if (isPrefetched)
                    {
                        State |= TokenExecutorStates.Executing;
                        PrefetchTokenControl = ActiveTokenControl;
                        ActiveTokenControl.TokenEventsPrefetched(this, Events);
                    }
                }

                if (State.Contains(TokenExecutorStates.Executing))
                {
                    while (result == ExecuteResult.Done && Events.Count != 0)
                    {
                        result = ExecuteTokenEvent(Events[0]);
                        if (result is ExecuteResult.Done or ExecuteResult.DoneHalt)
                        {
                            Events.Delete(0);
                            TokenCounter += 1;
                            ExecuteCount = 0;
                        }
                    }

                    if (Events.Count == 0)
                    {
                        State &= ~TokenExecutorStates.Executing;
                        EventHandler? handlers = EventsExecuted;
                        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(EventsExecuted));
                        handlers?.Invoke(this, e: EventArgs.Empty);
                        if (!HoldTokenControl && !State.Contains(TokenExecutorStates.TokenControlActivated))
                        {
                            ActivateNextTokenControl();
                        }

                        State &= ~TokenExecutorStates.TokenControlActivated;
                        PrefetchTokenControl = null;
                        processedCount += 1;
                    }
                }
            }
        }

        try
        {
            ProcessCompleted?.Invoke(this, e: EventArgs.Empty);
        }
        catch (Exception error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
        }
    }

    public TokenControl? ActiveTokenControl { get; private set; }
    public TokenControl? PrefetchTokenControl { get; private set; }
    public int ActiveTokenControlIndex { get; private set; }
    public int TokenCounter { get; private set; }
    public int Round { get; private set; }
    public int ExecuteCount { get; internal set; }
    public TokenExecutorStates State { get; private set; }
    public bool HoldTokenControl { get; set; }
    public bool Executing { get; private set; }

    public delegate void GetSyncValueEvent(out int syncValue);
}
