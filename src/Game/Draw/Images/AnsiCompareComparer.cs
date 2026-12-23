#nullable disable warnings
using Aow.Rtl;

namespace Aow.Game.Draw.Images;

// AnsiCompareStr equality. The soft hyphen matches NUL and U+02C6 matches ^.
internal sealed class AnsiCompareComparer : IEqualityComparer<string>
{
    internal static AnsiCompareComparer Instance { get; } = new();

    private AnsiCompareComparer()
    {
    }

    public bool Equals(string? x, string? y) => DelphiTextCompare.AnsiCompareStr(x, y) == 0;

    public int GetHashCode(string value)
    {
        HashCode hash = new();
        if (value is null)
        {
            return hash.ToHashCode();
        }

        for (int index = 0; index < value.Length; index++)
        {
            hash.Add(Collation(value[index]));
        }

        return hash.ToHashCode();
    }

    private static int Collation(char character)
    {
        if (!Cp1252.IsMapped(character))
        {
            return Cp1252.Key(character);
        }

        byte mapped = Cp1252.Byte(character);
        return mapped == 173 ? 0 : mapped == 136 ? 94 : mapped;
    }
}
