using Aow.Formats.Json;
using Aow.Formats.Original;
using Aow.Formats.Tree;

namespace Aow.Formats.Mapping;

/// <summary>
/// How a member that holds a place of the map maps to its document form. A member that is left
/// out holds no place. The value that the original stores for "no place" is a fact of the member.
/// A value that is neither a cell nor that fact goes to the residue.
/// </summary>
internal abstract class PlaceRule
{
    /// <summary>The document value of a stored value, or null when the member is left out. An absent stored value is the corner.</summary>
    internal abstract JsonValue? Write(TreeValue? value, DocumentSite site, out JsonValue? original);

    /// <summary>The stored value of a document member and its residue. Null is an absent stored value.</summary>
    internal abstract TreeValue? Read(JsonValue? value, JsonValue? original, DocumentSite site);
}

/// <summary>
/// A place in three original properties. -1, -1, -1 is no place. A member whose default is the
/// corner leaves out 0, 0 on the first level instead.
/// </summary>
internal sealed class CoordinatePlace(CoordinateCodec codec, bool cornerIsDefault) : PlaceRule
{
    private static readonly (int X, int Y, int Level) s_none = (-1, -1, -1);

    internal override JsonValue? Write(TreeValue? value, DocumentSite site, out JsonValue? original)
    {
        JsonValue? stored = value is null ? null : codec.WriteTree(value, site);
        (int x, int y, int level) = CoordinateCodec.Parts(value as RecordNode);
        original = value is RecordNode node && CoordinateCodec.HoldsZero(node) ? stored : null;
        if ((x, y, level) == (cornerIsDefault ? default : s_none))
        {
            return null;
        }

        JsonArray? place = PlaceText.Write(x, y, level, holderLevel: site.Level);
        if (place is null)
        {
            original = stored;
        }

        return place;
    }

    internal override TreeValue? Read(JsonValue? value, JsonValue? original, DocumentSite site)
    {
        // The residue of a place that a person changed or deleted no longer describes it.
        RecordNode? stored = original is null ? null : codec.ReadTree(original, site) as RecordNode;
        if (value is null)
        {
            return stored is not null && IsLeftOut(CoordinateCodec.Parts(stored)) ? stored : cornerIsDefault ? null : codec.Node(s_none);
        }

        (JsonInteger x, JsonInteger y, JsonInteger level) = PlaceText.Read(value, site);
        TreeValue? node = codec.ReadParts(x, y, level, site);
        return stored is not null && CoordinateCodec.Parts(stored) == CoordinateCodec.Parts(node as RecordNode) ? stored : node;
    }

    private bool IsLeftOut((int X, int Y, int Level) place)
        => place == (cornerIsDefault ? default : s_none) || PlaceText.Write(place.X, place.Y, place.Level, holderLevel: null) is null;
}

/// <summary>
/// A place in one 32-bit integer: x, y and the level from the low byte up. <paramref name="absent"/>
/// is the stored number of a member that is left out. Where that is not the game's own "no place",
/// the document says "no place" with null.
/// </summary>
internal sealed class PackedPlace(IntegerCodec codec, long absent) : PlaceRule
{
    /// <summary>The number of the game's own "no place".</summary>
    internal const int None = 0xFF_FFFF;

    internal override JsonValue? Write(TreeValue? value, DocumentSite site, out JsonValue? original)
    {
        original = null;
        JsonValue? stored = value is null ? null : codec.WriteTree(value, site);
        long number = stored is JsonInteger integer ? integer.Value : 0;
        if (stored is not null && number == 0)
        {
            original = stored;
        }

        if (number == absent)
        {
            return null;
        }

        JsonArray? place = Text(number, holderLevel: site.Level);
        if (place is null && number != None)
        {
            original = stored;
        }

        return (JsonValue?)place ?? (absent == None ? null : new JsonNull());
    }

    internal override TreeValue? Read(JsonValue? value, JsonValue? original, DocumentSite site)
    {
        long number = value is null ? absent : value is JsonNull ? None : Number(value, site);
        // The residue of a place that a person changed or deleted no longer describes it.
        TreeValue? stored = original is null ? null : codec.ReadTree(original, site);
        return stored is not null && original is JsonInteger { Value: var raw } && Said(raw) == number ? stored
            : number == 0 ? null : codec.ReadTree(new JsonInteger(number), site);
    }

    // What the document says for a stored number: a cell, a member that is left out, or no place.
    private long Said(long number) => number == absent || Text(number, holderLevel: null) is not null ? number : None;

    /// <summary>The document form of a packed number, or null when it names no cell.</summary>
    internal static JsonArray? Text(long number, int? holderLevel)
        => number is < 0 or >= None ? null
            : PlaceText.Write((int)(number & 0xFF), (int)((number >> 8) & 0xFF), level: (int)(number >> 16), holderLevel);

    /// <summary>The packed number of a document place.</summary>
    internal static long Number(JsonValue value, DocumentSite site)
    {
        (JsonInteger x, JsonInteger y, JsonInteger level) = PlaceText.Read(value, site);
        return Part(x, site) | (Part(y, site) << 8) | (Part(level, site) << 16);
    }

    private static long Part(JsonInteger part, DocumentSite site) => part.Value is >= 0 and <= 0xFF
        ? part.Value
        : throw site.Fail(Codes.Range, message: "A coordinate is outside its storage range.", at: part, value: part.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), constraint: "0 to 255");
}
