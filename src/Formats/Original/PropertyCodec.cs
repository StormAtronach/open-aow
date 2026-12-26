using System.Globalization;
using Aow.Formats.Json;
using Aow.Formats.Schema;
using Aow.Rtl;

namespace Aow.Formats.Original;

/// <summary>
/// The codec of one property kind (own-formats.md 2.3). Each kind maps stored bytes to a
/// document value and back through its own virtual methods, so new kinds join the family
/// without a switch in the object codec.
/// </summary>
public abstract class PropertyCodec
{
    /// <summary>A codec whose presence is its value stores no bytes.</summary>
    public virtual bool ZeroSize => false;

    /// <summary>A generic list is stored when the schema declares it. A fixed integer array is stored from version 2.</summary>
    internal virtual bool AcceptsList(int version) => false;

    /// <summary>False when a present tree value writes no image entry. A false rwBool is that case.</summary>
    internal virtual bool StoresImage(Tree.TreeValue value) => true;

    /// <summary>Set when this codec has no original image. An image refuses a present member.</summary>
    internal virtual string? ImageRefusal => null;

    /// <summary>Writes a tree value as original image bytes. A leaf overrides this. The base refuses.</summary>
    internal virtual void WriteImage(Tree.TreeValue value, EncodeContext context, ByteBuffer data, ImageFrame frame)
    {
        if (ImageRefusal is string reason)
        {
            throw new InvalidOperationException(reason);
        }

        throw new InvalidOperationException($"{GetType().Name} has no image writer.");
    }

    /// <summary>Reads original image bytes into a tree value. A leaf overrides this. The base refuses.</summary>
    internal virtual Tree.TreeValue ReadImage(DecodeContext context, int start, int end, ImageFrame frame)
    {
        if (ImageRefusal is string reason)
        {
            throw new InvalidOperationException(reason);
        }

        throw new InvalidOperationException($"{GetType().Name} has no image reader.");
    }

    /// <summary>
    /// Writes a member into the object's table. The base writes one entry at the member's id. A
    /// member that stores two entries (the campaign map) overrides it.
    /// </summary>
    internal virtual void WriteMemberImage(Tree.TreeValue value, EncodeContext context, ObjectWriter writer, ImageFrame frame)
    {
        writer.Begin(frame.Id, prop: frame.Property);
        WriteImage(value, context, writer.Data, frame);
        writer.End();
    }

    /// <summary>Reads a member stored as two entries, the member's id and its data id. Either can be absent.</summary>
    internal virtual Tree.TreeValue ReadPairImage(DecodeContext context, (int Start, int End)? first, (int Start, int End)? second, ImageFrame frame)
        => throw new InvalidOperationException($"{GetType().Name} stores one entry.");

    /// <summary>True when one member is several original entries, as a coordinate is.</summary>
    internal virtual bool GroupsEntries => false;

    /// <summary>Reads the entries of a grouped member. The base stores one entry.</summary>
    internal virtual Tree.TreeValue ReadGroupImage(DecodeContext context, IReadOnlyList<SlotImage> entries, ImageFrame frame)
        => throw new InvalidOperationException($"{GetType().Name} stores one entry.");

    /// <summary>
    /// Writes the entries of a dynamic member into the object's table. The base refuses the
    /// member. A created member overrides it, keyed by slot or in sequence.
    /// </summary>
    internal virtual void WriteSlotsImage(Tree.TreeValue value, EncodeContext context, ObjectWriter writer, ImageFrame frame)
        => throw context.Fail(Codes.Type, message: "PE-3 still needs a dynamic member. The direct path does not store it.", at: null, frame.Path);

    /// <summary>Reads the stored entries of a dynamic member, in data order. The base refuses the member.</summary>
    internal virtual Tree.TreeValue ReadSlotsImage(DecodeContext context, IReadOnlyList<SlotImage> entries, ImageFrame frame)
        => throw context.Fail(Codes.Type, message: "PE-3 still needs a dynamic member. The direct path does not store it.", offset: entries[0].Start, frame.Path);

