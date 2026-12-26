using Aow.Formats;
using Aow.Formats.Json;
using Aow.Formats.Mapping;
using Aow.Formats.Schema;

namespace Aow.Game.Saves;

/// <summary>
/// Walks a document and applies the rules registered for each object's class and its
/// ancestors. Objects without $class have their class fixed by schema context and carry no
/// mapped rules in version 1, apart from a root whose profile fixes its class.
/// </summary>
internal sealed class GameContentValidator : IDocumentValidator
{
    public string Name => "unit-content";

    public IEnumerable<FormatDiagnostic> Validate(ValidationContext context)
    {
        JsonObject root = context.Root;
        ContentScope scope = new(context, root, rootPath: DocumentNodePath.Root);
        List<FormatDiagnostic> findings = [];
        SchemaClass? rootClass = root["$class"] is JsonString name ? GameFiles.Schema.Find(name.Value) : GameFiles.Schema.Find(context.Profile.RootFamily);
        Visit(scope, value: root, schemaClass: rootClass, path: DocumentNodePath.Root, findings);
        return findings;
    }

    private static void Visit(ContentScope scope, JsonValue value, SchemaClass? schemaClass, DocumentNodePath path, List<FormatDiagnostic> findings)
    {
        switch (value)
        {
            case JsonObject objectValue:
                // A nested document (a campaign's Map) is a map of its own: its references
                // resolve inside its root.
                if (objectValue["$container"] is JsonObject && objectValue["root"] is JsonObject nested && objectValue["$class"] is null)
                {
                    Visit(new ContentScope(scope.Context, root: nested, rootPath: path.Member("root")), value: nested, schemaClass: null, path: path.Member("root"), findings);
                    break;
                }
                if (objectValue["$class"] is JsonString name)
                {
                    schemaClass = GameFiles.Schema.Find(name.Value);
                }

                for (SchemaClass? ancestorClass = schemaClass; ancestorClass is not null; ancestorClass = ancestorClass.Parent)
                {
                    if (FormatMapping.All.TryGetValue(ancestorClass.Name, out ContentRule[]? rules))
                    {
                        foreach (ContentRule rule in rules)
                        {
                            findings.AddRange(rule.Check(scope, value: objectValue, path));
                        }
                    }
                }

                // A level holds nothing but its cells. The rules do not look at each of them.
                if (schemaClass?.HoldsCells == true)
                {
                    break;
                }

                // The list of a node can give the class of its children.
                string children = DocumentChildren.NameIn(schemaClass);
                foreach ((JsonObject child, SchemaClass? childClass, DocumentNodePath childPath) in DocumentChildren.Of(objectValue, classValue: schemaClass, path))
                {
                    Visit(scope, value: child, schemaClass: childClass, path: childPath, findings);
                }

                foreach (JsonMember member in objectValue.Members)
                {
                    if (member.Value is JsonObject or JsonArray && member.Name != children)
                    {
                        Visit(scope, member.Value, schemaClass: null, path: path.Member(member.Name), findings);
                    }
                }

                break;
            case JsonArray array:
                for (int i = 0; i < array.Items.Count; i++)
                {
                    if (array.Items[i] is JsonObject or JsonArray)
                    {
                        Visit(scope, value: array.Items[i], schemaClass: null, path: path.Item(i), findings);
                    }
                }

                break;
            default:
                break;
        }
    }
}
