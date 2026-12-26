using Aow.Formats.Json;

namespace Aow.Game.Saves;

/// <summary>The players of a world map. The number of a player is its position in root.Players.</summary>
public sealed class PlayerSlots : ReferenceDomain
{
    public static PlayerSlots Instance { get; } = new();
    public override string Name => "player-slot";
    public override string Owner => "Players";

    public override IReadOnlySet<long> Collect(JsonObject root)
    {
        JsonValue? players = root["Players"] is JsonObject around ? around["Items"] : root["Players"];
        return Enumerable.Range(0, count: (players as JsonArray)?.Items.Count ?? 0).Select(static position => (long)position).ToHashSet();
    }
}
