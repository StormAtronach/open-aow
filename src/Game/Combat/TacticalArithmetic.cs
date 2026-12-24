using System.Globalization;
using System.Runtime.CompilerServices;
using Aow.Game.Draw;
using Aow.Rtl;

namespace Aow.Game.Combat;

// A checked site in a {$Q+} procedure. The message names the procedure, the operation and the
// operands so a message-only handler can log them in place of the original dialog.
internal sealed class TacticalArithmeticOverflowException(string procedure, string operation, int left, int right)
    : OverflowException(procedure + " " + operation + " " + left.ToString(CultureInfo.InvariantCulture) + " " + right.ToString(CultureInfo.InvariantCulture));

// Checked add, subtract and multiply for the tactical rules procedures.
// A memory destination is stored with the wrapped value before the exception leaves, matching
// the original store that precedes @IntOver.
internal static class TacticalArithmetic
{
    public static int Multiply(int left, int right, string procedure)
    {
        try
        {
            return checked(left * right);
        }
        catch (OverflowException)
        {
            throw new TacticalArithmeticOverflowException(procedure, operation: "mul", left: left, right: right);
        }
    }

    public static int Add(int left, int right, string procedure)
    {
        try
        {
            return checked(left + right);
        }
        catch (OverflowException)
        {
            throw new TacticalArithmeticOverflowException(procedure, operation: "add", left: left, right: right);
        }
    }

    public static int Subtract(int left, int right, string procedure)
    {
        try
        {
            return checked(left - right);
        }
        catch (OverflowException)
        {
            throw new TacticalArithmeticOverflowException(procedure, operation: "sub", left: left, right: right);
        }
    }

    public static void AddTo(ref int destination, int amount, string procedure)
    {
        int left = destination;
        destination = unchecked(left + amount);
        try
        {
            _ = checked(left + amount);
        }
        catch (OverflowException)
        {
            throw new TacticalArithmeticOverflowException(procedure, operation: "add", left: left, right: amount);
        }
    }

    public static void SubtractFrom(ref int destination, int amount, string procedure)
    {
        int left = destination;
        destination = unchecked(left - amount);
        try
        {
            _ = checked(left - amount);
        }
        catch (OverflowException)
        {
            throw new TacticalArithmeticOverflowException(procedure, operation: "sub", left: left, right: amount);
        }
    }

    // Delphi Abs on an Integer compiles to cdq, xor and sub with no overflow check, even in a
    // {$Q+} unit, so the minimum value comes back unchanged. Math.Abs throws on that value.
    public static int Abs(int value) => value == int.MinValue ? int.MinValue : Math.Abs(value);

    // A Smallint lives in a word. The add writes that word, then jno raises when the signed
    // sum leaves -32768..32767. The caller stores the wrapped word before this check.
    public static int WrappedInt16Add(int left, int amount)
        => unchecked((short)(unchecked((short)left) + amount));

    public static void AddInt16(int left, int amount, string procedure)
    {
        int signed = unchecked((short)left);
        long sum = (long)signed + amount;
        if (sum is > short.MaxValue or < short.MinValue)
        {
            throw new TacticalArithmeticOverflowException(procedure, operation: "add", left: signed, right: amount);
        }
    }

    // A Word lives in an int. The add writes that word, then jae raises when the unsigned
    // sum leaves 0..65535. The caller stores the wrapped word before this check.
    public static int WrappedUInt16Add(int left, int amount)
        => unchecked((ushort)(unchecked((ushort)left) + amount));

    public static void AddUInt16(int left, int amount, string procedure)
    {
        int word = unchecked((ushort)left);
        long sum = (long)word + amount;
        if (sum is > ushort.MaxValue or < 0)
        {
            throw new TacticalArithmeticOverflowException(procedure, operation: "add", left: word, right: amount);
        }
    }

    // A message-only handler. An overflow writes one warning that names the procedure, the
    // operation and the operands, and skips the rest of its try. It does not build the dialog.
    // Every other exception logs the first failure of this call site at error and a repeat of the
    // same exception type at debug, and still calls MessageBox with the dialog text and caption
    // the original shows. The text is built here, so a throw while formatting it cannot replace
    // the exception already in hand.
    internal static void HandleMessageOnlyCatch(Exception exception, Func<string> dialogText, Func<string> caption, [CallerFilePath] string path = "", [CallerLineNumber] int line = 0)
    {
        if (exception is TacticalArithmeticOverflowException)
        {
            HostLog.Warning(RtlHost.Logger, text: exception.Message);
            return;
        }

        string site = path + ":" + line.ToString(CultureInfo.InvariantCulture);
        string text;
        string captionText;
        try
        {
            text = dialogText();
            captionText = caption();
        }
        catch (Exception formatError)
        {
            HostLog.CaughtFailureAtSite(RtlHost.Logger, error: exception, text: "Error - TCAI", site: site);
            HostLog.CaughtFailureAgain(RtlHost.Logger, error: formatError, text: "Error - TCAI");
            return;
        }

        HostLog.CaughtFailureAtSite(RtlHost.Logger, error: exception, text: text, site: site);
        try
        {
            _ = RtlHost.MessageBox(0, text: text, caption: captionText, flags: 0);
        }
        catch (Exception dialogError)
        {
            HostLog.CaughtFailureAgain(RtlHost.Logger, error: dialogError, text: text);
        }
    }

