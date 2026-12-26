using Aow.Formats.Original;
using Aow.Formats.Schema;
using Aow.Formats.Tree;

namespace Aow.Formats.Mapping;

/// <summary>
/// What a level knows about one class of the objects on its cells, while it is written or read. An
/// object of a class with a layer is plain when it has nothing but its kind and the place that its
/// cell gives. A plain object is a code in the rows of the layer.
/// </summary>
internal sealed class CellClass
{
    /// <summary>The member that names the kind of a map object.</summary>
    internal const string Kind = "ResourceId";

    /// <summary>The layer of a class that has none.</summary>
    internal const int NoLayer = -1;

    private readonly SchemaProperty? _x;
    private readonly SchemaProperty? _y;
    private readonly bool _placeIsFirst;
    private readonly Dictionary<int, IntegerNode> _columns = [];
    private readonly Dictionary<int, IntegerNode> _rows = [];

    internal CellClass(string name, SchemaClass? classValue, IReadOnlyList<string> layers)
    {
        Name = name;
        Marks = classValue?.MoveMarks;
        Layer = classValue?.Layer is { } layer ? ((List<string>)[.. layers]).IndexOf(layer) : NoLayer;
        if (Layer != NoLayer)
        {
            _x = classValue!.PropertyByName("HexX");
            _y = classValue.PropertyByName("HexY");
            _placeIsFirst = _x is not null && classValue.OrdinalOf(_x.Name) < classValue.OrdinalOf(Kind);
        }
    }

    internal string Name { get; }

    /// <summary>The layer of the objects of the class, counted from the bottom.</summary>
    internal int Layer { get; }

    /// <summary>The move marks that an object of the class sets, or null.</summary>
    internal MoveMarks? Marks { get; }

    /// <summary>The kinds of the class that the layer holds.</summary>
    internal Dictionary<long, LegendEntry> Entries { get; } = [];

    /// <summary>The legend entry of an object, or null for an object with a state of its own.</summary>
    internal LegendEntry? EntryOf(ObjectNode node, int x, int y)
    {
        if (Layer == NoLayer || KindOf(node, x, y) is not long resourceId)
        {
            return null;
        }

        if (!Entries.TryGetValue(resourceId, out LegendEntry? entry))
        {
            Entries.Add(resourceId, entry = new LegendEntry(this, resourceId));
        }

        return entry;
    }

    /// <summary>The object of a kind on a cell. The original stores the cell in the objects of some classes.</summary>
    internal ObjectNode Place(IntegerNode? kind, int x, int y)
    {
        ObjectNode node = new(Name, slot: null);
        if (kind is not null && !_placeIsFirst)
        {
            node.Add(Kind, kind);
        }

        AddPart(node, property: _x, numbers: _columns, value: x);
        AddPart(node, property: _y, numbers: _rows, value: y);
        if (kind is not null && _placeIsFirst)
        {
            node.Add(Kind, kind);
        }

        return node;
    }

    /// <summary>Whether two objects of one kind on two cells are the same.</summary>
    internal bool IsSameEverywhere => _x is null && _y is null;

    private long? KindOf(ObjectNode node, int x, int y)
    {
        long kind = 0;
        int statedX = 0;
        int statedY = 0;
        foreach ((string name, TreeValue value) in node.Members)
        {
            // The original leaves out a zero. A zero that is stored is residue, and so the object is not plain.
            if (value is not IntegerNode { Value: not 0 } number)
            {
                return null;
            }

            if (name == Kind)
            {
                kind = number.Value;
            }
            else if (name == _x?.Name)
            {
                statedX = (int)number.Value;
            }
            else if (name == _y?.Name)
            {
                statedY = (int)number.Value;
            }
            else
            {
                return null;
            }
        }

        return IsSameEverywhere || (statedX == x && statedY == y) ? kind : null;
    }

    private static void AddPart(ObjectNode node, SchemaProperty? property, Dictionary<int, IntegerNode> numbers, int value)
    {
        if (property is null || value == 0)
        {
            return;
        }

        if (!numbers.TryGetValue(value, out IntegerNode? number))
        {
            numbers.Add(value, number = ((IntegerCodec)property.Codec).Node(value));
        }

        node.Add(property.Name, number);
    }
}

/// <summary>The classes of the objects on the cells of one level, each looked up once.</summary>
internal sealed class CellClasses(FormatSchema schema, SchemaClass levelClass)
{
    private readonly Dictionary<string, CellClass> _classes = [with(StringComparer.Ordinal)];

    internal IReadOnlyList<string> Layers { get; } = levelClass.Layers;

    internal CellClass Get(string name)
    {
        if (!_classes.TryGetValue(name, out CellClass? found))
        {
            _classes.Add(name, found = new CellClass(name, schema.Find(name), Layers));
        }

        return found;
    }

    /// <summary>The kinds of a layer in the order of its legend.</summary>
    internal List<LegendEntry> Legend(int layer)
        => [.. _classes.Values.Where(cellClass => cellClass.Layer == layer).OrderBy(static cellClass => cellClass.Name, comparer: StringComparer.Ordinal)
            .SelectMany(static cellClass => cellClass.Entries.Values.OrderBy(static entry => entry.ResourceId))];
}
