using Aow.Formats.Json;
using Aow.Formats.Schema;

namespace Aow.Formats.Original;

/// <summary>One encoded value of an object, before the table places it.</summary>
internal readonly record struct EncodedItem(int Id, int Start, int Length, SchemaProperty? Property, int Element)
{
    // The default hash reaches the identity hash of a reference field, and game code takes no identity hash (issue 417).
    public override int GetHashCode()
        => throw new NotSupportedException("EncodedItem does not support identity hashing on the game thread (issue 417).");

    public bool IsSequential => Property is { IsDynamic: true, SlotBase: null };
}

/// <summary>Collects the encoded values of one object into its data buffer.</summary>
internal sealed class ObjectWriter
{
    public ByteBuffer Data { get; } = new();
    public List<EncodedItem> Items { get; } = [];

    private int _start = -1;
    private int _id;
    private SchemaProperty? _property;
    private int _element;

    public void Begin(int itemId, SchemaProperty? prop, int elementIndex = -1)
    {
        _start = Data.Length;
        _id = itemId;
        _property = prop;
        _element = elementIndex;
    }

    public void End()
    {
        Items.Add(new EncodedItem(_id, _start, Length: Data.Length - _start, _property, _element));
        _start = -1;
    }
}

/// <summary>
/// The parts the two backends share for one stored object: the member names a document object
/// can hold, and the canonical property table in front of the data (persistence.md 1.3).
/// </summary>
internal static class ObjectImage
{
    /// <summary>Checks the members of an object against its class and the allowed reserved names.</summary>
    public static void CheckMembers(EncodeContext context, JsonObject objectValue, SchemaClass classValue, DocumentNodePath path, params ReadOnlySpan<string> reserved)
    {
        foreach (JsonMember m in objectValue.Members)
        {
            if (reserved.Contains(m.Name))
            {
                continue;
            }

            if (m.Name.StartsWith('$'))
            {
                throw new ConversionException(new FormatDiagnostic(Codes.ReservedMember,
                    Message: Reserved.IsKnown(m.Name) ? $"Reserved member \"{m.Name}\" is not allowed here." : $"Unknown reserved member \"{m.Name}\".")
                {
                    File = context.File,
                    Span = m.NameSpan,
                    Path = path.Member(m.Name).ToString(),
                    Value = m.Name,
                });
            }
            if (classValue.PropertyByDocumentName(m.Name) is null)
            {
                throw new ConversionException(new FormatDiagnostic(Codes.UnknownMember, Message: $"Class {classValue.Name} has no member \"{m.Name}\".")
                {
                    File = context.File,
                    Span = m.NameSpan,
                    Path = path.Member(m.Name).ToString(),
                    Value = m.Name,
                });
            }
        }
    }

    /// <summary>Writes the canonical property table followed by the encoded data.</summary>
    public static void Place(EncodeContext context, ObjectWriter writer, DocumentNodePath path, ByteBuffer output)
    {
        List<(int Id, int Offset)> entries = [.. writer.Items.Select(static item => (item.Id, item.Start))];

        PropertyTable.WriteCanonical(output, entries, path, context);
        output.Bytes(writer.Data.Span);
    }
}

/// <summary>The reserved members and their total order (own-formats.md 2.4).</summary>
public static class Reserved
{
    public static string[] Order { get; } = ["$format", "$version", "$kind", "$mods", "$record", "$container", "$class", "$case", "$ext", "$padding", "$bits", "$ilb", "$text", "$original", "$slot", "$absent"];

    public static bool IsKnown(string name) => Array.IndexOf(Order, value: name) >= 0;
}
