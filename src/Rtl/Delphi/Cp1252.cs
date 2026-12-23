namespace Aow.Rtl;

public static class Cp1252
{
    // This bijection is the frozen text table for the 9.7 document format.
    private static readonly char[] s_characters = MakeCharacters();
    private static readonly byte[] s_bytes = MakeBytes();
    private static readonly string[] s_texts = [.. s_characters.Select(character => new string(character, count: 1))];

    private static char[] MakeCharacters()
    {
        const string controls = "\u20ac\u0081\u201a\u0192\u201e\u2026\u2020\u2021\u02c6\u2030\u0160\u2039\u0152\u008d\u017d\u008f\u0090\u2018\u2019\u201c\u201d\u2022\u2013\u2014\u02dc\u2122\u0161\u203a\u0153\u009d\u017e\u0178";
        char[] result = new char[256];
        for (int code = 0; code < result.Length; code++)
        {
            result[code] = code is >= 128 and < 160 ? controls[code - 128] : (char)code;
        }

        return result;
    }

    private static byte[] MakeBytes()
    {
        byte[] result = new byte[char.MaxValue + 1];
        Array.Fill(result, value: (byte)'?');
        for (int code = 0; code < s_characters.Length; code++)
        {
            result[s_characters[code]] = (byte)code;
        }

        return result;
    }

    public static char Char(byte value) => s_characters[value];
    public static byte Byte(char value) => s_bytes[value];
    public static bool IsMapped(char value) => s_characters[s_bytes[value]] == value;
    public static string Text(byte value) => s_texts[value];

    public static IComparer<string> Comparer { get; } = Comparer<string>.Create(Compare);

    public static string Normalize(string? value)
    {
        value = DelphiStrings.RequireString(value);
        return string.Create(value.Length, state: value, (chars, text) =>
        {
            for (int i = 0; i < chars.Length; i++)
            {
                chars[i] = Char(Byte(text[i]));
            }
        });
    }

    internal static int Key(char value) => IsMapped(value) ? Byte(value) : 256 + value;

    public static string Decode(ReadOnlySpan<byte> value)
    {
        char[] chars = new char[value.Length];
        for (int i = 0; i < chars.Length; i++)
        {
            chars[i] = Char(value[i]);
        }

        return new string(chars);
    }

    public static byte[] Encode(string? value)
    {
        value = DelphiStrings.RequireString(value);
        byte[] result = new byte[value.Length];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = Byte(value[i]);
        }

        return result;
    }

    public static int Compare(string? left, string? right)
    {
        left = DelphiStrings.RequireString(left);
        right = DelphiStrings.RequireString(right);
        for (int i = 0; i < Math.Min(left.Length, right.Length); i++)
        {
            int difference = Key(left[i]) - Key(right[i]);
            if (difference != 0)
            {
                return difference;
            }
        }
        return left.Length - right.Length;
    }
}
