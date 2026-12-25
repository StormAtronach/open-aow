// Port addition (issue 624, docs/specs/deviations.md section 210).
using Aow.Game.Net;
using Aow.Game.Session;

namespace Aow.Game.World.Map;

public sealed partial class StrategicMap
{
    /// <summary>The question for the kind of a battle that a network game waits for. A map has at most one.</summary>
    private CombatRequest? _combatRequest;

    /// <summary>
    /// Stops the turn timer and the computer players until <paramref name="decidingPlayer"/> answers. A second
    /// request takes the place of the first one, so one close starts both again.
    /// </summary>
    internal void OpenCombatRequest(PlayerId? decidingPlayer, PlayerId? attackingPlayer)
    {
        if (_combatRequest is null)
        {
            DisableTurnTimer();
            AIExecutor.Lock();
        }

        _combatRequest = new CombatRequest(decidingPlayer, attackingPlayer);
        TokenExecutor executor = TokenManager.TokenExecutor;
        executor.HoldTokenControl = true;
        executor.ActivateTokenControl(PlayerIdExtensions.ToOriginal(decidingPlayer));
    }

    /// <summary>Lets the game go on after the open request. Without an open request it does nothing.</summary>
    internal void CloseCombatRequest(bool isBattleWanted)
    {
        if (_combatRequest is not { } request)
        {
            return;
        }

        _combatRequest = null;
        TokenExecutor executor = TokenManager.TokenExecutor;
        if (PlayMode == PlayMode.Simultaneous)
        {
            executor.HoldTokenControl = false;
        }

        AIExecutor.Unlock();
        // In classic turns only the player of the turn gives orders. The other mode goes round all players again.
        if (isBattleWanted || PlayMode == PlayMode.Turn)
        {
            executor.ActivateTokenControl(PlayerIdExtensions.ToOriginal(request.AttackingPlayer));
        }

        EnableTurnTimer();
    }

    /// <summary>Closes the request that waits for a player who does not answer any more.</summary>
    internal void CancelCombatRequestOf(PlayerId? player)
    {
        if (_combatRequest is { } request && request.DecidingPlayer == player)
        {
            CloseCombatRequest(isBattleWanted: false);
        }
    }

    private readonly record struct CombatRequest(PlayerId? DecidingPlayer, PlayerId? AttackingPlayer);
}