    /// <summary>Writes a dynamic member as its document array. The base refuses the member.</summary>
    internal virtual JsonValue WriteSlotsTree(Tree.TreeValue value, Tree.DocumentSite site)
        => throw site.Fail(Codes.Type, message: "PE-1 does not store a dynamic member.");

    /// <summary>Reads a dynamic member's document array. The base refuses the member.</summary>
    internal virtual Tree.TreeValue ReadSlotsTree(JsonValue value, Tree.DocumentSite site)
        => throw site.Fail(Codes.Type, message: "PE-1 does not store a dynamic member.", at: value);

    /// <summary>The document value is a JSON array for this codec at this version.</summary>
    internal virtual bool AcceptsDocumentArray(int version) => AcceptsList(version);

    private protected static JsonValue Zero { get; } = new JsonInteger(0);

    private protected static JsonValue False { get; } = new JsonBoolean(false);

    private protected static JsonValue EmptyList { get; } = new JsonArray();

    private protected static JsonValue EmptyObject { get; } = new JsonObject();

    /// <summary>
    /// The document value of a member that is left out: the zero of the type. Null means that the
    /// kind has none. Such a member is written whenever the original stores it. The value is
    /// shared and nothing changes it.
    /// </summary>
    internal virtual JsonValue? DefaultDocument(Tree.DocumentSite site) => null;

    /// <summary>Whether the original leaves out a member of this kind at its default. The base stores every value.</summary>
    internal virtual bool LeavesDefaultOut => false;

    /// <summary>Whether the original stores this member at its default, where another member of the object decides it.</summary>
    internal virtual bool StoresDefault(Tree.DocumentSite site) => !LeavesDefaultOut;

    /// <summary>What <see cref="WriteTree"/> leaves out of the document and the rules do not compute, or null. <see cref="ReadTree"/> gets it as <see cref="Tree.DocumentSite.Original"/>.</summary>
    internal virtual JsonValue? WriteResidue(Tree.TreeValue value, Tree.DocumentSite site) => null;

    /// <summary>
    /// The members that the codec has in the document of an object of <paramref name="ownerClass"/>,
    /// when it is not one member under the name of the property. Such a codec writes and reads them
    /// with <see cref="WriteMembers"/> and <see cref="ReadMembers"/>.
    /// </summary>
    internal virtual IReadOnlyList<string>? DocumentMembers(SchemaClass ownerClass) => null;

    /// <summary>Writes the members of a codec that has more than one.</summary>
    internal virtual void WriteMembers(Tree.TreeValue? value, JsonObject json, Mapping.Residue residue, Tree.DocumentSite site)
        => throw new InvalidOperationException($"{GetType().Name} has one member.");

    /// <summary>Reads the members of a codec that has more than one.</summary>
    internal virtual Tree.TreeValue? ReadMembers(JsonObject document, Mapping.StoredResidue residue, Tree.DocumentSite site)
        => throw new InvalidOperationException($"{GetType().Name} has one member.");

