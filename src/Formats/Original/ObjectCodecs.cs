using Aow.Formats.Json;

namespace Aow.Formats.Original;

/// <summary>
/// rwEObject: an object whose class the schema fixes. The document has no $class. An object that
/// holds only a list is that list in the document.
/// </summary>
internal sealed partial class FixedObjectCodec(string className) : PropertyCodec
{
    public string ClassName { get; } = className;
}

/// <summary>
/// rwCreateEObject: a 32-bit class id, 0 for nil, then the object. The class resolves through
/// the profile's engine table. Dynamic members (sprites, ability data, items) are created
/// objects too. The member declares what their slot means (<see cref="Mapping.SlotForm"/>).
/// </summary>
internal sealed partial class CreatedObjectCodec(string? family) : PropertyCodec
{
    internal string? Family => family;
}

/// <summary>
/// rwChildren: a nested table whose entry ids are the children's slots, each a created object.
/// The document lists them in stored order. The class of the node declares what the slot means and
/// what the list is named.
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
    /// <summary>The member of a map level that numbers it. The places on the level leave that number out.</summary>
    internal const string LevelName = "HexLevel";

    internal override bool AcceptsDocumentArray(int version) => true;

    // A level of a map has the size of the map. A level that is a document of its own states it.
    private static int Dimension(Tree.DocumentSite site, string name)
        => site.Owner?[name] is JsonInteger stated ? (int)stated.Value : NodeDimension(site.Holder?.Parent, name);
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
