using System.Text;

namespace Aow.Formats.Mapping;

/// <summary>One kind of a map object in the legend of a layer: a class and a number of the game set.</summary>
internal sealed class LegendEntry(CellClass cellClass, long resourceId)
{
    private const string Numerals = "0123456789abcdefghijklmnopqrstuvwxyz";
    private const int FirstLength = 2;

    // Seven digits hold every number, so two kinds of one class differ there.
    private const int LastLength = 7;

    internal CellClass Class { get; } = cellClass;

    internal long ResourceId { get; } = resourceId;

    /// <summary>The code of the kind in the rows of the layer.</summary>
    internal string Code { get; private set; } = "";

    /// <summary>
    /// Gives each kind of a layer its code: the first letter of the class and the last digits of the
    /// number, to the base 36. The kinds that share a code take one more digit until they differ. So
    /// a code follows from the kinds of the layer alone, and a new kind changes few others.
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

    // Two classes with one first letter and one number take their whole names.
    private string CodeOf(int length)
    {
        StringBuilder code = new();
        _ = length <= LastLength ? code.Append(Class.Name[0]) : code.Append([.. Class.Name.Where(char.IsAsciiLetterOrDigit)]);
        uint number = (uint)ResourceId;
        int first = code.Length;
        for (int i = 0; i < Math.Min(length, LastLength); i++)
        {
            _ = code.Insert(first, value: Numerals[(int)(number % (uint)Numerals.Length)]);
            number /= (uint)Numerals.Length;
        }

        return code.ToString();
    }
}
