using System.Globalization;
using System.Text;
using static Aow.Rtl.DelphiOrdinals;
using static Aow.Rtl.DelphiStrings;

namespace Aow.Rtl;

public static class DelphiFormat
{
    // SYSUTILS.PAS FormatBuf also serves exception constructors.
    public static string Format(string? format, params ReadOnlySpan<FormatArg> args)
    {
        StringBuilder result = new();
        string text = RequireString(format);
        int next = 0;
        for (int position = 0; position < text.Length; position++)
        {
            if (text[position] != '%')
            {
                _ = result.Append(text[position]);
                continue;
            }
            if (++position >= text.Length)
            {
                break;
            }

            if (text[position] == '%')
            {
                _ = result.Append('%');
                continue;
            }
            int start = position;
            int width;
            bool isLeftAligned;
            // FormatBuf's A0 loop permits another index after each colon.
            while (true)
            {
                if (position >= text.Length)
                {
                    return result.ToString();
                }

                isLeftAligned = text[position] == '-';
                if (isLeftAligned)
                {
                    position++;
                }

                width = ReadNumber(text, position: ref position, args, ref next);
                if (position >= text.Length)
                {
                    return result.ToString();
                }

                if (text[position] != ':')
                {
                    break;
                }

                next = width;
                position++;
            }
            int precision = -1;
            if (position < text.Length && text[position] == '.')
            {
                position++;
                precision = ReadNumber(text, position: ref position, args, ref next);
            }
            if (position >= text.Length)
            {
                break;
            }

            if (next < 0 || next >= args.Length)
            {
                throw new FormatException("Missing format argument");
            }

            char conversion = UpCase(text[position]);
            string formatted = args[next++] switch
            {
                int value when conversion is 'D' or 'U' or 'X' => FormatInteger(conversion, value, precision),
                string value when conversion == 'S' => Truncate(value, precision),
                char value when conversion == 'S' => value.ToString(),
                PointerArg value when conversion == 'P' => value.Value.ToString("X8", provider: CultureInfo.InvariantCulture),
                int or bool or char or double or string or object or PointerArg or null => throw Mismatch(conversion, start),
            };
            _ = result.Append(isLeftAligned ? formatted.PadRight(Math.Max(0, width)) : formatted.PadLeft(Math.Max(0, width)));
        }
        return result.ToString();
    }

    private static int ReadNumber(string text, ref int position, ReadOnlySpan<FormatArg> args, ref int next)
    {
        if (position < text.Length && text[position] == '*')
        {
            position++;
            return next < 0 || next >= args.Length ? 0 : args[next++] is int value ? value : 0;
        }
        int number = 0;
        while (position < text.Length && char.IsAsciiDigit(text[position]))
        {
            number = unchecked((number * 10) + text[position++] - '0');
        }

        return number;
    }

    private static string FormatInteger(char conversion, int value, int precision)
    {
        string formatted = conversion == 'D' ? value.ToString(CultureInfo.InvariantCulture)
            : unchecked((uint)value).ToString(conversion == 'X' ? "X" : "D", provider: CultureInfo.InvariantCulture);
        if (precision is > 0 and < 16)
        {
            formatted = formatted.StartsWith('-') ? $"-{formatted[1..].PadLeft(precision, paddingChar: '0')}" : formatted.PadLeft(precision, paddingChar: '0');
        }

        return formatted;
    }

    private static string Truncate(string value, int precision)
        => precision >= 0 && value.Length > precision ? value[..precision] : value;

    private static FormatException Mismatch(char conversion, int start) => conversion switch
    {
        'D' or 'U' or 'X' => new FormatException("Integer format argument required"),
        'S' => new FormatException("String format argument required"),
        'P' => new FormatException("Pointer format argument required"),
        _ => new FormatException($"Unsupported format at {start}"),
    };
}
