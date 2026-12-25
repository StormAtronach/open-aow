#nullable enable
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Formats.Mapping;

namespace Aow.Game.Saves;

internal static class ContentChildren
{
    public static int Count(JsonObject document, string family) => Of(document, path: DocumentNodePath.Root, family).Count();

    /// <summary>The children of a family, each with its path.</summary>
    public static IEnumerable<(JsonObject Child, DocumentNodePath Path)> Of(JsonObject document, DocumentNodePath path, string family)
        => DocumentChildren.Of(document, path).Where(child => child.Child["$class"] is JsonString name && GameFiles.Schema.Find(name.Value) is { } schemaClass && schemaClass.InheritsFrom(family));
}
