#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.

using Aow.Game.AI.Groups;
using Aow.Game.Host;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.AI;

public sealed partial class AIPlayerControl
{
    // AI.pas:488. The input callback runs at the native debugger boundary.
    public bool Process(AIExecutor executor, bool tokenControlDone)
    {
        HeadlessHooks.BeforeAIPlayerProcess?.Invoke();
        // A directed input that ends the game does it inside the callback, before this test.
        // The turn stops there. The native driver stops inside that call and does not run the
        // rest of Process, and the saves are already written. The stop serves that hook. With
        // the hook clear, a terminated map still takes the busy and ready test and the phase
        // switch.
        if (HeadlessHooks.BeforeAIPlayerProcess is not null
            && GetEngine().StrategicMap.GameStatus == StrategicMapGameStatus.Terminated)
        {
            return false;
        }

        if (Player.GetBusy() || !GetEngine().StrategicMap.TokenManager.PlayerReady(Player.PlayerIndex))
        {
            return false;
        }

        bool done;
        bool endTurnFallback = false;
        switch (Phase)
        {
            case AIPlayerProcessPhase.Main:
                done = false;
                while (!done && Actions.Count != 0 && !Player.GetBusy() &&
                    GetEngine().StrategicMap.TokenManager.PlayerReady(Player.PlayerIndex))
                {
                    if (MoveExecutor.Status != AIMoveExecutorStatus.Busy)
                    {
                        while (_action is null && Actions.Count != 0)
                        {
                            AIPlayerAction firstAction = Actions.GetActions(0);
                            (bool activated, bool activateThrew) = ActivateActionInCycle(0);
                            if (!activated)
                            {
                                // A false return drops the action now at index 0, as AI.pas does. A throw drops the throwing action.
                                AIPlayerAction? droppedAction = activateThrew ? firstAction : Actions.GetActions(0);
                                bool disposeThrew = droppedAction is not null && DisposeActionInCycle(droppedAction);
                                endTurnFallback |= (activateThrew || disposeThrew) && NeedsEndTurnFallback(droppedAction);
                            }
                        }

                        if (_action is not null)
                        {
                            (done, bool processThrew) = ProcessActionInCycle(_action);
                            if (!done)
                            {
                                AIPlayerAction action = _action;
                                bool deactivateThrew = DeactivateActionInCycle();
                                bool disposeThrew = action is not null && DisposeActionInCycle(action);
                                endTurnFallback |= (processThrew || deactivateThrew || disposeThrew) && NeedsEndTurnFallback(action);
                            }
                        }
                    }
                    else
                    {
                        done = MoveExecutor.Process();
                    }

                    if (!done && executor.ProcessTimeLeft <= 0)
                    {
                        done = true;
                    }
                }

                if (endTurnFallback)
                {
                    EndTurnAfterDroppedAction();
                }

                if (Actions.Count == 0)
                {
                    SetupProcessPhase(AIPlayerProcessPhase.Loop);
                }

                return !Player.GetBusy() && GetEngine().StrategicMap.TokenManager.PlayerReady(Player.PlayerIndex);
            case AIPlayerProcessPhase.Loop:
                done = false;
                int index = 0;
                while (!done && index < Actions.Count && !Player.GetBusy() &&
                    GetEngine().StrategicMap.TokenManager.PlayerReady(Player.PlayerIndex))
                {
                    if (MoveExecutor.Status != AIMoveExecutorStatus.Busy)
                    {
                        while (_action is null && index != Actions.Count)
                        {
                            index++;
                            _actionIndex++;
                            if (_actionIndex >= Actions.Count)
                            {
                                _actionIndex = 0;
                            }

                            if (_actionIndex < Actions.Count)
                            {
                                _ = ActivateActionInCycle(_actionIndex);
                            }
                        }
                        if (_action is not null)
                        {
                            (done, _) = ProcessActionInCycle(_action);
                            if (!done)
                            {
                                _ = DeactivateActionInCycle();
                            }
                        }
                    }
                    else
                    {
                        done = MoveExecutor.Process();
                    }

                    if (!done && executor.ProcessTimeLeft <= 0)
                    {
                        done = true;
                    }
                }
                return Actions.Count != 0 && !Player.GetBusy() &&
                    GetEngine().StrategicMap.TokenManager.PlayerReady(Player.PlayerIndex);
            case AIPlayerProcessPhase.None:
            default: return false;
        }
    }