    internal static PropertyCodec Create(JsonObject source, FormatSchema schema, string path)
    {
        string codec = ((JsonString)source["codec"]!).Value;
        int? size = source["size"] is JsonInteger s ? (int)s.Value : null;
        string? classValue = (source["class"] as JsonString)?.Value;
        string? family = (source["family"] as JsonString)?.Value;
        return codec switch
        {
            "i32" => new IntegerCodec(4, signed: true, domain: (source["domain"] as JsonString)?.Value, raw: Raw(source), mapping: Mapping(source)),
            "u8" => new IntegerCodec(1, signed: false, raw: Raw(source), mapping: Mapping(source)),
            "u16" => new IntegerCodec(2, signed: false, raw: Raw(source), mapping: Mapping(source)),
            "i8" => new IntegerCodec(1, signed: true, raw: Raw(source), mapping: Mapping(source)),
            "bool" => new BooleanCodec(),
            "raw-bool" => new RawBooleanCodec(),
            "string" => new StringCodec(),
            "strings" => new StringsCodec(),
            "strings-ex" => new StringsWithValuesCodec(),
            "data" => new DataCodec(size),
            "list" => new ListCodec(Create((JsonObject)source["element"]!, schema, path: $"{path}.element"), storesList: schema.StoresLists),
            "record" => source["record"] is JsonString named
                ? new CatalogRecordCodec(named.Value, size: CheckedSize(source, path))
                : new RecordCodec(source, schema, path),
            "bit-array" => new BitArrayCodec(CountName(source, path)),
            "single" => new SingleCodec(),
            "terrain-list" => new TerrainListCodec(),
            "terrain-grid" => new TerrainGridCodec(MemberName(source, key: "width", path), MemberName(source, key: "height", path)),
            "ilb" => new ImageLibraryCodec(),
            "image-sequences" => new ImageSequencesCodec(),
            "int-list" => source["groups"] is JsonInteger groups
                ? new GroupedListCodec(checked((int)groups.Value), domain: Domain(source))
                : new RunListCodec(4, element: Element(source, width: 4, path), domain: Domain(source), fill: Fill(source), full: Full(source)),
            "byte-list" => new RunListCodec(1, element: Element(source, width: 1, path), domain: Domain(source), fill: Fill(source)),
            "bit-list" => new BitListCodec(source["count"] is JsonInteger bits ? (int)bits.Value : null),
            "stream" => new DataCodec(null),
            "object" => new FixedObjectCodec(classValue ?? throw new InvalidOperationException("An object codec needs a class.")),
            "created" => new CreatedObjectCodec(family),
            "children" => new ChildrenCodec(),
            "map-fields" => new MapFieldsCodec(),
            "campaign-map" => new CampaignMapCodec(),
            "coordinate" => CoordinateCodec.Create(source, path),
            "enum" => new EnumCodec(TypeName(source, key: "enum"), width: CheckedWidth(source, path, kind: "enum"), signed: Signed(source)),
            "set" => new SetCodec(TypeName(source, key: "set"), width: CheckedWidth(source, path, kind: "set")),
            "int-array" => new FixedArrayCodec(CheckedWidth(source, path, kind: "int-array"), signed: Signed(source), count: Count(source)),
            _ => throw new InvalidOperationException($"Unknown codec {codec}."),
        };
    }

    private static string TypeName(JsonObject source, string key)
        => (source[key] as JsonString)?.Value ?? throw new InvalidOperationException($"A {key} codec names its C# type.");

    private static int Width(JsonObject source)
        => source["width"] is JsonInteger width ? (int)width.Value : throw new InvalidOperationException("The codec needs a width.");

    private static int CheckedWidth(JsonObject source, string path, string kind)
    {
        int width = Width(source);
        return width is 1 or 2 or 4
            ? width
            : throw new InvalidOperationException($"{path} has width {width}. An {kind} width is 1, 2 or 4.");
    }

    private static bool Signed(JsonObject source) => source["signed"] is JsonBoolean { Value: true };

    private static int Count(JsonObject source)
        => source["count"] is JsonInteger count ? (int)count.Value : throw new InvalidOperationException("An integer array needs a count.");

    private static string CountName(JsonObject source, string path)
        => (source["count"] as JsonString)?.Value ?? throw new InvalidOperationException($"{path} bit array names its count property.");

    private static string MemberName(JsonObject source, string key, string path)
        => (source[key] as JsonString)?.Value ?? throw new InvalidOperationException($"{path} terrain grid names its {key} property.");

    private static int CheckedSize(JsonObject source, string path)
        => source["size"] is JsonInteger size && size.Value > 0 ? (int)size.Value : throw new InvalidOperationException($"{path} record needs a size.");

    // The default that the original stores with the list. The document does not hold it.
    private static long Fill(JsonObject source) => source["fill"] is JsonInteger fill ? fill.Value : 0;

    private static (long Count, long Fill)? Full(JsonObject source)
        => source["full"] is JsonObject full ? (((JsonInteger)full["count"]!).Value, ((JsonInteger)full["fill"]!).Value) : null;

