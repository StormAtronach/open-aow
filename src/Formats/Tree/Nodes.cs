
using System.Globalization;

using Aow.Formats.Original;

namespace Aow.Formats.Tree;

/// <summary>One value in the persistence tree. The tree has no schema.</summary>
public abstract class TreeValue
{
    /// <summary>A version 1 document has no list and no record. Nested values are checked too.</summary>
    internal virtual void RejectVersion(int version, DocumentNodePath path)
    {
    }

    internal virtual IEnumerable<(string Path, int Key)> ReferencesIn(string domain, string path) => [];

    /// <summary>
    /// Whether <paramref name="other"/> is a node of the same kind that holds the same value, with
    /// nested members, items and children equal in the same order. Two trees of one class that are
    /// equal write the same original image (<c>TEObject.Compare</c> compares those images).
    /// </summary>
    public abstract bool ValueEquals(TreeValue other);

    /// <summary>Whether two lists hold equal values in the same order.</summary>
    protected static bool ItemsEqual<T>(IReadOnlyList<T> left, IReadOnlyList<T> right, Func<T, T, bool> equal)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (int i = 0; i < left.Count; i++)
        {
            if (!equal(left[i], right[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether two member lists hold the same names with equal values in the same order.</summary>
    protected static bool MembersEqual(IReadOnlyList<(string Name, TreeValue Value)> left, IReadOnlyList<(string Name, TreeValue Value)> right)
        => ItemsEqual(left, right: right, equal: static (one, other) => one.Name == other.Name && one.Value.ValueEquals(other.Value));

    /// <summary>Whether two lists of tree values are equal item by item.</summary>
    protected static bool ValuesEqual<T>(IReadOnlyList<T> left, IReadOnlyList<T> right) where T : TreeValue
        => ItemsEqual(left, right: right, equal: static (one, other) => one.ValueEquals(other));

    /// <summary>Whether two lists of plain values are equal item by item.</summary>
    protected static bool PlainEqual<T>(IReadOnlyList<T> left, IReadOnlyList<T> right)
        => ItemsEqual(left, right: right, equal: static (one, other) => EqualityComparer<T>.Default.Equals(one, other));
}

/// <summary>A signed or unsigned integer of a fixed width. The document stores the number only.</summary>
public sealed class IntegerNode(int width, bool signed, long value, IntegerMapping mapping = IntegerMapping.None) : TreeValue
{
    internal int Width { get; } = width;
    public bool Signed { get; } = signed;
    public long Value { get; } = value;
    public IntegerMapping Mapping { get; } = mapping;

    public override bool ValueEquals(TreeValue other)
        => other is IntegerNode node && node.Width == Width && node.Signed == Signed && node.Value == Value && node.Mapping == Mapping;
}

/// <summary>
/// One enum value. The type name is the C# enum and the integer is the stored value.
/// A declared value is written as that member's name. Any other value is written as its integer.
/// </summary>
public sealed class EnumNode(string typeName, int width, bool signed, long value) : TreeValue
{
    public string TypeName { get; } = typeName;
    internal int Width { get; } = width;
    public bool Signed { get; } = signed;
    public long Value { get; } = value;

    public override bool ValueEquals(TreeValue other)
        => other is EnumNode node && node.TypeName == TypeName && node.Width == Width && node.Signed == Signed && node.Value == Value;
}

/// <summary>
/// One set. The mask is the little-endian image. Member names are stored in ascending ordinal
/// order, and an unnamed bit is stored as its integer.
/// </summary>
public sealed class SetNode(string typeName, int width, ulong mask) : TreeValue
{
    public string TypeName { get; } = typeName;
    internal int Width { get; } = width;
    internal ulong Mask { get; } = mask;

    public override bool ValueEquals(TreeValue other)
        => other is SetNode node && node.TypeName == TypeName && node.Width == Width && node.Mask == Mask;
}

/// <summary>A cross reference. Version 1 writes the key as a plain integer and keeps the domain here.</summary>
public sealed class ReferenceNode(string domain, int key) : TreeValue
{
    public string Domain { get; } = domain;
    public int Key { get; } = key;

    public override bool ValueEquals(TreeValue other)
        => other is ReferenceNode node && node.Domain == Domain && node.Key == Key;

    internal override IEnumerable<(string Path, int Key)> ReferencesIn(string domain, string path)
    {
        if (domain == Domain)
        {
            yield return (path, Key);
        }
    }
}

/// <summary>A boolean. A named false is omitted. A list item stores false.</summary>
public sealed class BooleanNode(bool value) : TreeValue
{
    public bool Value { get; } = value;

    public override bool ValueEquals(TreeValue other)
        => other is BooleanNode node && node.Value == Value;
}

/// <summary>Text that maps through code page 1252. An empty string is not stored.</summary>
public sealed class StringNode(string value) : TreeValue
{
    public string Value { get; } = value;

    public override bool ValueEquals(TreeValue other)
        => other is StringNode node && node.Value == Value;
}

/// <summary>
/// rwStrings. <see cref="Lines"/> is the line list. <see cref="RawText"/> is set when the block
/// is not an array of lines, and the document then uses $text.
/// </summary>
public sealed class LinesNode : TreeValue
{
    public IReadOnlyList<string>? Lines { get; }
    public string? RawText { get; }

    private LinesNode(IReadOnlyList<string>? lines, string? rawText)
    {
        Lines = lines;
        RawText = rawText;
    }

    public static LinesNode FromLines(IReadOnlyList<string> lines) => new(lines, rawText: null);

    internal static LinesNode FromText(string text)
    {
        List<string>? lines = StringsCodec.Lines(text);
        return lines is null ? new LinesNode(null, rawText: text) : new LinesNode(lines, rawText: null);
    }

    public override bool ValueEquals(TreeValue other)
        => other is LinesNode node && node.RawText == RawText && LinesEqual(Lines, node.Lines);

    // Two line lists, either of them absent when the block is raw text.
    internal static bool LinesEqual(IReadOnlyList<string>? left, IReadOnlyList<string>? right)
        => left is null || right is null ? left is null && right is null : PlainEqual(left, right);
}

/// <summary>rwStringsEx. The object values are signed 32-bit integers, one per line.</summary>
public sealed class LinesWithValuesNode : TreeValue
{
    public IReadOnlyList<string>? Lines { get; }
    public string? RawText { get; }
    public IReadOnlyList<int> Objects { get; }

    private LinesWithValuesNode(IReadOnlyList<string>? lines, string? rawText, IReadOnlyList<int> objects)
    {
        Lines = lines;
        RawText = rawText;
        Objects = objects;
    }

    public static LinesWithValuesNode FromLines(IReadOnlyList<string> lines, IReadOnlyList<int> objects) => new(lines, rawText: null, objects);

    internal static LinesWithValuesNode FromText(string text, IReadOnlyList<int> objects)
    {
        List<string>? lines = StringsCodec.Lines(text);
        return lines is null ? new LinesWithValuesNode(null, rawText: text, objects) : new LinesWithValuesNode(lines, rawText: null, objects);
    }

    public override bool ValueEquals(TreeValue other)
        => other is LinesWithValuesNode node && node.RawText == RawText && LinesNode.LinesEqual(Lines, node.Lines) && PlainEqual(Objects, node.Objects);
}

/// <summary>
/// Exact bytes of an rwData value, of a flood terrain grid or of a whole payload such as an ILB
/// library. Length zero of an rwData value is not stored.
/// </summary>
public sealed class BytesNode(byte[] data) : TreeValue
{
    internal byte[] Data { get; } = data;

    public override bool ValueEquals(TreeValue other)
        => other is BytesNode node && node.Data.AsSpan().SequenceEqual(Data);
}

/// <summary>
/// A single-precision float (Delphi <c>Single</c>), kept as its exact bits so a NaN payload, an
/// infinity and negative zero survive.
/// </summary>
public sealed class SingleNode(int bits) : TreeValue
{
    public int Bits { get; } = bits;

    public float Value => BitConverter.Int32BitsToSingle(Bits);

    public override bool ValueEquals(TreeValue other)
        => other is SingleNode node && node.Bits == Bits;
}

/// <summary>Pairs of signed bytes in stored order (Delphi <c>TTerrainList</c>: terrain type and overlay type).</summary>
public sealed class PairListNode(IReadOnlyList<(sbyte First, sbyte Second)> pairs) : TreeValue
{
    public IReadOnlyList<(sbyte First, sbyte Second)> Pairs { get; } = pairs;

    public override bool ValueEquals(TreeValue other)
        => other is PairListNode node && PlainEqual(Pairs, node.Pairs);
}

/// <summary>
/// The frame table of an image sequence layer (Delphi <c>TFrameTableList</c>): the stored default
/// and the image indices. The image stores every item, with no runs.
/// </summary>
public sealed record FrameTable(int Default, IReadOnlyList<int> Items)
{
    // The synthesized hash takes the identity hash of the record's EqualityContract type, and game code takes no identity hash (issue 417).
    public override int GetHashCode()
        => throw new NotSupportedException("FrameTable does not support identity hashing on the game thread (issue 417).");

    /// <summary>Whether two frame tables hold the same default and the same items.</summary>
    public bool ValueEquals(FrameTable other) => other.Default == Default && other.Items.SequenceEqual(Items);
}

/// <summary>
/// One layer of an image sequence chain (Delphi <c>TImageSequence</c>). <see cref="Mode"/> is the
/// stored <c>SequenceMode</c> byte. A layer of the modes 4 and 5 (<c>FrameTable</c> and
/// <c>RandomFrameTable</c>) stores <see cref="Frames"/>, every other layer stores none. The game
/// draws the image index of a frame-table layer at load and never reads the stored one, which the
/// image keeps for G1.
/// </summary>
public sealed record SequenceLayer
{
    // The synthesized hash takes the identity hash of the record's EqualityContract type, and game code takes no identity hash (issue 417).
    public override int GetHashCode()
        => throw new NotSupportedException("SequenceLayer does not support identity hashing on the game thread (issue 417).");

    public string Library { get; init; } = "";
    public byte Layer { get; init; }
    public byte Speed { get; init; }
    public byte Mode { get; init; }
    public int ImageIndex { get; init; }
    public int OffsetX { get; init; }
    public int OffsetY { get; init; }
    public FrameTable? Frames { get; init; }

    /// <summary>True for the modes whose layer stores a frame table.</summary>
    public static bool HasFrameTable(byte mode) => mode is 4 or 5;

    /// <summary>Whether two layers hold the same values, their frame tables item by item.</summary>
    public bool ValueEquals(SequenceLayer other)
        => this with { Frames = null } == other with { Frames = null }
            && (Frames is null || other.Frames is null ? Frames is null && other.Frames is null : Frames.ValueEquals(other.Frames));
}

/// <summary>
/// An image sequence list (Delphi <c>TImageSequenceList</c>): one entry per index, null for an
/// index without a sequence, otherwise the layers of its chain in stored order.
/// </summary>
public sealed class ImageSequenceListNode(IReadOnlyList<IReadOnlyList<SequenceLayer>?> entries) : TreeValue
{
    public IReadOnlyList<IReadOnlyList<SequenceLayer>?> Entries { get; } = entries;

    public override bool ValueEquals(TreeValue other)
        => other is ImageSequenceListNode node && ItemsEqual(Entries, right: node.Entries, equal: static (one, two) =>
            one is null || two is null ? one is null && two is null : ItemsEqual(one, right: two, equal: static (left, right) => left.ValueEquals(right)));
}

/// <summary>A stored null, the class id 0 of rwCreateEObject.</summary>
public sealed class NullNode : TreeValue
{
    public static NullNode Instance { get; } = new();

    public override bool ValueEquals(TreeValue other) => other is NullNode;
}

/// <summary>
/// One object. <see cref="ClassName"/> is set for a created object and a child. <see cref="Slot"/>
/// is the child's $slot. Members stay in call order. The document backend reorders them.
/// </summary>
public sealed class ObjectNode(string? className, int? slot) : TreeValue
{
    private readonly List<(string Name, TreeValue Value)> _members = [];

    public string? ClassName { get; } = className;
    public int? Slot { get; } = slot;
    public IReadOnlyList<(string Name, TreeValue Value)> Members => _members;

    public override bool ValueEquals(TreeValue other)
        => other is ObjectNode node && node.ClassName == ClassName && node.Slot == Slot && MembersEqual(Members, node.Members);

    internal void Add(string name, TreeValue value) => _members.Add((name, value));

    internal bool Remove(string name)
    {
        for (int index = 0; index < _members.Count; index++)
        {
            if (_members[index].Name == name)
            {
                _members.RemoveAt(index);
                return true;
            }
        }

        return false;
    }

    public TreeValue? Find(string name)
    {
        foreach ((string? member, TreeValue? value) in _members)
        {
            if (member == name)
            {
                return value;
            }
        }

        return null;
    }

    /// <summary>Every reference of <paramref name="domain"/> under this object, with its path.</summary>
    public IEnumerable<(string Path, int Key)> References(string domain)
    {
        foreach ((string? name, TreeValue? value) in _members)
        {
            foreach ((string Path, int Key) hit in value.ReferencesIn(domain, path: name))
            {
                yield return hit;
            }
        }
    }

    internal override void RejectVersion(int version, DocumentNodePath path)
    {
        foreach ((string? name, TreeValue? value) in _members)
        {
            value.RejectVersion(version, path: path.Member(name));
        }
    }

    internal override IEnumerable<(string Path, int Key)> ReferencesIn(string domain, string path)
    {
        foreach ((string? name, TreeValue? value) in _members)
        {
            foreach ((string Path, int Key) hit in value.ReferencesIn(domain, path: $"{path}.{name}"))
            {
                yield return hit;
            }
        }
    }
}

/// <summary>Named fields with no class and no slot. Version 1 refuses a record.</summary>
public sealed class RecordNode : TreeValue
{
    private readonly List<(string Name, TreeValue Value)> _members = [];

    public IReadOnlyList<(string Name, TreeValue Value)> Members => _members;

    public override bool ValueEquals(TreeValue other)
        => other is RecordNode node && MembersEqual(Members, node.Members);

    internal void Add(string name, TreeValue value) => _members.Add((name, value));

    public TreeValue? Find(string name)
    {
        foreach ((string? member, TreeValue? value) in _members)
        {
            if (member == name)
            {
                return value;
            }
        }

        return null;
    }

    internal override void RejectVersion(int version, DocumentNodePath path)
    {
        if (version < 3)
        {
            throw TreeErrors.Fail(Codes.Type, message: string.Create(CultureInfo.InvariantCulture, handler: $"Version {version} does not store a record."), path);
        }

        foreach ((string? name, TreeValue? value) in _members)
        {
            value.RejectVersion(version, path: path.Member(name));
        }
    }

    internal override IEnumerable<(string Path, int Key)> ReferencesIn(string domain, string path)
    {
        foreach ((string? name, TreeValue? value) in _members)
        {
            foreach ((string Path, int Key) hit in value.ReferencesIn(domain, path: $"{path}.{name}"))
            {
                yield return hit;
            }
        }
    }
}

/// <summary>
/// Set bits of a counted bit array, in ascending index order, covering every bit of the stored
/// bytes (bits 0 to <c>((count + 7) &amp; ~7) - 1</c>). Version 1 and version 2 refuse the shape.
/// </summary>
public sealed class BitArrayNode(int count, int[] indices) : TreeValue
{
    public int Count { get; } = count;
    public IReadOnlyList<int> Indices { get; } = indices;

    public override bool ValueEquals(TreeValue other)
        => other is BitArrayNode node && node.Count == Count && PlainEqual(Indices, node.Indices);

    internal override void RejectVersion(int version, DocumentNodePath path)
    {
        if (version < 3)
        {
            throw TreeErrors.Fail(Codes.Type, message: string.Create(CultureInfo.InvariantCulture, handler: $"Version {version} does not store a bit array."), path);
        }
    }
}

/// <summary>
/// A bit list (Delphi <c>TBitList</c>): the stored default byte, the count and the set bits below
/// the count in ascending order. Bits past the count in the last byte equal the default bit.
/// Since PE-2c-4 the backends store it, and since PE-2c-5 <see cref="IPersister.BitList"/> moves it.
/// </summary>
public sealed class BitListNode(byte defaultValue, int count, int[] indices) : TreeValue
{
    public byte Default { get; } = defaultValue;
    public int Count { get; } = count;
    public IReadOnlyList<int> Indices { get; } = indices;

    /// <summary>
    /// The bytes <c>TBitList.LoadFromStream</c> reads past the stored bits, taken from the image
    /// the node was read from: the stored data that follows the list, up to 3 bytes, fewer at the
    /// end of the image. Empty when the count fills its 32-bit words. Null when the node was not
    /// read from an image. It is load state, not stored state: no backend writes it and
    /// <see cref="ValueEquals"/> ignores it. Only a load that emulates the original's bugs puts
    /// these bytes into the list (deviations.md).
    /// </summary>
    public ReadOnlyMemory<byte>? ReadPast { get; init; }

    public override bool ValueEquals(TreeValue other)
        => other is BitListNode node && node.Default == Default && node.Count == Count && PlainEqual(Indices, node.Indices);
}

/// <summary>
/// The image of a bit list (Delphi <c>TBitList</c>) as <c>SaveToStream</c> writes it: the default
/// byte, the count, and the <c>(count + 7) &gt;&gt; 3</c> bit bytes, bit i in byte <c>i &gt;&gt; 3</c>
/// at mask <c>1 &lt;&lt; (i and 7)</c>. Bits past the count in the last byte equal the default bit.
/// <see cref="ReadPast"/> is the <see cref="BitListNode.ReadPast"/> of the node a load read, the
/// bytes the stream load takes past the stored bits, and null when no image supplied them.
/// Equality compares the default, the count and the bit bytes, and ignores
/// <see cref="ReadPast"/> as the node's value equality does, so a load from an image and a load
/// from a document of one list give equal images.
/// </summary>
public sealed record BitListImage(byte Default, int Count, byte[] Bits, ReadOnlyMemory<byte>? ReadPast = null)
{
    public bool Equals(BitListImage? other)
        => other is not null && other.Default == Default && other.Count == Count && other.Bits.AsSpan().SequenceEqual(Bits);

    public override int GetHashCode()
    {
        HashCode hash = new();
        hash.Add(Default);
        hash.Add(Count);
        hash.AddBytes(Bits);
        return hash.ToHashCode();
    }
}

/// <summary>
/// A list with a stored default (Delphi <c>TIntegerList</c> and <c>TByteList</c>). Width 4 holds
/// signed 32-bit values and width 1 unsigned bytes. A read past the end of the list returns the
/// default, so the default is state and is stored with the items.
/// </summary>
public sealed class DefaultListNode(int width, long defaultValue, IReadOnlyList<long> items) : TreeValue
{
    internal int Width { get; } = width;
    public long Default { get; } = defaultValue;
    public IReadOnlyList<long> Items { get; } = items;

    public override bool ValueEquals(TreeValue other)
        => other is DefaultListNode node && node.Width == Width && node.Default == Default && PlainEqual(Items, node.Items);
}

/// <summary>One slot of a keyed dynamic member: an object node or the stored null.</summary>
public readonly record struct SlotEntry(int Slot, TreeValue Value)
{
    // The default hash reaches the identity hash of a reference field, and game code takes no identity hash (issue 417).
    public override int GetHashCode()
        => throw new NotSupportedException("SlotEntry does not support identity hashing on the game thread (issue 417).");
}

/// <summary>
/// The objects of a keyed dynamic member, in stored order. The slot is the stored id less the
/// member's slot base, so it carries the object's identity. A slot of a created member holds an
/// object node with a class name, or <see cref="NullNode"/> for a stored null. A slot of a fixed
/// member (Delphi <c>TAbilityControl</c> and <c>TSpellControl</c>) holds an object node without a
/// class name, whose class the schema fixes.
/// </summary>
public sealed class SlotListNode : TreeValue
{
    private const int DictionaryThreshold = 32;

    private readonly List<SlotEntry> _entries = [];
    private Dictionary<int, TreeValue>? _bySlot;

    public IReadOnlyList<SlotEntry> Entries => _entries;

    public override bool ValueEquals(TreeValue other)
        => other is SlotListNode node && ItemsEqual(Entries, right: node.Entries, equal: static (one, two) => one.Slot == two.Slot && one.Value.ValueEquals(two.Value));

    internal void Add(int slot, TreeValue value)
    {
        _entries.Add(new SlotEntry(slot, value));
        _ = _bySlot?.TryAdd(slot, value);
    }

    /// <summary>The value stored at <paramref name="slot"/>, or null when the slot is absent.</summary>
    public TreeValue? Find(int slot)
    {
        if (_entries.Count < DictionaryThreshold)
        {
            foreach (SlotEntry entry in _entries)
            {
                if (entry.Slot == slot)
                {
                    return entry.Value;
                }
            }

            return null;
        }

        if (_bySlot is null)
        {
            _bySlot = [with(_entries.Count)];
            foreach (SlotEntry entry in _entries)
            {
                _ = _bySlot.TryAdd(entry.Slot, entry.Value);
            }
        }

        return _bySlot.GetValueOrDefault(slot);
    }

    internal override void RejectVersion(int version, DocumentNodePath path)
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            _entries[i].Value.RejectVersion(version, path: path.Item(i));
        }
    }

    internal override IEnumerable<(string Path, int Key)> ReferencesIn(string domain, string path)
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            foreach ((string Path, int Key) hit in _entries[i].Value.ReferencesIn(domain, path: string.Create(CultureInfo.InvariantCulture, handler: $"{path}[{i}]")))
            {
                yield return hit;
            }
        }
    }
}

