using Aow.Formats;
using Aow.Formats.Json;
using Aow.Formats.Mapping;
using Aow.Formats.Schema;

namespace Aow.Game.Saves;

internal static class ContentChildren
{
    /// <summary>The number of children of a family.</summary>
    public static int Count(JsonObject document, SchemaClass? classValue, string family)
        => DocumentChildren.Of(document, classValue, path: DocumentNodePath.Root).Count(child => child.Class?.InheritsFrom(family) == true);
}