    private static bool Raw(JsonObject source) => source["raw"] is JsonBoolean { Value: true };

    private static IntegerMapping Mapping(JsonObject source)
        => source["mapping"] is null ? IntegerMapping.None
            : source["mapping"] is JsonString { Value: "twos-complement" } ? IntegerMapping.TwosComplement
            : throw new InvalidOperationException("An integer mapping is twos-complement.");

    private static string? Domain(JsonObject source) => (source["domain"] as JsonString)?.Value;

    // A list names an enum or a record for its values from version 4. A record value fills the 4 bytes of an integer list.
    private static ListElement? Element(JsonObject source, int width, string path)
    {
        return source["enum"] is JsonString enumName
            ? new EnumListElement(enumName.Value, width)
            : source["place"] is JsonBoolean { Value: true }
            ? new PlaceListElement()
            : source["record"] is not JsonString recordName
            ? null
            : width != 4
            ? throw new InvalidOperationException($"{path} names a record for a list of {width}-byte values.")
            : (ListElement)new RecordListElement(recordName.Value);
    }

    /// <summary>Writes a tree value as its document value. Null means the member is omitted.</summary>
    internal virtual JsonValue? WriteTree(Tree.TreeValue value, Tree.DocumentSite site)
        => throw site.Mismatch($"{site.Property?.Name ?? "The value"} does not store this value.");

    /// <summary>Reads a document value into a tree value. Null means the member is absent.</summary>
    internal virtual Tree.TreeValue? ReadTree(JsonValue value, Tree.DocumentSite site)
        => throw site.Mismatch($"{site.Property?.Name ?? "The value"} does not store this value.", at: value);

    private protected static ConversionException Mismatch(DecodeContext context, int start, DocumentNodePath path, string message)
        => context.Fail(Codes.Corrupt, message, offset: start, path);

    protected static string Text(long value) => value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>One stored entry of a dynamic member: its id and the bytes it occupies.</summary>
internal readonly record struct SlotImage(int Id, int Start, int End);

internal sealed partial class IntegerCodec(int width, bool signed, string? domain = null, bool raw = false, IntegerMapping mapping = IntegerMapping.None) : PropertyCodec
{
    /// <summary>True when rwData stores the integer, so a zero is present.</summary>
    internal bool Raw { get; } = raw;

    internal override JsonValue? DefaultDocument(Tree.DocumentSite site) => Zero;

    internal override bool LeavesDefaultOut => !Raw;

    internal IntegerMapping Mapping { get; } = mapping;
    internal bool LogicalSigned => signed || Mapping == IntegerMapping.TwosComplement;

    private long Min => signed ? -(1L << ((width * 8) - 1)) : 0;
    private long Max => signed ? (1L << ((width * 8) - 1)) - 1 : (1L << (width * 8)) - 1;
}

/// <summary>rwBool: true when present. Explicit false normalizes to absence.</summary>
internal sealed partial class BooleanCodec : PropertyCodec
{
    public override bool ZeroSize => true;

    internal override JsonValue? DefaultDocument(Tree.DocumentSite site) => False;

    internal override bool LeavesDefaultOut => true;
}

/// <summary>Text through the frozen code page table. Strict input refuses unmapped characters.</summary>
internal static class TextCodec
{
    public static string Decode(ReadOnlySpan<byte> bytes) => Cp1252.Decode(bytes);

    public static byte[] Encode(EncodeContext context, string text, JsonValue at, DocumentNodePath path)
    {
        return Problem(text, limit: context.Limits.StringBytes) is { } problem
            ? throw context.Fail(problem.Code, problem.Message, at, path, problem.Value, problem.Constraint)
            : Cp1252.Encode(text);
    }

    /// <summary>The code page bytes of <paramref name="text"/>, or the same refusal the document path raises.</summary>
    internal static byte[] Bytes(EncodeContext context, string text, DocumentNodePath path)
    {
        return Problem(text, limit: context.Limits.StringBytes) is { } problem
            ? throw context.Fail(problem.Code, problem.Message, at: null, path, problem.Value, problem.Constraint)
            : Cp1252.Encode(text);
    }

