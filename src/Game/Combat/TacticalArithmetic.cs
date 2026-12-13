using System.Globalization;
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

    // A message-only handler. An overflow writes one warning that names the procedure, the
    // operation and the operands, and skips the rest of its try. Every other exception calls
    // MessageBox with the dialog text and caption the original shows.
    internal static void HandleMessageOnlyCatch(Exception exception, string dialogText, string caption)
    {
        if (exception is TacticalArithmeticOverflowException)
        {
            HostLog.Warning(RtlHost.Logger, text: exception.Message);
        }
        else
        {
            _ = RtlHost.MessageBox(0, text: dialogText, caption: caption, flags: 0);
        }
    }
}
