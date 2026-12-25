using Aow.Game.UI.Controls;
using Aow.Rtl.Host;

namespace Aow.Game.UI.Dialogs;

/// <summary>What the dialogs that show event logs share.</summary>
internal static class EventWindows
{
    /// <summary>
    /// Closes the window of a dialog that gets a log while it still holds another one, as if the player closed it.
    /// The first log is then reported done and the queue goes on (docs/specs/deviations.md section 168). The
    /// original overwrites the callback of the first log.
    /// </summary>
    /// <param name="window">The window of the dialog.</param>
    /// <param name="holdsLog">Whether the dialog holds a log that it did not report.</param>
    /// <param name="finish">Reports the log. The window does it when it hides, unless it was hidden already.</param>
    public static void CloseForNextLog(WindowControl window, Func<bool> holdsLog, Action finish)
    {
        if (GateSwitches.EmulateOriginalBugs || !holdsLog())
        {
            return;
        }

        window.Visible = false;
        if (holdsLog())
        {
            finish();
        }
    }
}
