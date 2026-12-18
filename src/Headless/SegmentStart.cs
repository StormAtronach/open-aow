using System.Globalization;
using System.Text;
using Aow.Formats.Json;

namespace Aow.Headless;

/// <summary>
/// Start-state metadata for one saved segment boundary (recordings.md section 4 item 1, issue 343
/// step 3). Written to <c>segments.jsonl</c> next to <c>events.jsonl</c> and <c>trace.jsonl</c>
/// when <c>--record-tokens</c> is enabled, and loaded by <c>--resume-segment</c>.
/// </summary>
internal sealed class SegmentStart
{
    public required string File { get; init; }

    public required int Day { get; init; }

    public required string Boundary { get; init; }

    public required int RandSeed { get; init; }

    public required int DefendersSeed { get; init; }

    public required int TokenCounter { get; init; }

    public required int Round { get; init; }

    public required int ExecuteCount { get; init; }

    public required long AddIndex { get; init; }

    public long? EndAddIndex { get; init; }

    public required int HostActionIndex { get; init; }

    public int? EndHostActionIndex { get; init; }

    public required int TraceLine { get; init; }

    public required int TacticalSelections { get; init; }

    public required int TacticalExecutions { get; init; }

    public int? CampaignVictorySeat { get; init; }

    /// <summary>
    /// The one seat whose recorded seatControls mode is local. Parsed on load from state. Not
    /// written back, because state already holds the modes. Zero local seats, two local seats
    /// or a key that is not an integer read as absent.
    /// </summary>
    public int? RecordedLocalSeat { get; init; }

    public int[]? ViewPixel { get; set; }

    public SegmentStateSnapshot? State { get; set; }

    public JsonObject ToJson()
    {
        JsonObject entry = new JsonObject()
            .Add("file", new JsonString(File))
            .Add("day", new JsonInteger(Day))
            .Add("boundary", new JsonString(Boundary))
            .Add("randSeed", new JsonInteger(RandSeed))
            .Add("defendersSeed", new JsonInteger(DefendersSeed))
            .Add("tokenCounter", new JsonInteger(TokenCounter))
            .Add("round", new JsonInteger(Round))
            .Add("executeCount", new JsonInteger(ExecuteCount))
            .Add("addIndex", new JsonInteger(AddIndex))
            .Add("hostActionIndex", new JsonInteger(HostActionIndex))
            .Add("traceLine", new JsonInteger(TraceLine))
            .Add("tacticalSelections", new JsonInteger(TacticalSelections))
            .Add("tacticalExecutions", new JsonInteger(TacticalExecutions));
        if (EndAddIndex is long endAddIndex)
        {
            _ = entry.Add("endAddIndex", new JsonInteger(endAddIndex));
        }

        if (EndHostActionIndex is int endHostActionIndex)
        {
            _ = entry.Add("endHostActionIndex", new JsonInteger(endHostActionIndex));
        }

        if (CampaignVictorySeat is int campaignSeat)
        {
            _ = entry.Add("campaignVictorySeat", new JsonInteger(campaignSeat));
        }

        if (ViewPixel is { Length: 3 } viewPixel)
        {
            _ = entry.Add("viewPixel", new JsonArray()
                .Add(new JsonInteger(viewPixel[0]))
                .Add(new JsonInteger(viewPixel[1]))
                .Add(new JsonInteger(viewPixel[2])));
        }

        if (State is not null)
        {
            _ = entry.Add("state", State.ToJson());
        }

        return entry;
    }

    public static void WriteAll(string path, IReadOnlyList<SegmentStart> entries)
    {
        using StreamWriter writer = new(path, append: false, encoding: new UTF8Encoding(false)) { NewLine = "\n" };
        for (int i = 0; i < entries.Count; i++)
        {
            writer.WriteLine(JsonWriter.ToMinimalText(entries[i].ToJson()));
        }
    }

