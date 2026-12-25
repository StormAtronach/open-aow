using Aow.Formats.Json;
using Aow.Formats.Original;
using Aow.Formats.Schema;
using Aow.Formats.Tree;

namespace Aow.Formats.Tests;

/// <summary>
/// The document value of the stored bytes of one property with its residue, and the bytes of one
/// document value.
/// Both go through the tree, as import and export do. The owner holds the sibling integers that
/// give a value its size.
/// </summary>
internal static class OneValue
{
    internal static JsonValue Decode(DecodeContext context, SchemaProperty property, JsonObject? owner = null)
        => DecodeWithResidue(context, property, owner).Value;

    /// <summary>The document value and what $original holds for it, or null.</summary>
    internal static (JsonValue Value, JsonValue? Original) DecodeWithResidue(DecodeContext context, SchemaProperty property, JsonObject? owner = null)
    {
        ImageFrame frame = Frame(property, owner);
        TreeValue value = property.Codec.ReadImage(context, start: 0, end: context.Data.Length, frame);
        DocumentSite site = Site(frame, context: new EncodeContext(context.Schema, context.Engine, context.Profile, context.File, context.Limits), owner);
        return (property.Codec.WriteTree(value, site)!, property.Codec.WriteResidue(value, site));
    }

    internal static byte[] Encode(EncodeContext context, SchemaProperty property, JsonValue value, JsonObject? owner = null, JsonValue? original = null)
    {
        ImageFrame frame = Frame(property, owner);
        ByteBuffer data = new();
        property.Codec.WriteImage(property.Codec.ReadTree(value, site: Site(frame, context, owner, original))!, context, data, frame);
        return data.ToArray();
    }

    private static ImageFrame Frame(SchemaProperty property, JsonObject? owner) => new()
    {
        Property = property,
        Id = property.Id ?? 0,
        Path = DocumentNodePath.Root.Member(property.Name),
        Parent = Siblings(owner),
    };

    private static DocumentSite Site(ImageFrame frame, EncodeContext context, JsonObject? owner, JsonValue? original = null) => new()
    {
        Property = frame.Property,
        Path = frame.Path,
        Schema = context.Schema,
        Engine = context.Engine,
        Context = context,
        Owner = owner,
        Parent = frame.Parent,
        Original = original,
    };

    private static ObjectNode Siblings(JsonObject? owner)
    {
        ObjectNode node = new(null, slot: null);
        foreach (JsonMember member in owner?.Members ?? [])
        {
            node.Add(member.Name, new IntegerNode(4, signed: true, value: ((JsonInteger)member.Value).Value));
        }

        return node;
    }
}
