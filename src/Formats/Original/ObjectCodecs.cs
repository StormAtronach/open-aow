using Aow.Formats.Json;

namespace Aow.Formats.Original;

/// <summary>rwEObject: an object whose class the schema fixes. The document has no $class.</summary>
internal sealed partial class FixedObjectCodec(string className) : PropertyCodec
{
    public string ClassName { get; } = className;

    /// <summary>The first version whose items of a fixed dynamic member state their slot.</summary>
    internal const int SlotVersion = 5;
}

/// <summary>
/// rwCreateEObject: a 32-bit class id, 0 for nil, then the object. The class resolves through
/// the profile's engine table. Dynamic members (sprites, ability data, items) are created
/// objects too, with $slot where their id carries identity.
/// </summary>
internal sealed partial class CreatedObjectCodec(string? family) : PropertyCodec
{
    internal string? Family => family;
}

/// <summary>
/// rwChildren: a nested table whose entry ids are the children's slots, each a created object.
/// The document lists them in stored order with an explicit $slot.
/// </summary>
internal sealed partial class ChildrenCodec : PropertyCodec
{
    internal override bool AcceptsDocumentArray(int version) => true;
}

/// <summary>
/// TMapLevel property 6: Width times Height field images, each a 32-bit length and a field of
/// the level's field class, in engine y then x order. The document holds Fields[y][x], one row
/// per line.
/// </summary>
internal sealed partial class MapFieldsCodec : PropertyCodec
{
    internal override bool AcceptsDocumentArray(int version) => true;

    private static int Dimension(JsonObject owner, string name) => owner[name] is JsonInteger n ? (int)n.Value : 0;
}

/// <summary>
/// TAoWCampaign ids 5 and 6: the size and the bytes of a campaign map, an HSM file image as
/// SaveHSMtoStream writes it. The document holds Map, a nested document with its own
/// $container. Export compresses the payload again at the container's level.
/// </summary>
internal sealed partial class CampaignMapCodec : PropertyCodec
{
    private static HsmProfile Nested => (HsmProfile)FileProfile.Find("world-hsm")!;
}