    public static SegmentStart LoadFile(string path)
    {
        string text = System.IO.File.ReadAllText(path, encoding: Encoding.UTF8);
        return JsonReader.Parse(text) is not JsonObject entry
            ? throw new InvalidDataException($"Segment file {path} is not a JSON object.")
            : new SegmentStart
            {
                File = RequireString(entry, name: "file", path: path),
                Day = RequireInt(entry, name: "day", path: path),
                Boundary = RequireString(entry, name: "boundary", path: path),
                RandSeed = RequireInt(entry, name: "randSeed", path: path),
                DefendersSeed = RequireInt(entry, name: "defendersSeed", path: path),
                TokenCounter = RequireInt(entry, name: "tokenCounter", path: path),
                Round = RequireInt(entry, name: "round", path: path),
                ExecuteCount = RequireInt(entry, name: "executeCount", path: path),
                AddIndex = RequireLong(entry, name: "addIndex", path: path),
                EndAddIndex = OptionalLong(entry, name: "endAddIndex", path: path),
                HostActionIndex = RequireInt(entry, name: "hostActionIndex", path: path),
                EndHostActionIndex = OptionalInt(entry, name: "endHostActionIndex", path: path),
                TraceLine = RequireInt(entry, name: "traceLine", path: path),
                TacticalSelections = OptionalInt(entry, name: "tacticalSelections", path: path) ?? 0,
                TacticalExecutions = OptionalInt(entry, name: "tacticalExecutions", path: path) ?? 0,
                CampaignVictorySeat = OptionalInt(entry, name: "campaignVictorySeat", path: path),
                RecordedLocalSeat = ReadRecordedLocalSeat(entry),
                ViewPixel = OptionalIntTriple(entry, name: "viewPixel", path: path),
            };
    }

    private static int? ReadRecordedLocalSeat(JsonObject entry)
    {
        if (entry["state"] is not JsonObject state || state["seatControls"] is not JsonObject seatControls)
        {
            return null;
        }

        int? localSeat = null;
        for (int index = 0; index < seatControls.Members.Count; index++)
        {
            JsonMember member = seatControls.Members[index];
            if (member.Value is not JsonObject control || control["connectionMode"] is not JsonString mode)
            {
                return null;
            }

            if (mode.Value != "local")
            {
                continue;
            }

            if (!int.TryParse(member.Name, style: NumberStyles.Integer, provider: CultureInfo.InvariantCulture, result: out int seat) || localSeat is not null)
            {
                return null;
            }

            localSeat = seat;
        }

        return localSeat;
    }

    private static string RequireString(JsonObject entry, string name, string path)
        => entry[name] is JsonString text
            ? text.Value
            : throw new InvalidDataException($"Segment file {path} is missing string '{name}'.");

    private static int RequireInt(JsonObject entry, string name, string path)
        => entry[name] is JsonInteger number
            ? checked((int)number.Value)
            : throw new InvalidDataException($"Segment file {path} is missing integer '{name}'.");

    private static long RequireLong(JsonObject entry, string name, string path)
        => entry[name] is JsonInteger number
            ? number.Value
            : throw new InvalidDataException($"Segment file {path} is missing integer '{name}'.");

    private static int? OptionalInt(JsonObject entry, string name, string path)
        => entry[name] switch
        {
            null or JsonNull => null,
            JsonInteger number => checked((int)number.Value),
            _ => throw new InvalidDataException($"Segment file {path} has non-integer '{name}'."),
        };

    private static int[]? OptionalIntTriple(JsonObject entry, string name, string path)
    {
        JsonValue? raw = entry[name];
        if (raw is null or JsonNull)
        {
            return null;
        }

        if (raw is not JsonArray array || array.Items.Count != 3)
        {
            throw new InvalidDataException($"Segment file {path} has invalid 3-element array '{name}'.");
        }

        int[] result = new int[3];
        for (int i = 0; i < 3; i++)
        {
            result[i] = array.Items[i] is JsonInteger number
                ? checked((int)number.Value)
                : throw new InvalidDataException($"Segment file {path} has non-integer element in '{name}'.");
        }

        return result;
    }

    private static long? OptionalLong(JsonObject entry, string name, string path)
        => entry[name] switch
        {
            null or JsonNull => null,
            JsonInteger number => number.Value,
            _ => throw new InvalidDataException($"Segment file {path} has non-integer '{name}'."),
        };
}
