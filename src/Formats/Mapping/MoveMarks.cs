using System.Collections.Frozen;
using System.Globalization;
using Aow.Formats.Json;
using Aow.Formats.Tree;

namespace Aow.Formats.Mapping;

/// <summary>
/// The three move marks that an object of a class sets on the cells it covers. They tell a move that
/// it has to ask the objects of the cell. The game clears them and sets them again when it loads a
/// map (<c>MapField.UpdateMapField</c>), so the document leaves them out. A mark that the objects do
/// not give is residue of the level.
/// </summary>
internal sealed class MoveMarks
{
    /// <summary>The bits of a mark in <c>MapField.FieldFlags</c> stand above this one.</summary>
    internal const int Shift = 13;

    private static readonly string[] s_names = ["MoveOver", "MoveOn", "MoveExclusive"];

    private readonly int[] _hexes;
    private readonly FrozenDictionary<long, int[]> _hexesByKind;

    private MoveMarks(int marks, int[] hexes, FrozenDictionary<long, int[]> hexesByKind)
    {
        Marks = marks;
        _hexes = hexes;
        _hexesByKind = hexesByKind;
    }

    /// <summary>The marks as a number: 1 for a move over the cell, 2 for a move onto it and 4 for a move with rules of its own.</summary>
    internal int Marks { get; }

    internal static MoveMarks? Parse(JsonValue? source, string path)
    {
        if (source is null)
        {
            return null;
        }

        JsonObject facts = source as JsonObject ?? throw new InvalidOperationException($"{path} moveMarks is an object.");
        int marks = 0;
        foreach (JsonString name in Items(facts["marks"]).Cast<JsonString>())
        {
            int bit = Array.IndexOf(s_names, value: name.Value);
            marks |= bit >= 0 ? 1 << bit : throw new InvalidOperationException($"{path} has the unknown move mark {name.Value}.");
        }

        IEnumerable<JsonMember> kinds = (facts["kinds"] as JsonObject)?.Members ?? [];
        return new MoveMarks(marks, hexes: HexNumbers(facts["hexes"]), hexesByKind: kinds.ToFrozenDictionary(static kind => long.Parse(kind.Name, provider: CultureInfo.InvariantCulture), static kind => HexNumbers(kind.Value)));

        static List<JsonValue> Items(JsonValue? value) => (value as JsonArray)?.Items ?? [];

        static int[] HexNumbers(JsonValue? value) => [.. Items(value).Cast<JsonInteger>().Select(static hexNumber => (int)hexNumber.Value)];
    }

    /// <summary>The hexes that an object of a kind covers, counted from its own cell.</summary>
    internal int[] Hexes(long kind) => _hexesByKind.GetValueOrDefault(kind, defaultValue: _hexes);
}

/// <summary>The move marks that the objects of a level give its cells.</summary>
internal sealed class CellMarks(CellClasses classes, int width, int height)
{
    private readonly int[] _marks = new int[width * height];

    internal int this[int index] => _marks[index];

    internal void Add(TreeValue sprite, int x, int y)
    {
        if (sprite is ObjectNode { ClassName: { } className } node && classes.Get(className) is { Marks: not null } cellClass)
        {
            Add(cellClass, kind: node.Find(CellClass.Kind) is IntegerNode number ? number.Value : 0, x, y);
        }
    }

    internal void Add(CellClass cellClass, long kind, int x, int y)
    {
        if (cellClass.Marks is not { } marks)
        {
            return;
        }

        foreach (int hexNumber in marks.Hexes(kind))
        {
            (int cellX, int cellY) = Footprint.Cell(x, y, hexNumber);
            if (cellX >= 0 && cellY >= 0 && cellX < width && cellY < height)
            {
                _marks[(cellY * width) + cellX] |= marks.Marks;
            }
        }
    }
}

/// <summary>The hexes of a footprint, counted from the center in rings (<c>HexGeometry.CenterHexNumberToHex</c>).</summary>
internal static class Footprint
{
    // The steps from a hex in an even column. From an odd column a step into an even one goes one row further down.
    private static readonly (int X, int Y)[] s_steps =
    [
        (0, 0),
        (0, -1), (1, -1), (1, 0), (0, 1), (-1, 0), (-1, -1),
        (0, -2), (1, -2), (2, -1), (2, 0), (2, 1), (1, 1), (0, 2), (-1, 1), (-2, 1), (-2, 0), (-2, -1), (-1, -2),
    ];

    internal static (int X, int Y) Cell(int x, int y, int hexNumber)
    {
        (int stepX, int stepY) = s_steps[hexNumber];
        return (x + stepX, y + stepY + (x & stepX & 1));
    }
}
