using Aow.Formats.Json;
using Aow.Game.Net;
using Aow.Game.Session;

namespace Aow.Game.Recording;

/// <summary>One recorded input event line from <c>events.jsonl</c>.</summary>
public sealed record RecordedInput
{
    public required int LineNumber { get; init; }

    public required PlayerId? Seat { get; init; }

    public required TokenEventQueue Queue { get; init; }

    public required TokenEventOrigin Origin { get; init; }

    public required int Counter { get; init; }

    public required int Round { get; init; }

    public required int AddRound { get; init; }

    public required long AddIndex { get; init; }

    public required int Day { get; init; }

    public required string ClassName { get; init; }

    public required JsonObject EventDocument { get; init; }

    public int? Step { get; init; }
}

/// <summary>One recorded host action marker line from <c>events.jsonl</c>.</summary>
public sealed record RecordedHostAction
{
    public required int LineNumber { get; init; }

    public required string Action { get; init; }

    public required bool OutsideStream { get; init; }

    public required int Counter { get; init; }

    public required int Round { get; init; }

    public required int Day { get; init; }

    public required long AddsAtStart { get; init; }

    public required long Adds { get; init; }

    public int? Step { get; init; }
}

/// <summary>
/// A parsed <c>events.jsonl</c> recording (issue 343, step 2). Every non-empty line is either an
/// input event or a host action marker.
/// </summary>
public sealed class RecordedStream(IReadOnlyList<RecordedInput> inputs, IReadOnlyList<RecordedHostAction> hostActions)
{
    public IReadOnlyList<RecordedInput> Inputs { get; } = inputs;

    public IReadOnlyList<RecordedHostAction> HostActions { get; } = hostActions;

    public static RecordedStream ParseFile(string path, int? step = null)
    {
        using StreamReader reader = new(path);
        return Parse(reader, step: step);
    }

    public static RecordedStream Parse(TextReader reader, int? step = null)
    {
        List<RecordedInput> inputs = [];
        List<RecordedHostAction> hostActions = [];
        int lineNumber = 0;
        while (reader.ReadLine() is { } line)
        {
            lineNumber += 1;
            if (IsBlank(line))
            {
                continue;
            }

            JsonValue parsed = JsonReader.Parse(line);
            if (parsed is not JsonObject entry)
            {
                throw new InvalidDataException($"events.jsonl line {lineNumber} is not a JSON object.");
            }

            int? lineStep = OptionalInt(entry, name: "step", lineNumber: lineNumber);
            if (step is not null && lineStep != step)
            {
                continue;
            }

            if (entry["host"] is not null)
            {
                hostActions.Add(ParseHostAction(entry, lineNumber: lineNumber, step: lineStep));
            }
            else
            {
                inputs.Add(ParseInput(entry, lineNumber: lineNumber, step: lineStep));
            }
        }

        return new RecordedStream(inputs, hostActions: hostActions);
    }

    private static bool IsBlank(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] is not (' ' or '\t' or '\r' or '\n'))
            {
                return false;
            }
        }

        return true;
    }

    private static RecordedHostAction ParseHostAction(JsonObject entry, int lineNumber, int? step)
    {
        return new RecordedHostAction
        {
            LineNumber = lineNumber,
            Action = RequireString(entry, name: "host", lineNumber: lineNumber),
            OutsideStream = RequireBool(entry, name: "outsideStream", lineNumber: lineNumber),
            Counter = RequireInt(entry, name: "counter", lineNumber: lineNumber),
            Round = RequireInt(entry, name: "round", lineNumber: lineNumber),
            Day = RequireInt(entry, name: "day", lineNumber: lineNumber),
            AddsAtStart = RequireLong(entry, name: "addsAtStart", lineNumber: lineNumber),
            Adds = RequireLong(entry, name: "adds", lineNumber: lineNumber),
            Step = step,
        };
    }

    private static RecordedInput ParseInput(JsonObject entry, int lineNumber, int? step)
    {
        int? seatNumber = OptionalInt(entry, name: "seat", lineNumber: lineNumber);
        PlayerId? seat = seatNumber is int value ? PlayerId.FromOriginal(value) : null;
        JsonObject document = entry["event"] as JsonObject
            ?? throw new InvalidDataException($"events.jsonl line {lineNumber} has no event object.");

        return new RecordedInput
        {
            LineNumber = lineNumber,
            Seat = seat,
            Queue = ParseQueue(RequireString(entry, name: "queue", lineNumber: lineNumber), lineNumber: lineNumber),
            Origin = ParseOrigin(RequireString(entry, name: "origin", lineNumber: lineNumber), lineNumber: lineNumber),
            Counter = RequireInt(entry, name: "counter", lineNumber: lineNumber),
            Round = RequireInt(entry, name: "round", lineNumber: lineNumber),
            AddRound = RequireInt(entry, name: "addRound", lineNumber: lineNumber),
            AddIndex = RequireLong(entry, name: "addIndex", lineNumber: lineNumber),
            Day = RequireInt(entry, name: "day", lineNumber: lineNumber),
            ClassName = RequireString(entry, name: "class", lineNumber: lineNumber),
            EventDocument = document,
            Step = step,
        };
    }

    private static TokenEventQueue ParseQueue(string name, int lineNumber) => name switch
    {
        "player" => TokenEventQueue.Player,
        "system" => TokenEventQueue.System,
        "executor" => TokenEventQueue.Executor,
        _ => throw new InvalidDataException($"events.jsonl line {lineNumber} has unknown queue '{name}'."),
    };

    private static TokenEventOrigin ParseOrigin(string name, int lineNumber) => name switch
    {
        "human" => TokenEventOrigin.Human,
        "ai" => TokenEventOrigin.AI,
        "host" => TokenEventOrigin.Host,
        _ => throw new InvalidDataException($"events.jsonl line {lineNumber} has unknown origin '{name}'."),
    };

    private static string RequireString(JsonObject entry, string name, int lineNumber)
        => entry[name] is JsonString text
            ? text.Value
            : throw new InvalidDataException($"events.jsonl line {lineNumber} is missing string '{name}'.");

    private static bool RequireBool(JsonObject entry, string name, int lineNumber)
        => entry[name] is JsonBoolean flag
            ? flag.Value
            : throw new InvalidDataException($"events.jsonl line {lineNumber} is missing boolean '{name}'.");

    private static int RequireInt(JsonObject entry, string name, int lineNumber)
        => entry[name] is JsonInteger number
            ? checked((int)number.Value)
            : throw new InvalidDataException($"events.jsonl line {lineNumber} is missing integer '{name}'.");

    private static long RequireLong(JsonObject entry, string name, int lineNumber)
        => entry[name] is JsonInteger number
            ? number.Value
            : throw new InvalidDataException($"events.jsonl line {lineNumber} is missing integer '{name}'.");

    private static int? OptionalInt(JsonObject entry, string name, int lineNumber)
        => entry[name] switch
        {
            null or JsonNull => null,
            JsonInteger number => checked((int)number.Value),
            _ => throw new InvalidDataException($"events.jsonl line {lineNumber} has non-integer '{name}'."),
        };
}
