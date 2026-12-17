using Aow.Formats.Json;
using Aow.Game.Net;
using Aow.Game.Session;

namespace Aow.Game.Recording;

/// <summary>One recorded input event line from <c>events.jsonl</c>.</summary>
// Holds a JsonObject reference on the game thread, so Equals and GetHashCode throw instead of
// synthesizing an identity hash (issue 417).
public sealed record RecordedInput
{
    public required int LineNumber { get; init; }

    public required PlayerId? Seat { get; init; }

    public required TokenEventQueue Queue { get; init; }

    public required TokenEventOrigin Origin { get; init; }

    public bool Executed { get; init; } = true;

    public int? Counter { get; init; }

    public int? Round { get; init; }

    public required int AddCounter { get; init; }

    public required int AddRound { get; init; }

    public required int AddDay { get; init; }

    public required long AddIndex { get; init; }

    public required int AddFrames { get; init; }

    public int? Day { get; init; }

    public required string ClassName { get; init; }

    public required JsonObject EventDocument { get; init; }

    public int? Step { get; init; }

    public bool Equals(RecordedInput? other)
        => throw new NotSupportedException("RecordedInput does not support value equality or identity hashing (issue 417).");

    public override int GetHashCode()
        => throw new NotSupportedException("RecordedInput does not support identity hashing on the game thread (issue 417).");
}

/// <summary>One recorded host action marker line from <c>events.jsonl</c>.</summary>
// Held in replay schedules on the game thread, so Equals and GetHashCode throw instead of
// synthesizing a record hash (issue 417).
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

    public required int AddFrames { get; init; }

    public int? Step { get; init; }

    public bool Equals(RecordedHostAction? other)
        => throw new NotSupportedException("RecordedHostAction does not support value equality or identity hashing (issue 417).");

    public override int GetHashCode()
        => throw new NotSupportedException("RecordedHostAction does not support identity hashing on the game thread (issue 417).");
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
            AddFrames = RequireAddPlaceField(entry, name: "addFrames", fieldDescription: "the add-frames field", lineNumber: lineNumber),
            Step = step,
        };
    }

    private static RecordedInput ParseInput(JsonObject entry, int lineNumber, int? step)
    {
        int? seatNumber = OptionalInt(entry, name: "seat", lineNumber: lineNumber);
        PlayerId? seat = seatNumber is int value ? PlayerId.FromOriginal(value) : null;
        bool executed = OptionalBool(entry, name: "executed", defaultValue: true, lineNumber: lineNumber);
        JsonObject document = entry["event"] as JsonObject
            ?? throw new InvalidDataException($"events.jsonl line {lineNumber} has no event object.");

        return new RecordedInput
        {
            LineNumber = lineNumber,
            Seat = seat,
            Queue = ParseQueue(RequireString(entry, name: "queue", lineNumber: lineNumber), lineNumber: lineNumber),
            Origin = ParseOrigin(RequireString(entry, name: "origin", lineNumber: lineNumber), lineNumber: lineNumber),
            Executed = executed,
            Counter = executed ? RequireInt(entry, name: "counter", lineNumber: lineNumber) : OptionalInt(entry, name: "counter", lineNumber: lineNumber),
            Round = executed ? RequireInt(entry, name: "round", lineNumber: lineNumber) : OptionalInt(entry, name: "round", lineNumber: lineNumber),
            AddCounter = RequireAddPlaceField(entry, name: "addCounter", fieldDescription: "the add-counter field", lineNumber: lineNumber),
            AddRound = RequireInt(entry, name: "addRound", lineNumber: lineNumber),
            AddDay = RequireAddPlaceField(entry, name: "addDay", fieldDescription: "the add-day field", lineNumber: lineNumber),
            AddIndex = RequireLong(entry, name: "addIndex", lineNumber: lineNumber),
            AddFrames = RequireAddPlaceField(entry, name: "addFrames", fieldDescription: "the add-frames field", lineNumber: lineNumber),
            Day = executed ? RequireInt(entry, name: "day", lineNumber: lineNumber) : OptionalInt(entry, name: "day", lineNumber: lineNumber),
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

    private static int RequireAddPlaceField(JsonObject entry, string name, string fieldDescription, int lineNumber)
        => entry[name] switch
        {
            JsonInteger number => checked((int)number.Value),
            null => throw new InvalidDataException($"events.jsonl line {lineNumber} is missing integer '{name}': the recording predates {fieldDescription}."),
            _ => throw new InvalidDataException($"events.jsonl line {lineNumber} has non-integer '{name}'."),
        };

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

    private static bool OptionalBool(JsonObject entry, string name, bool defaultValue, int lineNumber)
        => entry[name] switch
        {
            null => defaultValue,
            JsonBoolean flag => flag.Value,
            _ => throw new InvalidDataException($"events.jsonl line {lineNumber} has non-boolean '{name}'."),
        };
}