    /// <summary>The code page and length check of the document and of the image.</summary>
    internal readonly record struct TextProblem(string Code, string Message, string? Value, string? Constraint);

    internal static TextProblem? Problem(string text, int limit)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (!Cp1252.IsMapped(text[i]))
            {
                return new TextProblem(Codes.Text, Message: $"Character U+{(int)text[i]:X4} at index {i} has no code page 1252 byte.",
                    Value: ((int)text[i]).ToString("X4", provider: CultureInfo.InvariantCulture), Constraint: "code page 1252 characters");
            }
        }

        return text.Length > limit ? new TextProblem(Codes.Limit, Message: "A string is too long.", Value: null, Constraint: $"at most {limit} bytes") : null;
    }
}

/// <summary>rwString: a one-byte length, or $FF and a 32-bit length, then the bytes.</summary>
internal sealed partial class StringCodec : PropertyCodec
{
    private static readonly JsonValue s_empty = new JsonString("");

    internal override JsonValue? DefaultDocument(Tree.DocumentSite site) => s_empty;

    internal override bool LeavesDefaultOut => true;
}

/// <summary>
/// rwStrings: a 32-bit byte length and the TStrings text. An array of lines when every line
/// ends in CR LF and holds no CR, LF or NUL, otherwise { "$text": ... }.
/// </summary>
internal partial class StringsCodec : PropertyCodec
{
    internal override JsonValue? DefaultDocument(Tree.DocumentSite site) => EmptyList;

    internal override bool LeavesDefaultOut => true;

    protected static (string Text, int End) Block(DecodeContext context, int start, int end, DocumentNodePath path)
    {
        context.Need(start, count: 4, end, path, what: "text length");
        int length = context.Int32(start);
        return length < 0 || start + 4L + length > end
            ? throw Mismatch(context, start, path, message: $"A text block of {length} bytes does not fit its value.")
            : length > context.Limits.StringBytes
            ? throw context.Fail(Codes.Limit, message: "A text block is too long.", offset: start, path, value: Text(length), constraint: $"at most {context.Limits.StringBytes} bytes")
            : ((string Text, int End))(TextCodec.Decode(context.Data.AsSpan(start + 4, length)), start + 4 + length);
    }

    internal static List<string>? Lines(string text)
    {
        if (text.Length == 0)
        {
            return [];
        }

        if (!text.EndsWith("\r\n", comparisonType: StringComparison.Ordinal))
        {
            return null;
        }

        string[] lines = text[..^2].Split("\r\n");
        return lines.All(static line => line.AsSpan().IndexOfAny('\r', '\n', '\0') < 0) ? [.. lines] : null;
    }

    /// <summary>The line count of TStrings.SetTextStr: CR, LF or CR LF end a line, NUL ends the text.</summary>
    internal static int LineCount(string text)
    {
        int count = 0, i = 0;
        while (i < text.Length && text[i] != '\0')
        {
            while (i < text.Length && text[i] is not ('\0' or '\r' or '\n'))
            {
                i++;
            }

            count++;
            if (i < text.Length && text[i] == '\r')
            {
                i++;
            }

            if (i < text.Length && text[i] == '\n')
            {
                i++;
            }
        }
        return count;
    }

    internal static JsonValue TextValue(string text)
    {
        List<string>? lines = Lines(text);
        if (lines is null)
        {
            return new JsonObject().Add("$text", new JsonString(text));
        }

        JsonArray array = new();
        array.Items.AddRange(lines.Select(static line => new JsonString(line)));
        return array;
    }