    // AI.pas:1006 catches the whole turn. The cycle catches each call into action code only, and a
    // throw there is a false return (deviations.md section 27). Executor code outside these calls
    // propagates.
    private (bool, bool Threw) CallAction(AIPlayerAction action, string member, Func<AIPlayerAction, bool> call)
    {
        try
        {
            return (call(action), Threw: false);
        }
        catch (Exception error)
        {
            ReportThrowingAction(action: action, member: member, error: error);
            return (false, Threw: true);
        }
    }

    // Both callers loop while no action is current, so the DeactivateAction call inside ActivateAction calls
    // no action code here.
    private (bool, bool Threw) ActivateActionInCycle(int index)
        => CallAction(Actions.GetActions(index), member: nameof(AIPlayerAction.Activate), call: _ => ActivateAction(index));

    private (bool, bool Threw) ProcessActionInCycle(AIPlayerAction action)
        => CallAction(action, member: nameof(AIPlayerAction.Process), call: static action => action.Process());

    // Returns whether Deactivate threw. DeactivateAction clears the current action either way.
    private bool DeactivateActionInCycle()
    {
        AIPlayerAction? action = _action;
        return action is not null
            && CallAction(action, member: nameof(AIPlayerAction.Deactivate), call: _ =>
            {
                DeactivateAction();
                return true;
            }).Threw;
    }

    // Returns whether Dispose threw. A throwing Dispose still takes the action out of the list, as the
    // base Dispose does, so the Main loop does not meet it again.
    private bool DisposeActionInCycle(AIPlayerAction action)
    {
        bool threw = CallAction(action, member: nameof(AIPlayerAction.Dispose), call: static action =>
        {
            action.Dispose();
            return true;
        }).Threw;
        if (threw && ReferenceEquals(action.Owner, Actions))
        {
            action.Owner = null;
        }

        return threw;
    }

    // A throwing action left the Main list. The turn ends directly when that action was the end turn
    // action or the list is now empty, because no later action ends it.
    private bool NeedsEndTurnFallback(AIPlayerAction? droppedAction) => droppedAction is EndTurnAIPlayerAction || Actions.Count == 0;

    private void ReportThrowingAction(AIPlayerAction action, string member, Exception error)
    {
        bool isFirst = true;
        try
        {
            isFirst = !IsReported(action);
            int playerIndex = PlayerIdExtensions.ToOriginal(Player.PlayerIndex);
            string location = action.GetType().Name + "." + member;
            if (isFirst)
            {
                HostLog.AIActionFailed(RtlHost.Logger, error: error, player: playerIndex, location: location);
                LegacyApplication.ShowMessage("AI ERROR");
            }
            else
            {
                HostLog.AIActionFailedAgain(RtlHost.Logger, error: error, player: playerIndex, location: location);
            }
        }
        catch (Exception reportError)
        {
            // A fault in the report or in its dialog stays in the cycle. The entry carries both exceptions.
            HostLog.HostError(RtlHost.Logger, error: new AggregateException(error, reportError), location: nameof(ReportThrowingAction));
        }
        finally
        {
            // Recorded after the report is attempted. A dialog that faults still reports the instance once.
            if (isFirst)
            {
                s_reportedThrows.Add(new WeakReference<AIPlayerAction>(action));
            }
        }
    }

    // A list found by reference. A table hashes the action, and that hash is an identity hash (issue 417).
    private static bool IsReported(AIPlayerAction action)
    {
        for (int i = s_reportedThrows.Count - 1; i >= 0; i--)
        {
            if (!s_reportedThrows[i].TryGetTarget(out AIPlayerAction reported))
            {
                s_reportedThrows.RemoveAt(i);
            }
            else if (ReferenceEquals(reported, action))
            {
                return true;
            }
        }

        return false;
    }

    // The fallback action leaves the control through the same wrappers as a listed action.
    private void EndTurnAfterDroppedAction()
    {
        EndTurnAIPlayerAction action = new(null)
        {
            Holder = CreationHolder(),
            Control = this,
        };
        try
        {
            _ = ProcessActionInCycle(action);
        }
        finally
        {
            _ = DisposeActionInCycle(action);
        }
    }

    private static readonly List<WeakReference<AIPlayerAction>> s_reportedThrows = [];
}
