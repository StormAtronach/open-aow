using System.Text;

namespace Aow.Formats;

/// <summary>A JSON path such as root.Players.Children[1].Leader, built only when a diagnostic needs it.</summary>
public sealed record class DocumentNodePath
{
    // The synthesized hash takes the identity hash of the record's EqualityContract type, and game code takes no identity hash (issue 417).
    public override int GetHashCode()
        => throw new NotSupportedException("DocumentNodePath does not support identity hashing on the game thread (issue 417).");

    private readonly DocumentNodePath? _parent;
    private readonly string? _name;
    private readonly int _index;

    private DocumentNodePath(DocumentNodePath? parent, string? name, int index)
    {
        _parent = parent;
        _name = name;
        _index = index;
    }

    public static DocumentNodePath Root { get; } = new(null, name: "root", index: -1);
    public static DocumentNodePath Envelope { get; } = new(null, name: "$", index: -1);

    public static DocumentNodePath Named(string name) => new(null, name, index: -1);

    public DocumentNodePath Member(string member) => new(this, name: member, index: -1);

    public DocumentNodePath Item(int index) => new(this, name: null, index: index);

    internal bool IsRoot => _parent is null;

    /// <summary>The array index when this node is an item, and null when it is a named member.</summary>
    public int? ItemIndex => _name is null ? _index : null;

    public override string ToString()
    {
        List<DocumentNodePath> parts = [];
        for (DocumentNodePath? node = this; node is not null; node = node._parent)
        {
            parts.Add(node);
        }

        parts.Reverse();
        StringBuilder builder = new();
        foreach (DocumentNodePath node in parts)
        {
            if (node._name is not null)
            {
                if (builder.Length > 0)
                {
                    _ = builder.Append('.');
                }

                _ = builder.Append(node._name);
            }
            else
            {
                _ = builder.Append('[').Append(node._index).Append(']');
            }
        }
        return builder.ToString();
    }
}
