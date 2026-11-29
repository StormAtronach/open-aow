namespace Aow.Game.Recording;

/// <summary>
/// How <see cref="TokenInjector"/> replays a recorded stream (issue 343, step 2).
/// </summary>
public enum TokenReplayMode
{
    /// <summary>
    /// AI execution is suppressed for every seat and every recorded input event is injected, with
    /// <c>outsideStream</c> host actions re-run at their recorded places.
    /// </summary>
    Injected = 0,

    /// <summary>
    /// AI stays on for CPU seats. Only recorded human and host inputs are injected and
    /// <c>outsideStream</c> host actions re-run, while the live AI produces its own actions.
    /// </summary>
    LiveAI = 1,
}
