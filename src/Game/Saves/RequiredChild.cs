using Aow.Formats;
using Aow.Formats.Json;
using Aow.Formats.Mapping;

namespace Aow.Game.Saves;

/// <summary>A child of a family the game requires, at least one stored child of that family.</summary>
public sealed class RequiredChild(string family) : ContentRule
{
    public override IEnumerable<string> Members => [];

    public override IEnumerable<FormatDiagnostic> Check(ContentScope scope, JsonObject value, DocumentNodePath path)
    {
        if (ContentChildren.Count(value, classValue: DocumentChildren.ClassOf(value, givenClass: null), family) == 0)
        {
            yield return scope.Context.At(Codes.Required, message: $"The game requires a {family} child here.", value, path, rejected: null, constraint: $"one {family} child");
        }
    }
}
