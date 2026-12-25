#nullable enable
using Aow.Formats.Json;

namespace Aow.Game.Saves;

/// <summary>The players of a world map: the numbers of the players in root.Players.</summary>
public sealed class PlayerSlots : ReferenceDomain
{
    public static PlayerSlots Instance { get; } = new();
    public override string Name => "player-slot";
    public override string Owner => "Players";

    public override IReadOnlySet<long> Collect(JsonObject root)
    {
        HashSet<long> slots = [];
        JsonValue? players = root["Players"] is JsonObject around ? around["Items"] : root["Players"];
        foreach (JsonObject player in (players as JsonArray)?.Items.OfType<JsonObject>() ?? [])
        {
            JsonValue? slot = (player["$original"] as JsonObject)?["$slot"] ?? player["PlayerIndex"];
            _ = slots.Add((slot as JsonInteger)?.Value ?? 0);
        }

        return slots;
    }
}