/// <summary>
/// The fields of a map level (Delphi <c>TMapLevel</c> property 6): <see cref="Height"/> rows of
/// <see cref="Width"/> fixed objects of the level's field class, stored row after row. A field
/// carries no class name and no slot.
/// </summary>
public sealed class GridNode(int width, int height, IReadOnlyList<ObjectNode> fields) : TreeValue
{
    public int Width { get; } = width;
    public int Height { get; } = height;

    /// <summary>The fields in row order: the field at x, y is at <c>y * Width + x</c>.</summary>
    public IReadOnlyList<ObjectNode> Fields { get; } = fields;

    public override bool ValueEquals(TreeValue other)
        => other is GridNode node && node.Width == Width && node.Height == Height && ValuesEqual(Fields, node.Fields);

    internal override void RejectVersion(int version, DocumentNodePath path)
    {
        for (int i = 0; i < Fields.Count; i++)
        {
            int y = Math.DivRem(i, Width, result: out int x);
            Fields[i].RejectVersion(version, path: path.Item(y).Item(x));
        }
    }

    internal override IEnumerable<(string Path, int Key)> ReferencesIn(string domain, string path)
    {
        for (int i = 0; i < Fields.Count; i++)
        {
            int y = Math.DivRem(i, Width, result: out int x);
            foreach ((string Path, int Key) hit in Fields[i].ReferencesIn(domain, path: string.Create(CultureInfo.InvariantCulture, handler: $"{path}[{y}][{x}]")))
            {
                yield return hit;
            }
        }
    }
}

