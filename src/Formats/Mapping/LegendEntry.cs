using System.Globalization;
using System.Text;

namespace Aow.Formats.Mapping;

/// <summary>One kind of a map object in the legend of a layer: a class and a number of the game set.</summary>
internal sealed class LegendEntry(CellClass cellClass, long resourceId)
{
    private const string Numerals = "0123456789abcdefghijklmnopqrstuvwxyz";
    private const int FirstLength = 2;

    // Seven digits hold every number, so two kinds of one class differ there.
    private const int LastLength = 7;

    // Above this length the code has everything that tells two kinds apart.
    private const int CompleteLength = LastLength + 2;

    internal CellClass Class { get; } = cellClass;

    internal long ResourceId { get; } = resourceId;

    /// <summary>The code of the kind in the rows of the layer.</summary>
    internal string Code { get; private set; } = "";

    /// <summary>
    /// Gives each kind of a layer its code: the first letter of the class and the last digits of the
    /// number, to the base 36. The kinds that share a code take one more digit until they differ. So
    /// a code follows from the kinds of the layer alone, and a new kind changes few others. Two kinds
    /// that differ have different codes at <see cref="CompleteLength"/> at the latest, so this ends.
    /// </summary>
    internal static void GiveCodes(IEnumerable<LegendEntry> entries)
    {
        List<LegendEntry[]> open = [[.. entries]];
        for (int length = FirstLength; open.Count != 0; length++)
        {
            List<LegendEntry[]> shared = [];
            foreach (IGrouping<string, LegendEntry> group in open.SelectMany(kinds => kinds.GroupBy(entry => entry.CodeOf(length), comparer: StringComparer.Ordinal)))
            {
                LegendEntry[] kinds = [.. group];
                if (kinds is [{ } only])
                {
                    only.Code = group.Key;
                }
                else
                {
                    shared.Add(kinds);
                }
            }

            open = shared;
        }
    }

    // Two classes with one first letter and one number take the letters and digits of their whole
    // names. A code has nothing else, so two names can still be the same there, such as Foo.Bar and
    // FooBar. Then a name with other signs also gives the place and the number of each of them,
    // between two capital letters X. Every other code ends with a small letter or a digit.
    private string CodeOf(int length)
    {
        string letters = string.Concat(Class.Name.Where(char.IsAsciiLetterOrDigit));
        StringBuilder code = new(length >= CompleteLength ? letters : letters.Length == 0 ? "X" : length <= LastLength ? letters[..1] : letters);
        uint number = (uint)ResourceId;
        int first = code.Length;
        for (int i = 0; i < Math.Min(length, LastLength); i++)
        {
            _ = code.Insert(first, value: Numerals[(int)(number % (uint)Numerals.Length)]);
            number /= (uint)Numerals.Length;
        }

        if (length >= CompleteLength && letters.Length != Class.Name.Length)
        {
            _ = code.Append('X');
            for (int i = 0; i < Class.Name.Length; i++)
            {
                if (!char.IsAsciiLetterOrDigit(Class.Name[i]))
                {
                    _ = code.Append(CultureInfo.InvariantCulture, handler: $"{i:X4}{(int)Class.Name[i]:X4}");
                }
            }

            _ = code.Append('X');
        }

        return code.ToString();
    }
}
