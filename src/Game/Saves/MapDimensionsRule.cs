using System.Globalization;
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Formats.Mapping;
using Aow.Formats.Schema;

namespace Aow.Game.Saves;

/// <summary>A map is nonempty, its size fits a byte, and it has at most three levels.</summary>
public sealed class MapDimensionsRule : ContentRule
{
    public override IEnumerable<string> Members => ["Width", "Height"];

    public override IEnumerable<FormatDiagnostic> Check(ContentScope scope, JsonObject value, DocumentNodePath path)
    {
        FormatDiagnostic Outside(string member, string message, long actual, int maximum)
            => scope.Context.At(Codes.Range, message, value: value[member] ?? value, path: path.Member(member), rejected: actual.ToString(CultureInfo.InvariantCulture),
                constraint: string.Create(CultureInfo.InvariantCulture, handler: $"1 to {maximum}"));

        foreach (string member in Members)
        {
            long size = LevelRuleText.IntegerOrZero(value, member: member);
            if (size is < 1 or > 255)
            {
                yield return Outside(member, message: string.Create(CultureInfo.InvariantCulture, handler: $"MapContainer {member} {size} is outside 1 to 255."), actual: size, maximum: byte.MaxValue);
            }
        }

        // A map states its class only when it is not this one.
        SchemaClass? mapClass = DocumentChildren.ClassOf(value, givenClass: GameFiles.Schema.Find("MapContainer"));
        int levelCount = ContentChildren.Count(value, classValue: mapClass, family: "MapLevel");
        if (levelCount is < 1 or > MapLevels.MaximumCount)
        {
            yield return Outside(DocumentChildren.NameIn(mapClass), message: levelCount == 0 ? "A map has at least one level." : MapLevels.TooMany, actual: levelCount, maximum: MapLevels.MaximumCount);
        }
    }
}
