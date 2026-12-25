using System.Globalization;
using Aow.Formats.Json;

namespace Aow.Formats.Tree;

/// <summary>
/// Finds the place of a refusal in the text of a document. The original backend sees the tree and
/// names only the path of a member. The path leads back to the line and the column.
/// </summary>
internal static class DocumentPlace
{
    /// <summary>Runs an action on a document. A refusal that has a path and no place gets its place.</summary>
    internal static T Locate<T>(JsonObject document, Func<T> action)
    {
        try
        {
            return action();
        }
        catch (ConversionException error) when (Find(document, error.Diagnostic) is { } place)
        {
            throw new ConversionException(error.Diagnostic with { Span = place });
        }
    }

    private static TextSpan? Find(JsonObject document, FormatDiagnostic diagnostic)
    {
        if (diagnostic.Span.IsKnown || diagnostic.Offset is not null || diagnostic.Path is not { } path)
        {
            return null;
        }

        // A path that leaves the document names a value that is absent. Its place is the last value that is there.
        JsonValue value = document;
        foreach (string step in path.Replace("[", ".[", comparisonType: StringComparison.Ordinal).Split('.'))
        {
            JsonValue? next = value switch
            {
                JsonObject parent => parent[step],
                JsonArray parent when Index(step) is int index && index < parent.Items.Count => parent.Items[index],
                _ => null,
            };
            if (next is null)
            {
                break;
            }

            value = next;
        }

        return ReferenceEquals(value, document) || !value.Span.IsKnown ? null : value.Span;
    }

    private static int? Index(string step)
        => step.StartsWith('[') && step.EndsWith(']') && int.TryParse(step.AsSpan(1, length: step.Length - 2), style: NumberStyles.None, provider: CultureInfo.InvariantCulture, result: out int index) ? index : null;
}
