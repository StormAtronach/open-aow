using System.Globalization;
using static Aow.Rtl.DelphiOrdinals;
using static Aow.Rtl.DelphiStrings;

namespace Aow.Rtl;

public static class DelphiConversions
{
    // SYSUTILS.PAS IntToHex uses FormatBuf, which ignores precision outside 0..15.
    public static string IntToHex(int value, int digits) => ((uint)value).ToString("X", provider: CultureInfo.InvariantCulture).PadLeft(digits is > 0 and < 16 ? digits : 0, paddingChar: '0');

    public static int StrToInt(string? value) => TryInteger(value, out int result) ? result
        : throw new FormatException($"'{value}' is not a valid integer value");

    public static int StrToIntDef(string? value, int fallback) => TryInteger(value, out int result) ? result : fallback;

    // SYSTEM.PAS _ValLong stops at the first zero and accepts only leading spaces.
    private static bool TryInteger(string? text, out int result)
    {
        text = RequireString(text);
        result = 0;
        int position = 0;
        char At(int index) => index < text.Length ? text[index] : '\0';
        while (At(position) == ' ')
        {
            position++;
        }

        bool isNegative = At(position) == '-';
        bool isSigned = isNegative || At(position) == '+';
        if (isSigned)
        {
            position++;
        }

        bool isHex = At(position) == '$';
        if (isHex && isSigned)
        {
            return false;
        }

        if (isHex)
        {
            position++;
        }

        int start = position;
        ulong magnitude = 0;
        for (; At(position) != 0; position++)
        {
            char character = UpCase(At(position));
            int digit = character is >= '0' and <= '9' ? character - '0' : character is >= 'A' and <= 'F' ? character - 'A' + 10 : -1;
            int radix = isHex ? 16 : 10;
            if (digit < 0 || digit >= radix)
            {
                return false;
            }

            magnitude = (magnitude * (uint)radix) + (uint)digit;
            if (magnitude > (isHex ? uint.MaxValue : int.MaxValue))
            {
                return false;
            }
        }
        if (position == start)
        {
            return false;
        }

        result = unchecked((int)(uint)magnitude);
        if (isNegative)
        {
            result = unchecked(-result);
        }

        return true;
    }
}