/// <summary>
/// The created objects of a dynamic member without slots (Delphi <c>TMapField</c> sprites, ids 50
/// and on), in stored order. An item is an object node with a class name and no slot, or
/// <see cref="NullNode"/> for a stored null.
/// </summary>
public sealed class SequenceNode(IReadOnlyList<TreeValue> items) : TreeValue
{
    public IReadOnlyList<TreeValue> Items { get; } = items;

    public override bool ValueEquals(TreeValue other)
        => other is SequenceNode node && ValuesEqual(Items, node.Items);

    internal override void RejectVersion(int version, DocumentNodePath path)
    {
        for (int i = 0; i < Items.Count; i++)
        {
            Items[i].RejectVersion(version, path: path.Item(i));
        }
    }

    internal override IEnumerable<(string Path, int Key)> ReferencesIn(string domain, string path)
    {
        for (int i = 0; i < Items.Count; i++)
        {
            foreach ((string Path, int Key) hit in Items[i].ReferencesIn(domain, path: string.Create(CultureInfo.InvariantCulture, handler: $"{path}[{i}]")))
            {
                yield return hit;
            }
        }
    }
}

/// <summary>
/// A whole original file nested in an object (Delphi <c>TAoWCampaign</c> ids 5 and 6, the campaign
/// map): the file's bytes and the name of the profile that reads them. The document holds the
/// file as a nested document of that profile.
/// </summary>
public sealed class NestedDocumentNode(string profile, byte[] image) : TreeValue
{
    public string Profile { get; } = profile;
    internal byte[] Image { get; } = image;

