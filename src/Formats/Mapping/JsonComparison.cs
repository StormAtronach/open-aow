using Aow.Formats.Json;

namespace Aow.Formats.Mapping;

/// <summary>Whether two document values are the same value, in the same order of members and items.</summary>
internal static class JsonComparison
{
    internal static bool Same(JsonValue left, JsonValue right) => (left, right) switch
    {
        (JsonInteger one, JsonInteger other) => one.Value == other.Value,
        (JsonString one, JsonString other) => one.Value == other.Value,
        (JsonBoolean one, JsonBoolean other) => one.Value == other.Value,
        (JsonNumber one, JsonNumber other) => one.Text == other.Text,
        (JsonNull, JsonNull) => true,
        (JsonArray one, JsonArray other) => one.Items.Count == other.Items.Count && one.Items.Zip(other.Items).All(static pair => Same(pair.First, pair.Second)),
        (JsonObject one, JsonObject other) => one.Members.Count == other.Members.Count
            && one.Members.Zip(other.Members).All(static pair => pair.First.Name == pair.Second.Name && Same(pair.First.Value, pair.Second.Value)),
        _ => false,
    };
}
