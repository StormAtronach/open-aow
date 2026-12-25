namespace Aow.Formats.Tree;

/// <summary>
/// A whole file nested in an object (Delphi <c>TAoWCampaign</c> ids 5 and 6, the campaign map): the
/// tree of its root object, the class of that object and the profile of the file. The original
/// backend reads and writes the bytes of the file, and the document backend a nested document.
/// </summary>
public sealed class NestedDocumentNode(string profile, string className, ObjectNode root, int? compressionLevel) : TreeValue
{
    public string Profile { get; } = profile;
    public string ClassName { get; } = className;
    public ObjectNode Root { get; } = root;

    /// <summary>The CFS level of the file, or null for a file without compression.</summary>
    public int? CompressionLevel { get; } = compressionLevel;

    /// <summary>
    /// Whether the tree comes from an own document or from the game, and not from an original
    /// image. It decides how a load reads the tree (<see cref="GameFileTree.Own"/>) and is no part
    /// of the value.
    /// </summary>
    public bool Own { get; init; }

    public override bool ValueEquals(TreeValue other)
        => other is NestedDocumentNode node && node.Profile == Profile && node.ClassName == ClassName && node.CompressionLevel == CompressionLevel && node.Root.ValueEquals(Root);
}
