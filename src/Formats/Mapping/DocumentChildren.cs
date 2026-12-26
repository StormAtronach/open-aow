using Aow.Formats.Json;
using Aow.Formats.Schema;

namespace Aow.Formats.Mapping;

/// <summary>The children of a node in a document, under the name that the class of the node gives its list.</summary>
public static class DocumentChildren
{
    /// <summary>The class of an object, which is <paramref name="givenClass"/> when it states none.</summary>
    public static SchemaClass? ClassOf(JsonObject node, SchemaClass? givenClass)
        => node["$class"] is JsonString name ? GameFiles.Schema.Find(name.Value) : givenClass;

    /// <summary>The member of the document that holds the children of a node of a class.</summary>
    public static string NameIn(SchemaClass? classValue) => classValue?.ListName ?? "Items";

    /// <summary>The children of a node, each with its class and its path. A child that states no class has the one that the class of the node gives.</summary>
    public static IEnumerable<(JsonObject Child, SchemaClass? Class, DocumentNodePath Path)> Of(JsonObject node, SchemaClass? classValue, DocumentNodePath path)
    {
        SchemaClass? childClass = classValue?.ChildClass is { } given ? GameFiles.Schema.Find(given) : null;
        string name = NameIn(classValue);
        DocumentNodePath list = path.Member(name);
        IEnumerable<(JsonValue Value, DocumentNodePath Path)> children = node[name] switch
        {
            JsonObject table when classValue!.Slots is NamedSlots => table.Members.Select(member => (member.Value, list.Member(member.Name))),
            JsonObject only => [(only, list)],
            JsonArray items => items.Items.Select((item, i) => (item, list.Item(i))),
            _ => [],
        };
        foreach ((JsonValue value, DocumentNodePath childPath) in children)
        {
            if (value is JsonObject child)
            {
                yield return (child, ClassOf(child, givenClass: childClass), childPath);
            }
        }
    }
}
