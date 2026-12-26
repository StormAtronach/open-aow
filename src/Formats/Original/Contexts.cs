using System.Buffers.Binary;
using Aow.Formats.Json;
using Aow.Formats.Schema;

namespace Aow.Formats.Original;

internal sealed class DecodeBudget
{
    public long Nodes { get; set; }
    public long Values { get; set; }
    public long Bytes { get; set; }
}

/// <summary>The state of one original import: the bytes, the engine table and the limits.</summary>
public sealed class DecodeContext
{
    private int _depth;

    internal DecodeContext(byte[] data, FormatSchema schema, string engine, string profile, string? file, FormatLimits limits, Dictionary<string, int>? legacyRules = null, DecodeBudget? budget = null)
    {
        Data = data;
        Schema = schema;
        Engine = engine;
        Profile = profile;
        File = file;
        Limits = limits;
        LegacyRules = legacyRules ?? [with(StringComparer.Ordinal)];
        Budget = budget ?? new DecodeBudget();
        CheckBytes(data.LongLength, offset: 0, path: null);
    }

    public byte[] Data { get; }
    public FormatSchema Schema { get; }
    public string Engine { get; }
    public string Profile { get; }
    public string? File { get; }
    public FormatLimits Limits { get; }
    public Dictionary<string, int> LegacyRules { get; }
    internal DecodeBudget Budget { get; }

    internal long RemainingBytes => Math.Max(0, Limits.DecompressedBytes - Budget.Bytes);

    /// <summary>Set for a nested image: diagnostics name the enclosing property.</summary>
    public string? Nested { get; init; }

    /// <summary>Offsets are in the inflated payload, not in the file.</summary>
    public bool Inflated { get; init; }

    public ConversionException Fail(string code, string message, long offset, DocumentNodePath? path = null, string? value = null, string? constraint = null)
        => new(new FormatDiagnostic(code, Message: Nested is null ? message : $"{message} In the nested image of {Nested}.")
        {
            File = File,
            Offset = offset,
            Profile = Profile,
            Path = path?.ToString(),
            Value = value,
            Constraint = constraint,
            Decompressed = Inflated,
        });

    public void Need(int start, int count, int end, DocumentNodePath path, string what)
    {
        if (count < 0 || start < 0 || (long)start + count > end)
        {
            throw Fail(Codes.Truncated, message: $"The {what} runs past the end of its value.", offset: start, path);
        }
    }

    public int Int32(int at) => BinaryPrimitives.ReadInt32LittleEndian(Data.AsSpan(at, length: 4));

    public void Enter(int offset, DocumentNodePath path)
    {
        if (++Budget.Nodes > Limits.Nodes)
        {
            throw Fail(Codes.Limit, message: "The image decodes to too many objects.", offset, path, value: null, constraint: $"at most {Limits.Nodes} decoded objects");
        }

        if (++_depth > Limits.Depth)
        {
            throw Fail(Codes.Limit, message: "The image nests objects too deeply.", offset, path, value: null, constraint: $"depth at most {Limits.Depth}");
        }
    }

    public void Leave() => _depth--;

    public void CheckItems(long count, int offset, DocumentNodePath path)
    {
        if (count > Limits.CollectionItems)
        {
            throw Fail(Codes.Limit, message: "A collection has too many items.", offset, path, value: count.ToString(System.Globalization.CultureInfo.InvariantCulture), constraint: $"at most {Limits.CollectionItems} items");
        }
        CheckValues(count, offset, path);
    }

    public void CheckSlot(long slot, int offset, DocumentNodePath path)
    {
        if ((ulong)slot >= (ulong)Limits.CollectionItems)
        {
            throw Fail(Codes.Limit, message: "A collection has too many items.", offset, path, value: slot.ToString(System.Globalization.CultureInfo.InvariantCulture), constraint: $"a slot below {Limits.CollectionItems}");
        }
    }

    public void CheckValues(long count, int offset, DocumentNodePath? path)
    {
        if (count <= 0)
        {
            return;
        }
        if (Budget.Values + count > Limits.DecodedValues)
        {
            throw Fail(Codes.Limit, message: "The image decodes to too many values.", offset, path, value: null, constraint: $"at most {Limits.DecodedValues} decoded values");
        }
        Budget.Values += count;
    }

    private void CheckBytes(long count, int offset, DocumentNodePath? path)
    {
        if (Budget.Bytes + count > Limits.DecompressedBytes)
        {
            throw Fail(Codes.Limit, message: "The import has too many decompressed bytes.", offset, path, value: null, constraint: $"at most {Limits.DecompressedBytes} bytes");
        }
        Budget.Bytes += count;
    }
}

/// <summary>The state of one strict export.</summary>
public sealed class EncodeContext
{
    private int _depth;

    internal EncodeContext(FormatSchema schema, string engine, string profile, string? file, FormatLimits limits, bool allowLossy = false, List<string>? losses = null, bool probe = false)
    {
        Schema = schema;
        Engine = engine;
        Profile = profile;
        File = file;
        Limits = limits;
        AllowLossy = allowLossy;
        Losses = losses ?? [];
        Probe = probe;
    }

    public FormatSchema Schema { get; }
    public string Engine { get; }
    public string Profile { get; }
    public string? File { get; }
    public FormatLimits Limits { get; }
    public bool Probe { get; }
    public ConversionException? FirstRefusal { get; private set; }

