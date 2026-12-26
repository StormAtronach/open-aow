
using Aow.Game.AI.Groups;
using Aow.Game.Host;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.AI;

public sealed partial class AIPlayerControl
{
    private static bool IsGroupAction(AIPlayerAction? action)
        => action is GroupControlAIPlayerAction or GroupControlLoopAIPlayerAction;

    private static bool IsStructureAction(AIPlayerAction? action)
        => action is CityAIPlayerAction or StructureAIPlayerAction or AutoProduceAIPlayerAction;

    internal static int CountDefendersSeedSteps(int beforeSeed, int afterSeed)
    {
        if (beforeSeed == afterSeed)
        {
            return 0;
        }

        uint seed = unchecked((uint)beforeSeed);
        uint target = unchecked((uint)afterSeed);
        for (int step = 1; step <= 1_024; step++)
        {
            seed = unchecked((seed * 0x0808_8405u) + 1u);
            if (seed == target)
            {
                return step;
            }
        }

        return 0;
    }

    private void ReportAIActionProcessed(bool ranGroupAction, bool ranStructureAction)
    {
        if (GetEngine().Hooks.AIActionProcessed is not { } actionProcessed || (!ranGroupAction && !ranStructureAction))
        {
            return;
        }

        try
        {
            actionProcessed(Player.PlayerIndex, ranGroupAction: ranGroupAction, ranStructureAction: ranStructureAction);
        }
        catch (Exception error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
        }
    }

    private void ReportAIActionSeedDraws(int actionKind, int draws)
    {
        if (actionKind is not (1 or 2) || draws <= 0 || GetEngine().Hooks.AIActionSeedDrawn is not { } seedDrawn)
        {
            return;
        }

        try
        {
            seedDrawn(actionKind, draws: draws);
        }
        catch (Exception error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
        }
    }

    private static int ActionKindOf(AIPlayerAction? action)
        => IsGroupAction(action) ? 1 : IsStructureAction(action) ? 2 : 0;

    private bool ProcessTrackedAction(AIPlayerAction action, StrategicMap strategicMap, bool trackActions)
    {
        if (!trackActions)
        {
            return action.Process();
        }

        int actionKind = ActionKindOf(action);
        EngineHooks hooks = GetEngine().Hooks;
        hooks.ActiveAIActionKind = actionKind;
        hooks.ActiveAIActionSeedBefore = strategicMap.DefendersSeed;
        try
        {
            return action.Process();
        }
        finally
        {
            int draws = actionKind is 1 or 2
                ? CountDefendersSeedSteps(hooks.ActiveAIActionSeedBefore, afterSeed: strategicMap.DefendersSeed)
                : 0;
            hooks.ActiveAIActionKind = 0;
            if (draws > 0)
            {
                ReportAIActionSeedDraws(actionKind, draws: draws);
            }
        }
    }

    private bool ProcessTrackedMoveExecutor(StrategicMap strategicMap, bool trackActions)
    {
        if (!trackActions)
        {
            return MoveExecutor.Process();
        }

        EngineHooks hooks = GetEngine().Hooks;
        hooks.ActiveAIActionKind = 1;
        hooks.ActiveAIActionSeedBefore = strategicMap.DefendersSeed;
        try
        {
            return MoveExecutor.Process();
        }
        finally
        {
            int draws = CountDefendersSeedSteps(hooks.ActiveAIActionSeedBefore, afterSeed: strategicMap.DefendersSeed);
            hooks.ActiveAIActionKind = 0;
            if (draws > 0)
            {
                ReportAIActionSeedDraws(1, draws: draws);
            }
        }
    }

    private bool ActivateTrackedAction(int index, StrategicMap strategicMap, bool trackActions)
    {
        if (!trackActions)
        {
            return ActivateAction(index);
        }

        int actionKind = ActionKindOf(Actions.GetActions(index));
        EngineHooks hooks = GetEngine().Hooks;
        hooks.ActiveAIActionKind = actionKind;
        hooks.ActiveAIActionSeedBefore = strategicMap.DefendersSeed;
        try
        {
            return ActivateAction(index);
        }
        finally
        {
            int draws = actionKind is 1 or 2
                ? CountDefendersSeedSteps(hooks.ActiveAIActionSeedBefore, afterSeed: strategicMap.DefendersSeed)
                : 0;
            hooks.ActiveAIActionKind = 0;
            if (draws > 0)
            {
                ReportAIActionSeedDraws(actionKind, draws: draws);
            }
        }
    }

