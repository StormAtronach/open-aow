#nullable enable
using System.Globalization;
using Aow.Formats;
using Aow.Formats.Json;

namespace Aow.Game.Saves;

/// <summary>The container and its levels describe one nonempty byte-sized map.</summary>
public sealed class MapDimensionsRule : ContentRule
{
    public override IEnumerable<string> Members => ["Width", "Height", "LevelCount", "Children"];

    public override IEnumerable<FormatDiagnostic> Check(ContentScope scope, JsonObject value, DocumentNodePath path)
    {
        FormatDiagnostic Outside(JsonObject owner, DocumentNodePath at, string member, long actual, string ownerName)
            => scope.Context.At(Codes.Range, message: $"{ownerName} {member} {actual.ToString(CultureInfo.InvariantCulture)} is outside 1 to 255.",
                value: owner[member] ?? owner, path: at.Member(member), rejected: actual.ToString(CultureInfo.InvariantCulture), constraint: "1 to 255");

        FormatDiagnostic Mismatch(JsonObject level, DocumentNodePath at, string member, long actual, long expected)
            => scope.Context.At(Codes.Dimensions, message: $"Level {member} {actual.ToString(CultureInfo.InvariantCulture)} does not match the map value {expected.ToString(CultureInfo.InvariantCulture)}.",
                value: level[member] ?? level, path: at.Member(member), rejected: actual.ToString(CultureInfo.InvariantCulture), constraint: expected.ToString(CultureInfo.InvariantCulture));

        long width = LevelRuleText.IntegerOrZero(value, member: "Width");
        long height = LevelRuleText.IntegerOrZero(value, member: "Height");
        long levelCount = LevelRuleText.IntegerOrZero(value, member: "LevelCount");
        if (width is < 1 or > 255)
        {
            yield return Outside(value, at: path, member: "Width", actual: width, ownerName: "MapContainer");
        }
        if (height is < 1 or > 255)
        {
            yield return Outside(value, at: path, member: "Height", actual: height, ownerName: "MapContainer");
        }
        if (levelCount is < 1 or > 255)
        {
            yield return Outside(value, at: path, member: "LevelCount", actual: levelCount, ownerName: "MapContainer");
        }
        if (value["Children"] is not JsonArray children)
        {
            yield break;
        }

        int levelIndex = 0;
        for (int i = 0; i < children.Items.Count; i++)
        {
            if (children.Items[i] is not JsonObject level || level["$class"] is not JsonString name
                || GameFiles.Schema.Find(name.Value) is not { } schemaClass || !schemaClass.InheritsFrom("MapLevel"))
            {
                continue;
            }

            DocumentNodePath at = path.Member("Children").Item(i);
            long levelWidth = LevelRuleText.IntegerOrZero(level, member: "Width");
            long levelHeight = LevelRuleText.IntegerOrZero(level, member: "Height");
            long hexLevel = LevelRuleText.IntegerOrZero(level, member: "HexLevel");
            if (levelWidth is < 1 or > 255)
            {
                yield return Outside(level, at: at, member: "Width", actual: levelWidth, ownerName: "Level");
            }
            else if (levelWidth != width)
            {
                yield return Mismatch(level, at: at, member: "Width", actual: levelWidth, expected: width);
            }
            if (levelHeight is < 1 or > 255)
            {
                yield return Outside(level, at: at, member: "Height", actual: levelHeight, ownerName: "Level");
            }
            else if (levelHeight != height)
            {
                yield return Mismatch(level, at: at, member: "Height", actual: levelHeight, expected: height);
            }
            if (hexLevel != levelIndex)
            {
                yield return Mismatch(level, at: at, member: "HexLevel", actual: hexLevel, expected: levelIndex);
            }
            levelIndex++;
        }
    }
}
