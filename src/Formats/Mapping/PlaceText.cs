using System.Globalization;
using Aow.Formats.Json;
using Aow.Formats.Tree;

namespace Aow.Formats.Mapping;

/// <summary>
/// A place of the map in a document: <c>[x, y]</c> on the level of the object that holds it, and
/// <c>[x, y, "Underground"]</c> on another level or where the holder stands on no level. The
/// reader accepts both forms. A level without a name is its number.
/// </summary>
internal static class PlaceText
{
    private static readonly string[] s_levels = ["Surface", "Underground", "Depths"];

    /// <summary>The document form of a cell, or null when a part is negative and the value names no cell.</summary>
    internal static JsonArray? Write(int x, int y, int level, int? holderLevel)
    {
        if (x < 0 || y < 0 || level < 0)
        {
            return null;
        }

        JsonArray place = new JsonArray().Add(new JsonInteger(x)).Add(new JsonInteger(y));
        return level == holderLevel ? place : place.Add(level < s_levels.Length ? new JsonString(s_levels[level]) : new JsonInteger(level));
    }

    /// <summary>The parts of a place, each a number with its position in the text.</summary>
    internal static (JsonInteger X, JsonInteger Y, JsonInteger Level) Read(JsonValue value, DocumentSite site)
    {
        if (value is not JsonArray { Items.Count: 2 or 3 } place)
        {
            throw site.Mismatch($"{site.Property?.Name ?? "The value"} is a place: [x, y] or [x, y, \"Underground\"].", at: value);
        }

        JsonInteger Number(int index) => place.Items[index] as JsonInteger
            ?? throw site.At(site.Path.Item(index), element: true).Mismatch("A coordinate is an integer.", at: place.Items[index]);
        return (Number(0), Number(1), place.Items.Count == 2 ? new JsonInteger(site.Level ?? 0) { Span = place.Span } : Level(place.Items[2], site: site.At(site.Path.Item(2), element: true)));
    }

    private static JsonInteger Level(JsonValue value, DocumentSite site)
    {
        if (value is JsonInteger number)
        {
            return number;
        }

        int level = value is JsonString name ? Array.IndexOf(s_levels, value: name.Value) : -1;
        return level >= 0
            ? new JsonInteger(level) { Span = value.Span }
            : throw site.Fail(Codes.Type, message: "A level is Surface, Underground, Depths or a number.", at: value, value: (value as JsonString)?.Value,
                constraint: string.Create(CultureInfo.InvariantCulture, handler: $"one of {string.Join(", ", value: s_levels)}"));
    }
}