    // A token state that throws. An overflow keeps the pass C warning and the caller retries.
    // Every other exception is logged at error and the original dialog is shown once for this
    // call. The text is built here, so a throw while formatting it cannot replace the exception
    // already in hand. A later catch in the same call logs at debug and shows no second dialog.
    // Token failures are not site-guarded. The token ends, so the same call does not re-enter.
    internal static bool EndTokenOnFailure(Exception exception, Func<string> dialogText, Func<string> caption, ref bool reported)
    {
        if (exception is TacticalArithmeticOverflowException)
        {
            HostLog.Warning(RtlHost.Logger, text: exception.Message);
            return false;
        }

        ReportFailureOnce(exception, dialogText, caption, fallbackText: "Error during Token", reported: ref reported);
        return true;
    }

    // The report of a step that ends on its failure: a combat token and the turn of the battle AI. The
    // first failure logs at error and shows the original dialog. A later one logs at debug.
    internal static void ReportFailureOnce(Exception exception, Func<string> dialogText, Func<string> caption, string fallbackText, ref bool reported)
    {
        if (reported)
        {
            HostLog.CaughtFailureAgain(RtlHost.Logger, error: exception, text: SafeText(dialogText, fallbackText));
            return;
        }

        reported = true;
        string text;
        string captionText;
        try
        {
            text = dialogText();
            captionText = caption();
        }
        catch (Exception formatError)
        {
            HostLog.CaughtFailure(RtlHost.Logger, error: exception, text: fallbackText);
            HostLog.CaughtFailureAgain(RtlHost.Logger, error: formatError, text: fallbackText);
            return;
        }

        HostLog.CaughtFailure(RtlHost.Logger, error: exception, text: text);
        try
        {
            _ = RtlHost.MessageBox(0, text: text, caption: captionText, flags: 0);
        }
        catch (Exception dialogError)
        {
            HostLog.CaughtFailureAgain(RtlHost.Logger, error: dialogError, text: text);
        }
    }

    private static string SafeText(Func<string> dialogText, string fallbackText)
    {
        try
        {
            return dialogText();
        }
        catch (Exception formatError)
        {
            HostLog.CaughtFailureAgain(RtlHost.Logger, error: formatError, text: fallbackText);
            return fallbackText;
        }
    }

    // The normal end keeps the original gate. An enabled unit runs the caller's cleanup and a
    // disabled unit skips it. A throw from GetEnabled on the normal end leaves. On the failure
    // end that throw clears both selection fields, stores the last hex, then unselects. The
    // store runs before Unselect. A throw from the store, including an empty player list, leaves
    // Unselect uncalled. A throw from Unselect leaves the last hex already stored and both
    // selection fields already clear. RunStep logs that Unselect exception. The caller then
    // skips its body.
    internal static bool ReadEnabled(TacticalBattleUnit? unit, bool failureEnd)
    {
        if (unit is null)
        {
            return false;
        }

        bool enabled;
        try
        {
            enabled = unit.GetEnabled();
        }
        catch (Exception error)
        {
            if (!failureEnd)
            {
                throw;
            }

            HostLog.CaughtFailureAgain(RtlHost.Logger, error: error, text: "Error during Token");
            TacticalBattleUnitHexSprite? sprite = unit.UnitHexSpriteOrNull;
            if (sprite is not null)
            {
                sprite.SelectedAbility = -1;
                sprite.SelectedSpell = -1;
                CombatMap? combatMap = unit.FindEngine()?.CombatMapOrNull;
                if (combatMap is not null && unit.CombatPlayer == combatMap.CurrentCombatPlayer)
                {
                    TacticalBattlePlayer player = combatMap.Players.GetPlayers(combatMap.CurrentCombatPlayer);
                    player.LastX = sprite.HexX;
                    player.LastY = sprite.HexY;
                }

                sprite.Unselect();
            }

            return false;
        }

        return enabled;
    }
}
