#nullable enable

using System.Globalization;
using Aow.Formats;
using Aow.Formats.Json;

namespace Aow.Game.Saves;

/// <summary>
/// A stored level is 1 to 4. An absent member is 0, the reader fallback, and is refused.
/// </summary>
public sealed class BoundedLevelRule(string member, string field, string fallback) : ContentRule
{
    public override IEnumerable<string> Members => [member];

    public override IEnumerable<FormatDiagnostic> Check(ContentScope scope, JsonObject value, DocumentNodePath path)
    {
        long level = LevelRuleText.IntegerOrZero(value, member);
        if (level is >= LevelCap.Minimum and <= LevelCap.Maximum)
        {
            yield break;
        }

        yield return scope.Context.At(
            Codes.Range,
            message: LevelCap.Message(field, value: level, objectName: LevelRuleText.ObjectName(value, fallback, path)),
            value: value[member] ?? value,
            path: path.Member(member),
            rejected: level.ToString(CultureInfo.InvariantCulture),
            constraint: LevelCap.Constraint);
    }
}

/// <summary>
/// A city resource size is the count of terrain cells, and that count is 1 to 4.
/// </summary>
public sealed class CitySizeRule : ContentRule
{
    public override IEnumerable<string> Members => ["TerrainList"];

    public override IEnumerable<FormatDiagnostic> Check(ContentScope scope, JsonObject value, DocumentNodePath path)
    {
        int size = Count(value["TerrainList"]);
        if (size is >= LevelCap.Minimum and <= LevelCap.Maximum)
        {
            yield break;
        }

        yield return scope.Context.At(
            Codes.Range,
            message: LevelCap.Message(field: "Size", value: size, objectName: LevelRuleText.ObjectName(value, fallback: "a city resource", path)),
            value: value["TerrainList"] ?? value,
            path: path.Member("TerrainList"),
            rejected: size.ToString(CultureInfo.InvariantCulture),
            constraint: LevelCap.Constraint);
    }

    private static int Count(JsonValue? list)
    {
        if (list is not JsonArray pairs)
        {
            return 0;
        }

        int count = 0;
        foreach (JsonValue pair in pairs.Items)
        {
            if (pair is JsonArray cells && cells.Items.Count > 0 && cells.Items[0] is JsonInteger terrain && terrain.Value >= 0)
            {
                count++;
            }
        }

        return count;
    }
}

/// <summary>
/// Spell slots in a document carry no $class, so the spell rule never sees them. The game pack
/// rule reads each registered spell's level.
/// </summary>
public sealed class SpellSlotLevelRule : ContentRule
{
    public override IEnumerable<string> Members => ["SpellControl"];

    public override IEnumerable<FormatDiagnostic> Check(ContentScope scope, JsonObject value, DocumentNodePath path)
    {
        if (value["SpellControl"] is not JsonObject control || control["RegisteredSpells"] is not JsonArray slots)
        {
            yield break;
        }

        for (int i = 0; i < slots.Items.Count; i++)
        {
            if (slots.Items[i] is not JsonObject spell)
            {
                continue;
            }

            long level = LevelRuleText.IntegerOrZero(spell, member: "SpellLevel");
            if (level is >= LevelCap.Minimum and <= LevelCap.Maximum)
            {
                continue;
            }

            DocumentNodePath at = path.Member("SpellControl").Member("RegisteredSpells").Item(i).Member("SpellLevel");
            string objectName = spell["$slot"] is JsonInteger slot
                ? "spell slot " + slot.Value.ToString(CultureInfo.InvariantCulture)
                : "a spell at list position " + i.ToString(CultureInfo.InvariantCulture);
            yield return scope.Context.At(
                Codes.Range,
                message: LevelCap.Message(field: "SpellLevel", value: level, objectName: objectName),
                value: spell["SpellLevel"] ?? spell,
                path: at,
                rejected: level.ToString(CultureInfo.InvariantCulture),
                constraint: LevelCap.Constraint);
        }
    }
}

/// <summary>
/// A stored count stays inside a stated domain. An absent member reads as 0.
/// A signed byte stored as an unsigned one is read after the raw byte is accepted.
/// </summary>
public sealed class StoredCountRule(string member, string field, int minimum, int maximum, string fallback, bool signExtendedByte) : ContentRule
{
    public override IEnumerable<string> Members => [member];

    public override IEnumerable<FormatDiagnostic> Check(ContentScope scope, JsonObject value, DocumentNodePath path)
    {
        long stored = LevelRuleText.IntegerOrZero(value, member: member);
        long interpreted = stored;
        if (signExtendedByte)
        {
            if (stored is < 0 or > 255)
            {
                yield return Diagnostic(scope, value: value, path: path, rejected: stored, constraint: "0 to 255");
                yield break;
            }

            interpreted = CountDomain.SignExtendedByte(stored);
        }

        if (interpreted >= minimum && interpreted <= maximum)
        {
            yield break;
        }

        yield return Diagnostic(scope, value: value, path: path, rejected: interpreted, constraint: CountDomain.Range(minimum, maximum));
    }

    private FormatDiagnostic Diagnostic(ContentScope scope, JsonObject value, DocumentNodePath path, long rejected, string constraint)
        => scope.Context.At(
            Codes.Range,
            message: $"{field} {rejected.ToString(CultureInfo.InvariantCulture)} of {LevelRuleText.ObjectName(value, fallback: fallback, path: path)} is outside {constraint}.",
            value: value[member] ?? value,
            path: path.Member(member),
            rejected: rejected.ToString(CultureInfo.InvariantCulture),
            constraint: constraint);
}

internal static class LevelRuleText
{
    internal static long IntegerOrZero(JsonObject value, string member)
        => value[member] is JsonInteger number ? number.Value : 0;

    internal static string ObjectName(JsonObject value, string fallback, DocumentNodePath path)
        => value["Name"] is JsonString { Value: { Length: > 0 } name }
            ? name
            : path.ItemIndex is int position
                ? fallback + " at list position " + position.ToString(CultureInfo.InvariantCulture)
                : value["$class"] is JsonString { Value: { Length: > 0 } className } ? className : fallback;
}