    public void Refuse(ConversionException error)
    {
        if (!Probe)
        {
            throw error;
        }

        FirstRefusal ??= error;
    }

    /// <summary>
    /// True for the save of a game. A value that repeats another one and differs from it is then
    /// written as the other one says and logged, where a file is refused.
    /// </summary>
    internal bool RepairsCopies { get; init; }

    /// <summary>True when a schema drop projection is omitted instead of refused.</summary>
    public bool AllowLossy { get; }

    /// <summary>The dropped <c>Class.Member</c> names of a lossy export. Nested encodes share the list.</summary>
    public List<string> Losses { get; }

    public ConversionException Fail(string code, string message, JsonValue? at, DocumentNodePath path, string? value = null, string? constraint = null)
        => new(new FormatDiagnostic(code, message)
        {
            File = File,
            Span = at?.Span ?? default,
            Path = path.ToString(),
            Value = value,
            Constraint = constraint,
        });

    public void Enter(JsonValue at, DocumentNodePath path)
    {
        if (++_depth > Limits.Depth)
        {
            throw Fail(Codes.Limit, message: "The document nests objects too deeply.", at, path, value: null, constraint: $"depth at most {Limits.Depth}");
        }
    }

    public void Leave() => _depth--;
}

/// <summary>One entry of a stored property table.</summary>
public readonly record struct TableEntry(int Id, int Offset, bool Long, int Index);

/// <summary>A stored property table (persistence.md 1.3).</summary>
public sealed class PropertyTable
{
    public required List<TableEntry> Entries { get; init; }
    public required int DataBase { get; init; }

    /// <summary>The count byte has bit 7 set although no long entry follows.</summary>
    public bool EmptyLongMarker { get; init; }

    public static PropertyTable Read(DecodeContext context, int start, int end, DocumentNodePath path)
    {
        byte[] data = context.Data;
        context.Need(start, count: 1, end, path, what: "property table");
        int at = start;
        int shortCount = data[at++];
        int longCount = 0;
        bool marker = false;
        if ((shortCount & 0x80) != 0)
        {
            shortCount &= 0x7F;
            context.Need(at, count: 4, end, path, what: "property table");
            longCount = context.Int32(at);
            at += 4;
            marker = true;
            if (longCount < 0)
            {
                throw context.Fail(Codes.Corrupt, message: "A property table has a negative long entry count.", offset: start, path, value: longCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }
        context.CheckItems(shortCount + longCount, offset: start, path);
        long tableEnd = at + (2L * shortCount) + (8L * longCount);
        if (tableEnd > end)
        {
            throw context.Fail(Codes.Truncated, message: "A property table runs past the end of its object.", offset: start, path);
        }

        List<TableEntry> entries = [with(shortCount + longCount)];
        for (int i = 0; i < shortCount; i++, at += 2)
        {
            entries.Add(new TableEntry(data[at], Offset: data[at + 1], Long: false, Index: i));
        }

        for (int i = 0; i < longCount; i++, at += 8)
        {
            entries.Add(new TableEntry(context.Int32(at), Offset: context.Int32(at + 4), Long: true, Index: shortCount + i));
        }

        int length = end - at;
        foreach (TableEntry e in entries)
        {
            if (e.Offset < 0 || e.Offset > length)
            {
                throw context.Fail(Codes.Corrupt, message: $"Property {e.Id} has an offset outside its object.", offset: start, path, value: e.Offset.ToString(System.Globalization.CultureInfo.InvariantCulture), constraint: $"0 to {length}");
            }
        }

        return new PropertyTable { Entries = entries, DataBase = at, EmptyLongMarker = marker && longCount == 0 };
    }

    public static bool IsShort(int id, int offset) => id is >= 0 and <= 127 && offset is >= 0 and <= 255;

    public static int FollowingBoundary(int[] boundaries, int offset)
    {
        int index = Array.BinarySearch(boundaries, value: offset);
        return index >= 0 && index + 1 < boundaries.Length ? boundaries[index + 1] : -1;
    }

    /// <summary>Writes a table in the original writer's form: short entries first, then long ones.</summary>
    public static void WriteCanonical(ByteBuffer output, IReadOnlyList<(int Id, int Offset)> entries, DocumentNodePath path, EncodeContext context)
    {
        int shortCount = 0, longCount = 0;
        foreach ((int id, int offset) in entries)
        {
            if (IsShort(id, offset))
            {
                shortCount++;
            }
            else
            {
                longCount++;
            }
        }

        if (shortCount > 127)
        {
            throw context.Fail(Codes.Unrepresentable, message: "An object has more short property entries than the original table can count.", at: null, path, value: shortCount.ToString(System.Globalization.CultureInfo.InvariantCulture), constraint: "at most 127 short entries");
        }

        if (longCount != 0)
        {
            output.Byte((byte)(shortCount | 0x80));
            output.Int32(longCount);
        }
        else
        {
            output.Byte((byte)shortCount);
        }

        foreach ((int id, int offset) in entries)
        {
            if (IsShort(id, offset))
            {
                output.Byte((byte)id);
                output.Byte((byte)offset);
            }
        }

        foreach ((int id, int offset) in entries)
        {
            if (!IsShort(id, offset))
            {
                output.Int32(id);
                output.Int32(offset);
            }
        }
    }
}
