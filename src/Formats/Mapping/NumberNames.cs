using System.Globalization;
using Aow.Formats.Json;
using Aow.Formats.Tree;

namespace Aow.Formats.Mapping;

/// <summary>The names that the document has for the numbers of a member, from 0 up.</summary>
internal sealed class NumberNames(string[] names)
{
    internal JsonValue Write(JsonValue number, DocumentSite site)
        => number is JsonInteger { Value: var value } && value >= 0 && value < names.Length
            ? new JsonString(names[value])
            : throw site.Fail(Codes.Range, message: $"{site.Property?.Name} is a number without a name.", value: (number as JsonInteger)?.Value.ToString(CultureInfo.InvariantCulture), constraint: $"0 to {names.Length - 1}");

    internal JsonValue Read(JsonValue value, DocumentSite site)
    {
        int number = value is JsonString name ? Array.IndexOf(names, value: name.Value) : -1;
        return number >= 0
            ? new JsonInteger(number) { Span = value.Span }
            : throw site.Fail(Codes.Type, message: $"{site.OwnerClass?.DocumentName(site.Property!)} is one of its names.", at: value, value: (value as JsonString)?.Value ?? value.KindName, constraint: $"one of {string.Join(", ", value: names)}");
    }
}