    // AI.pas:488. The input callback runs at the native debugger boundary.
    public bool Process(AIExecutor executor, bool tokenControlDone)
    {
        EngineHooks hooks = GetEngine().Hooks;
        hooks.BeforeAIPlayerProcess?.Invoke();
        // A directed input that ends the game does it inside the callback, before this test.
        // The turn stops there. The native driver stops inside that call and does not run the
        // rest of Process, and the saves are already written. The stop serves that hook. With
        // the hook clear, a terminated map still takes the busy and ready test and the phase
        // switch.
        if (hooks.BeforeAIPlayerProcess is not null
            && GetEngine().StrategicMap.GameStatus == StrategicMapGameStatus.Terminated)
        {
            return false;
        }

        if (Player.GetBusy() || !GetEngine().StrategicMap.TokenManager.PlayerReady(Player.PlayerIndex))
        {
            return false;
        }

        bool done;
        bool needsEndTurnFallback = false;
        bool trackActions = hooks.AIActionProcessed is not null || hooks.AIActionSeedDrawn is not null;
        bool ranGroupAction = false;
        bool ranStructureAction = false;
        StrategicMap strategicMap = GetEngine().StrategicMap;
        switch (Phase)
        {
            case AIPlayerProcessPhase.Main:
                done = false;
                while (!done && Actions.Count != 0 && !Player.GetBusy() &&
                    strategicMap.TokenManager.PlayerReady(Player.PlayerIndex))
                {
                    if (MoveExecutor.Status != AIMoveExecutorStatus.Busy)
                    {
                        while (_action is null && Actions.Count != 0)
                        {
                            AIPlayerAction firstAction = Actions.GetActions(0);
                            (bool activated, bool activateThrew) = ActivateActionInCycle(0, strategicMap: strategicMap, trackActions: trackActions);
                            if (!activated)
                            {
                                // A false return drops the action now at index 0, as AI.pas does. A throw drops the throwing action.
                                AIPlayerAction? droppedAction = activateThrew ? firstAction : Actions.GetActions(0);
                                bool disposeThrew = droppedAction is not null && DisposeActionInCycle(droppedAction);
                                needsEndTurnFallback |= (activateThrew || disposeThrew) && NeedsEndTurnFallback(droppedAction);
                            }
                        }

                        if (_action is not null)
                        {
                            ranGroupAction |= IsGroupAction(_action);
                            ranStructureAction |= IsStructureAction(_action);
                            (done, bool processThrew) = ProcessActionInCycle(_action, strategicMap: strategicMap, trackActions: trackActions);
                            if (!done)
                            {
                                AIPlayerAction action = _action;
                                bool deactivateThrew = DeactivateActionInCycle();
                                bool disposeThrew = action is not null && DisposeActionInCycle(action);
                                needsEndTurnFallback |= (processThrew || deactivateThrew || disposeThrew) && NeedsEndTurnFallback(action);
                            }
                        }
                    }
                    else
                    {
                        ranGroupAction = true;
                        done = ProcessTrackedMoveExecutor(strategicMap, trackActions: trackActions);
                    }

                    if (!done && executor.ProcessTimeLeft <= 0)
                    {
                        done = true;
                    }
                }

                if (needsEndTurnFallback)
                {
                    EndTurnAfterDroppedAction();
                }

                if (Actions.Count == 0)
                {
                    SetupProcessPhase(AIPlayerProcessPhase.Loop);
                }

                ReportAIActionProcessed(ranGroupAction: ranGroupAction, ranStructureAction: ranStructureAction);
                return !Player.GetBusy() && strategicMap.TokenManager.PlayerReady(Player.PlayerIndex);
            case AIPlayerProcessPhase.Loop:
                done = false;
                int index = 0;
                while (!done && index < Actions.Count && !Player.GetBusy() &&
                    strategicMap.TokenManager.PlayerReady(Player.PlayerIndex))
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
                                _ = ActivateActionInCycle(_actionIndex, strategicMap: strategicMap, trackActions: trackActions);
                            }
                        }

                        if (_action is not null)
                        {
                            ranGroupAction |= IsGroupAction(_action);
                            ranStructureAction |= IsStructureAction(_action);
                            (done, _) = ProcessActionInCycle(_action, strategicMap: strategicMap, trackActions: trackActions);
                            if (!done)
                            {
                                _ = DeactivateActionInCycle();
                            }
                        }
                    }
                    else
                    {
                        ranGroupAction = true;
                        done = ProcessTrackedMoveExecutor(strategicMap, trackActions: trackActions);
                    }

                    if (!done && executor.ProcessTimeLeft <= 0)
                    {
                        done = true;
                    }
                }

                ReportAIActionProcessed(ranGroupAction: ranGroupAction, ranStructureAction: ranStructureAction);
                return Actions.Count != 0 && !Player.GetBusy() &&
                    strategicMap.TokenManager.PlayerReady(Player.PlayerIndex);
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
    private (bool, bool Threw) ActivateActionInCycle(int index, StrategicMap strategicMap, bool trackActions)
        => CallAction(
            Actions.GetActions(index),
            member: nameof(AIPlayerAction.Activate),
            call: _ => ActivateTrackedAction(index, strategicMap: strategicMap, trackActions: trackActions));

    private (bool, bool Threw) ProcessActionInCycle(AIPlayerAction action, StrategicMap strategicMap, bool trackActions)
        => CallAction(
            action,
            member: nameof(AIPlayerAction.Process),
            call: playerAction => ProcessTrackedAction(playerAction, strategicMap: strategicMap, trackActions: trackActions));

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
                (_reportedThrows ??= []).Add(new WeakReference<AIPlayerAction>(action));
            }
        }
    }

    // A list found by reference. A table hashes the action, and that hash is an identity hash (issue 417).
    private bool IsReported(AIPlayerAction action)
    {
        if (_reportedThrows is not { } reportedThrows)
        {
            return false;
        }

        for (int i = reportedThrows.Count - 1; i >= 0; i--)
        {
            if (!reportedThrows[i].TryGetTarget(out AIPlayerAction? reported))
            {
                reportedThrows.RemoveAt(i);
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
            _ = ProcessActionInCycle(action, strategicMap: GetEngine().StrategicMap, trackActions: false);
        }
        finally
        {
            _ = DisposeActionInCycle(action);
        }
    }

    // The actions of this control whose fault the player has seen. Null until the first fault.
    private List<WeakReference<AIPlayerAction>>? _reportedThrows;
}
