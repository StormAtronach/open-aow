using Aow.Formats.Json;

namespace Aow.Formats.Mapping;

/// <summary>The children of a node in a document, under the name that the class of the node gives its list.</summary>
public static class DocumentChildren
{
    /// <summary>The member of the document that holds the children of a node that states its class.</summary>
    public static string NameIn(JsonObject node)
        => node["$class"] is JsonString name && GameFiles.Schema.Find(name.Value) is { } classValue ? classValue.ListName : "Items";

    /// <summary>The children of a node that states its class, each with its path.</summary>
    public static IEnumerable<(JsonObject Child, DocumentNodePath Path)> Of(JsonObject node, DocumentNodePath path)
    {
        string name = NameIn(node);
        DocumentNodePath list = path.Member(name);
        if (node[name] is JsonObject only)
        {
            yield return (only, list);
        }
        else if (node[name] is JsonArray children)
        {
            for (int i = 0; i < children.Items.Count; i++)
            {
                if (children.Items[i] is JsonObject child)
                {
                    yield return (child, list.Item(i));
                }
            }
        }
    }
}
