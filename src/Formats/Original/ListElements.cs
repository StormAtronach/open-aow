using Aow.Formats.Json;
using Aow.Formats.Tree;

namespace Aow.Formats.Original;

/// <summary>
/// How one value of a list with a stored default appears in the document from version 4
/// (own-formats.md 2.3). The image and the tree hold the stored number. The default and every
/// item are written through the same element.
/// </summary>
internal abstract class ListElement
{
    /// <summary>The document value of a stored number.</summary>
    internal abstract JsonValue Write(long value, EncodeContext context, DocumentNodePath path);

    /// <summary>The stored number of a document value.</summary>
    internal abstract long Read(JsonValue value, EncodeContext context, DocumentNodePath path);
}

/// <summary>An enum byte: the C# member name, or the integer when the enum declares no such member.</summary>
internal sealed class EnumListElement(string typeName, int width) : ListElement
{
    private readonly EnumCodec _codec = new(typeName, width, signed: width == 4);

    public string TypeName { get; } = typeName;

    internal override JsonValue Write(long value, EncodeContext context, DocumentNodePath path)
        => _codec.MemberText(value, context.File, path: path.ToString());

    internal override long Read(JsonValue value, EncodeContext context, DocumentNodePath path)
        => _codec.Parse(context, value, path, name: "A list value");

    internal void RequireDeclared(long value, DecodeContext context, int offset, DocumentNodePath path)
        => _codec.RequireDeclared(value, context, offset, path);
}

/// <summary>
/// A 4-byte record, such as a map coordinate of a move path. The document is the record's
/// fields with zero fields omitted.
/// </summary>
internal sealed class RecordListElement : ListElement
{
    private readonly CatalogRecordCodec _codec;

    public RecordListElement(string typeName) => _codec = new CatalogRecordCodec(typeName, size: 4);

    /// <summary>The version 3 to 4 step builds its records from this layout and does not consult the live catalog.</summary>
    internal RecordListElement(RecordTypeInfo pinned) => _codec = new CatalogRecordCodec(pinned);

    public string TypeName => _codec.TypeName;

    internal override JsonValue Write(long value, EncodeContext context, DocumentNodePath path)
    {
        byte[] bytes = IntegerBytes.Bytes(value, width: 4);
        DecodeContext stored = new(bytes, context.Schema, context.Engine, context.Profile, context.File, context.Limits);
        ImageFrame frame = Frame(path);
        DocumentSite site = frame.Document(context);
        return _codec.WriteTree(_codec.ReadImage(stored, start: 0, end: bytes.Length, frame), site) ?? throw Empty(site, at: null);
    }

    internal override long Read(JsonValue value, EncodeContext context, DocumentNodePath path)
    {
        ImageFrame frame = Frame(path);
        DocumentSite site = frame.Document(context);
        ByteBuffer buffer = new(4);
        _codec.WriteImage(_codec.ReadTree(value, site) ?? throw Empty(site, at: value), context, data: buffer, frame);
        return IntegerBytes.Read(buffer.Span, width: 4, signed: true);
    }

    private static ConversionException Empty(DocumentSite site, JsonValue? at)
        => site.Fail(Codes.MissingMember, message: "A list item stores one value.", at);

    // A list item is no property of its own.
    private static ImageFrame Frame(DocumentNodePath path) => new() { Property = null!, Id = 0, Path = path };
}
