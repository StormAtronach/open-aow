using static Aow.Rtl.DelphiOrdinals;
using static Aow.Rtl.DelphiStrings;

namespace Aow.Rtl;

public static class DelphiTextCompare
{
    private static string Map(string? value, Func<char, char> map)
    {
        value = RequireString(value);
        return string.Create(value.Length, state: (value, map), (chars, state) =>
        {
            for (int i = 0; i < chars.Length; i++)
            {
                chars[i] = state.map(state.value[i]);
            }
        });
    }

    public static string UpperCase(string? value) => Map(value, map: UpCase);
    public static string LowerCase(string? value) => Map(value, character => character is >= 'A' and <= 'Z' ? (char)(character + 32) : character);
    public static string AnsiLowerCase(string? value) => Map(value, character => Cp1252.IsMapped(character) ? Cp1252.Char(Fold1252(Cp1252.Byte(character))) : character);

    public static string AnsiUpperCase(string? value) => Map(value, character => Cp1252.IsMapped(character) ? Cp1252.Char(Cp1252.Byte(character) switch
    {
        (>= 97 and <= 122) or (>= 224 and <= 246) or (>= 248 and <= 254) => (byte)(Cp1252.Byte(character) - 32),
        154 => 138,
        156 => 140,
        158 => 142,
        255 => 159,
        byte code => code
    }) : character);

    private static int CompareBytes(string? left, string? right, Func<byte, byte> map)
    {
        left = RequireString(left);
        right = RequireString(right);
        for (int i = 0; i < Math.Min(left.Length, right.Length); i++)
        {
            int Key(char character) => Cp1252.IsMapped(character) ? map(Cp1252.Byte(character)) : Cp1252.Key(character);
            int difference = Key(left[i]) - Key(right[i]);
            if (difference != 0)
            {
                return difference;
            }
        }
        return left.Length - right.Length;
    }

    public static int CompareStr(string? left, string? right) => Cp1252.Compare(left, right);
    public static int CompareText(string? a, string? b) => CompareBytes(a, b, map: UpCase);
    public static int AnsiCompareStr(string? left, string? right) => CompareBytes(left, right, map: CollationByte);
    public static int AnsiCompareText(string? left, string? right) => CompareBytes(left, right, code => CollationByte(Fold1252(code)));

    internal static byte Fold1252(byte code) => code switch
    {
        (>= 65 and <= 90) or (>= 192 and <= 214) or (>= 216 and <= 222) => (byte)(code + 32),
        138 => 154,
        140 => 156,
        142 => 158,
        159 => 255,
        _ => code
    };

    private static byte CollationByte(byte code) => code switch { 173 => 0, 136 => 94, _ => code };
}