    public override bool ValueEquals(TreeValue other)
        => other is NestedDocumentNode node && node.Profile == Profile && node.Image.AsSpan().SequenceEqual(Image);
}

/// <summary>A variable-length list. Version 1 refuses it. It is not the children of a node.</summary>
public sealed class ListNode : TreeValue
{
    public List<TreeValue> Items { get; } = [];

    public override bool ValueEquals(TreeValue other)
        => other is ListNode node && ValuesEqual(Items, node.Items);

    internal override void RejectVersion(int version, DocumentNodePath path)
    {
        if (version == 1)
        {
            throw TreeErrors.Fail(Codes.Type, message: "Version 1 does not store a list.", path);
        }

        for (int i = 0; i < Items.Count; i++)
        {
            Items[i].RejectVersion(version, path: path.Item(i));
        }
    }

    internal override IEnumerable<(string Path, int Key)> ReferencesIn(string domain, string path)
    {
        for (int i = 0; i < Items.Count; i++)
        {
            foreach ((string Path, int Key) hit in Items[i].ReferencesIn(domain, path: string.Create(CultureInfo.InvariantCulture, handler: $"{path}[{i}]")))
            {
                yield return hit;
            }
        }
    }
}

/// <summary>rwChildren. Each child carries its class name and slot. Version 1 stores this shape.</summary>
public sealed class ChildListNode(IReadOnlyList<ObjectNode> children) : TreeValue
{
    public IReadOnlyList<ObjectNode> Children { get; } = children;

    public override bool ValueEquals(TreeValue other)
        => other is ChildListNode node && ValuesEqual(Children, node.Children);

    internal override void RejectVersion(int version, DocumentNodePath path)
    {
        for (int i = 0; i < Children.Count; i++)
        {
            Children[i].RejectVersion(version, path: path.Item(i));
        }
    }

    internal override IEnumerable<(string Path, int Key)> ReferencesIn(string domain, string path)
    {
        for (int i = 0; i < Children.Count; i++)
        {
            foreach ((string Path, int Key) hit in Children[i].ReferencesIn(domain, path: string.Create(CultureInfo.InvariantCulture, handler: $"{path}[{i}]")))
            {
                yield return hit;
            }
        }
    }
}
