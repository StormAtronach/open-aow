#nullable enable
using Aow.Formats;
using Aow.Formats.Json;

namespace Aow.Game.Saves;

internal static class ContentChildren
{
    public static int Count(JsonObject document, string family)
    {
        if (document["Children"] is not JsonArray children)
        {
            return 0;
        }

        int count = 0;
        foreach (JsonValue child in children.Items)
        {
            if (child is JsonObject childObject && childObject["$class"] is JsonString name && GameFiles.Schema.Find(name.Value) is { } schemaClass && schemaClass.InheritsFrom(family))
            {
                count++;
            }
        }

        return count;
    }
}
