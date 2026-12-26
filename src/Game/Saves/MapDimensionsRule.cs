using System.Globalization;
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Formats.Mapping;
using Aow.Formats.Schema;

namespace Aow.Game.Saves;

/// <summary>A map is nonempty, and its size and the number of its levels fit a byte.</summary>
public sealed class MapDimensionsRule : ContentRule
{
    public override IEnumerable<string> Members => ["Width", "Height"];

    public override IEnumerable<FormatDiagnostic> Check(ContentScope scope, JsonObject value, DocumentNodePath path)
    {
        FormatDiagnostic Outside(string member, string text, long actual)
            => scope.Context.At(Codes.Range, message: $"{text} {actual.ToString(CultureInfo.InvariantCulture)} is outside 1 to 255.",
                value: value[member] ?? value, path: path.Member(member), rejected: actual.ToString(CultureInfo.InvariantCulture), constraint: "1 to 255");

        foreach (string member in Members)
        {
            long size = LevelRuleText.IntegerOrZero(value, member: member);
            if (size is < 1 or > 255)
            {
                yield return Outside(member, text: $"MapContainer {member}", actual: size);
            }
        }

        // A map states its class only when it is not this one.
        SchemaClass? mapClass = DocumentChildren.ClassOf(value, givenClass: GameFiles.Schema.Find("MapContainer"));
        int levelCount = ContentChildren.Count(value, classValue: mapClass, family: "MapLevel");
        if (levelCount is < 1 or > 255)
        {
            yield return Outside(DocumentChildren.NameIn(mapClass), text: "The number of levels", actual: levelCount);
        }
    }
}
