using System.Globalization;
using Aow.Formats.Json;
using Aow.Formats.Tree;

namespace Aow.Formats.Mapping;

/// <summary>A picture of a level in a document: a string for each row of the map, with one character for each cell.</summary>
internal static class CellPicture
{
    internal const char Nothing = '.';
    internal const char Set = '#';

    /// <summary>A picture of the cells whose flags hold <paramref name="bit"/>, or null when no cell does.</summary>
    internal static JsonArray? Write(int[] flags, int width, int height, int bit)
        => Array.Exists(flags, cell => (cell & bit) != 0) ? Write(width, height, index => (flags[index] & bit) != 0 ? Set : Nothing) : null;

    internal static JsonArray Write(int width, int height, Func<int, char> character)
    {
        JsonArray rows = new();
        for (int y = 0; y < height; y++)
        {
            int start = y * width;
            rows.Items.Add(new JsonString(string.Create(width, state: (start, character), static (row, cells) =>
            {
                for (int x = 0; x < row.Length; x++)
                {
                    row[x] = cells.character(cells.start + x);
                }
            })));
        }

        return rows;
    }

    /// <summary>Adds <paramref name="bit"/> to the flags of the cells that a picture sets.</summary>
    internal static void Read(JsonValue value, int[] flags, int width, int height, int bit, DocumentSite site)
    {
        List<JsonValue> rows = Rows(value, height, site);
        for (int y = 0; y < height; y++)
        {
            DocumentSite at = site.At(site.Path.Item(y), element: false);
            JsonString row = rows[y] as JsonString ?? throw at.Mismatch("A row is a string.", at: rows[y]);
            if (row.Value.Length != width)
            {
                throw RowLength(row, count: row.Value.Length, width, site: at);
            }

            for (int x = 0; x < width; x++)
            {
                if (row.Value[x] == Set)
                {
                    flags[(y * width) + x] |= bit;
                }
                else if (row.Value[x] != Nothing)
                {
                    throw at.Fail(Codes.Legend, message: string.Create(CultureInfo.InvariantCulture, handler: $"Cell [{x}, {y}] is \"{row.Value[x]}\"."),
                        at: At(row, offset: x), value: row.Value[x].ToString(), constraint: $"{Set} or {Nothing}");
                }
            }
        }
    }

    /// <summary>The rows of a layer or a picture, one for each row of the map.</summary>
    internal static List<JsonValue> Rows(JsonValue value, int height, DocumentSite site)
    {
        JsonArray rows = value as JsonArray ?? throw site.Mismatch("The rows of a level are a list of strings.", at: value);
        return rows.Items.Count == height
            ? rows.Items
            : throw site.Fail(Codes.Dimensions, message: string.Create(CultureInfo.InvariantCulture, handler: $"The level has {height} rows, and the document has {rows.Items.Count}."),
                at: rows, value: rows.Items.Count.ToString(CultureInfo.InvariantCulture), constraint: string.Create(CultureInfo.InvariantCulture, handler: $"{height} rows"));
    }

    internal static ConversionException RowLength(JsonValue row, int count, int width, DocumentSite site)
        => site.Fail(Codes.Dimensions, message: string.Create(CultureInfo.InvariantCulture, handler: $"Row {site.Path.ItemIndex} has {count} cells, and the level is {width} wide."),
            at: row, value: count.ToString(CultureInfo.InvariantCulture), constraint: string.Create(CultureInfo.InvariantCulture, handler: $"{width} cells"));

    /// <summary>The place of a character of a row in the text. The quote stands before the first one.</summary>
    internal static JsonString At(JsonString row, int offset)
        => new(row.Value) { Span = row.Span.IsKnown ? new TextSpan(row.Span.Offset + 1 + offset, row.Span.Line, Column: row.Span.Column + 1 + offset) : row.Span };
}