    internal static string TextOf(EncodeContext context, JsonValue value, DocumentNodePath path, out int lines)
    {
        if (value is JsonArray array)
        {
            string[] parts = new string[array.Items.Count];
            for (int i = 0; i < array.Items.Count; i++)
            {
                if (array.Items[i] is not JsonString line)
                {
                    throw context.Fail(Codes.Type, message: "A line is a string.", at: array.Items[i], path: path.Item(i));
                }

                if (line.Value.AsSpan().IndexOfAny('\r', '\n', '\0') >= 0)
                {
                    throw context.Fail(Codes.Text, message: "A line holds CR, LF or NUL. Use { \"$text\": ... } for such text.", at: line, path: path.Item(i));
                }

                parts[i] = line.Value;
            }
            lines = array.Items.Count;
            return Join(parts);
        }
        if (value is JsonObject objectValue && objectValue["$text"] is JsonString text)
        {
            lines = LineCount(text.Value);
            return text.Value;
        }
        throw context.Fail(Codes.Type, message: "Text is an array of lines or { \"$text\": ... }.", at: value, path, value: value.KindName);
    }

    protected static void CheckOnly(EncodeContext context, JsonObject objectValue, DocumentNodePath path, params string[] names)
    {
        foreach (JsonMember m in objectValue.Members)
        {
            if (Array.IndexOf(names, value: m.Name) < 0)
            {
                throw new ConversionException(new FormatDiagnostic(m.Name.StartsWith('$') ? Codes.ReservedMember : Codes.UnknownMember,
                    Message: $"Member \"{m.Name}\" is not allowed here.")
                { File = context.File, Span = m.NameSpan, Path = path.Member(m.Name).ToString() });
            }
        }
    }
}

/// <summary>rwStringsEx: the text block, then one signed 32-bit object value per line.</summary>
internal sealed partial class StringsWithValuesCodec : StringsCodec
{
    internal override JsonValue? DefaultDocument(Tree.DocumentSite site) => null;

    internal static (string Text, List<int> Ids) ReadMembers(EncodeContext context, JsonObject objectValue, DocumentNodePath path)
    {
        bool hasText = objectValue.Find("$text") is not null;
        CheckOnly(context, objectValue, path, hasText ? "$text" : "lines", "objects");
        JsonValue textValue = hasText ? objectValue : objectValue["lines"] ?? throw context.Fail(Codes.MissingMember, message: "lines or $text is required.", at: objectValue, path);
        string text = TextOf(context, value: textValue, path: path.Member(hasText ? "$text" : "lines"), out int lines);
        JsonArray objects = objectValue["objects"] as JsonArray ?? throw context.Fail(Codes.MissingMember, message: "objects is an array of integers.", at: objectValue, path);
        if (objects.Items.Count != lines)
        {
            throw context.Fail(Codes.Corrupt, message: $"The text has {lines} lines and {objects.Items.Count} object values.", at: objects, path: path.Member("objects"));
        }

        List<int> ids = [with(objects.Items.Count)];
        for (int i = 0; i < objects.Items.Count; i++)
        {
            if (objects.Items[i] is not JsonInteger n || n.Value is < int.MinValue or > int.MaxValue)
            {
                throw context.Fail(Codes.Range, message: "An object value is a signed 32-bit integer.", at: objects.Items[i], path: path.Member("objects").Item(i));
            }

            ids.Add((int)n.Value);
        }
        return (text, ids);
    }
}

/// <summary>rwData and opaque callback payloads: exact lowercase hexadecimal bytes.</summary>
internal sealed partial class DataCodec(int? size) : PropertyCodec
{
    /// <summary>The fixed record size, or null.</summary>
    internal int? Size => size;

    internal static byte[] HexValue(EncodeContext context, JsonValue value, Tree.DocumentSite site)
    {
        return value is not JsonString s || !HexText.IsLowerHex(s.Value)
            ? throw context.Fail(Codes.Type, message: $"{site.Property?.Name ?? "The value"} is lowercase hexadecimal bytes.", at: value, site.Path, value: value.KindName)
            : s.Value.Length / 2 > context.Limits.DecompressedBytes
            ? throw context.Fail(Codes.Limit, message: "A payload is too large.", at: value, site.Path)
            : HexText.Decode(s.Value);
    }
}
