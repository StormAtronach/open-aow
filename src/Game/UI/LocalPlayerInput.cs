using System.Globalization;
using System.Runtime.CompilerServices;
using Aow.Game.Combat;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.UI.Dialogs;
using Aow.Rtl;

namespace Aow.Game.UI;

// The input of the player at this machine. It reads the dialog modules at call time, so the
// host installs it on the engine before the dialogs load.
public sealed class LocalPlayerInput(Func<UIContext?> ui) : IPlayerInput
{
    private UIContext UI => ui() ?? throw new InvalidOperationException("No UI context is loaded for a spell choice.");

    private static void ShowMessageLogged(string text, Exception? error = null, [CallerFilePath] string path = "", [CallerLineNumber] int line = 0)
    {
        if (error is null)
        {
            HostLog.CatchDialogAtCallSite(RtlHost.Logger, text: text);
        }
        else
        {
            HostLog.CaughtFailureAtSite(RtlHost.Logger, error: error, text: text, site: path + ":" + line.ToString(CultureInfo.InvariantCulture));
        }

        LegacyApplication.ShowMessage(text);
    }

    // The call hands the caster to this input. A dialog that keeps the caster takes its own
    // reference, and this input releases the handed reference when the dialog opens.
    public void ChooseSpellTargets(SpellCaster caster)
    {
        try
        {
            UIContext context = UI;
            try
            {
                context.MapEvents.OpenSpellDialog(caster);
            }
            catch (Exception error)
            {
                ShowMessageLogged("Exception occurred during OnCastSpell event (TAoWMapControl)", error: error);
            }
        }
        finally
        {
            _ = caster.Release();
        }
    }

    public void ChooseCombatSpellTarget(CombatSpellCaster caster)
    {
        try
        {
            UIContext context = UI;
            try
            {
                context.CombatMapEvents.CombatMapCastSpell(caster);
            }
            catch (Exception error)
            {
                ShowMessageLogged("Exception occurred during OnCastSpell event (TAoWCombatMapControl)", error: error);
            }
        }
        finally
        {
            _ = caster.Release();
        }
    }
}
