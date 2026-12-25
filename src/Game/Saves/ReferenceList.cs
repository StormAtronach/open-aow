#nullable enable
using Aow.Formats;
using Aow.Formats.Json;

namespace Aow.Game.Saves;

/// <summary>A list member whose items name identities of a domain.</summary>
public sealed class ReferenceList(string member, ReferenceDomain domain) : ContentRule
{
    public override IEnumerable<string> Members => [member];

    public override IEnumerable<FormatDiagnostic> Check(ContentScope scope, JsonObject value, DocumentNodePath path)
    {
        if (value[member] is not JsonArray items)
        {
            yield break;
        }

        for (int i = 0; i < items.Items.Count; i++)
        {
            if (items.Items[i] is JsonInteger target && !scope.Identities(domain).Contains(target.Value))
            {
                yield return Reference.Dangling(scope, target, at: path.Member(member).Item(i), domain);
            }
        }
    }
}
