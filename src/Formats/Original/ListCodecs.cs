using System.Buffers.Binary;
using Aow.Formats.Json;

namespace Aow.Formats.Original;

/// <summary>
/// TIntegerList and TByteList streams: the default value, the 32-bit count, then the values
/// where a default value is followed by a run length. The document holds the decoded items. The
/// default is a fact of the member, and another default is residue. It is
/// <paramref name="fill"/>, or the value of <paramref name="full"/> for a list of that length,
/// behind which nothing reads. Export writes the canonical runs (Engine.pas 3499).
/// The tree holds a <see cref="Tree.DefaultListNode"/>. The direct path writes the canonical runs,
/// splitting a byte run longer than 255, and reads any run split the stream decodes.
/// From version 4 an element names the enum or the record each value is, and the schema
/// annotates the reference domain of the values. The domain changes no value.
/// </summary>
internal sealed class RunListCodec(int width, ListElement? element = null, string? domain = null, long fill = 0, (long Count, long Fill)? full = null) : PropertyCodec
{
    public int Width => width;

    /// <summary>The enum or record of each value, or null for an integer.</summary>
    public ListElement? Element { get; } = element;

    /// <summary>The reference domain of the values, an annotation only.</summary>
    public string? Domain { get; } = domain;

    private long Min => width == 1 ? 0 : int.MinValue;
    private long Max => width == 1 ? 255 : int.MaxValue;

    internal override void WriteImage(Tree.TreeValue value, EncodeContext context, ByteBuffer data, ImageFrame frame)
    {
        string name = frame.Property?.Name ?? "The value";
        if (value is not Tree.DefaultListNode node || node.Width != width)
        {
            throw context.Fail(Codes.Type, message: $"{name} is a list with a default.", at: null, frame.Path);
        }

        if (node.Items.Count > context.Limits.CollectionItems)
        {
            throw context.Fail(Codes.Limit, message: "A collection has too many items.", at: null, frame.Path, value: null, constraint: $"at most {context.Limits.CollectionItems} items");
        }

        long defaultValue = OriginalWidth.Require(context, frame.Property, path: frame.Path, value: node.Default, width, signed: width != 1);
        List<long> items = [with(node.Items.Count)];
        for (int i = 0; i < node.Items.Count; i++)
        {
            long item = node.Items[i];
            item = OriginalWidth.Require(context, frame.Property, path: frame.Path.Item(i), value: item, width, signed: width != 1);
            items.Add(item);
        }
        data.Bytes(Canonical(defaultValue, items));
    }

    internal override Tree.TreeValue ReadImage(DecodeContext context, int start, int end, ImageFrame frame)
    {
        (List<long> items, long defaultValue) = Parse(context, start, end, frame.Path);
        return new Tree.DefaultListNode(width, defaultValue: defaultValue, items);
    }

    internal override bool AcceptsDocumentArray(int version) => true;

    internal override JsonValue? DefaultDocument(Tree.DocumentSite site) => EmptyList;

    internal override JsonValue? WriteTree(Tree.TreeValue value, Tree.DocumentSite site)
    {
        Tree.DefaultListNode node = Node(value, width, site);
        if (node.Items.Count > site.Context.Limits.CollectionItems)
        {
            throw site.Fail(Codes.Limit, message: "A collection has too many items.", constraint: $"at most {site.Context.Limits.CollectionItems} items");
        }

        JsonArray array = new();
        for (int i = 0; i < node.Items.Count; i++)
        {
            long item = node.Items[i];
            if (item < Min || item > Max)
            {
                throw site.At(site.Path.Item(i), element: true).Fail(Codes.Range, message: "A list value is outside its storage range.", value: Text(item), constraint: $"{Min} to {Max}");
            }

            _ = array.Add(Value(item, context: site.Context, path: site.Path.Item(i)));
        }
        return array;
    }

    internal override JsonValue? WriteResidue(Tree.TreeValue value, Tree.DocumentSite site)
    {
        Tree.DefaultListNode node = Node(value, width, site);
        long defaultValue = node.Default;
        return defaultValue < Min || defaultValue > Max
            ? throw site.Fail(Codes.Range, message: "The default of a list is outside its storage range.", value: Text(defaultValue), constraint: $"{Min} to {Max}")
            : defaultValue == UsualDefault(node.Items.Count) ? null
            : new JsonObject().Add("default", Value(defaultValue, context: site.Context, path: site.Path));
    }

    internal override Tree.TreeValue? ReadTree(JsonValue value, Tree.DocumentSite site)
    {
        long Item(JsonValue item, Tree.DocumentSite at)
        {
            return Element is not null
                ? Element.Read(item, site.Context, at.Path)
                : item is JsonInteger n && n.Value >= Min && n.Value <= Max ? n.Value
                : throw at.Fail(item is JsonInteger ? Codes.Range : Codes.Type, message: "A list value is outside its storage range.", at: item, value: null, constraint: $"{Min} to {Max}");
        }

        if (value is not JsonArray array)
        {
            throw site.Mismatch($"{site.Property?.Name ?? "The value"} is a list of values.", at: value);
        }

        if (array.Items.Count > site.Context.Limits.CollectionItems)
        {
            throw site.Fail(Codes.Limit, message: "A collection has too many items.", at: array, value: null, constraint: $"at most {site.Context.Limits.CollectionItems} items");
        }

        long[] items = new long[array.Items.Count];
        for (int i = 0; i < items.Length; i++)
        {
            items[i] = Item(array.Items[i], at: site.At(site.Path.Item(i), element: true));
        }

        long defaultValue = (site.Original as JsonObject)?["default"] is { } stored ? Item(stored, at: site) : UsualDefault(items.Length);
        return new Tree.DefaultListNode(width, defaultValue: defaultValue, items);
    }

    private long UsualDefault(int count) => full is { } usual && usual.Count == count ? usual.Fill : fill;

    private static Tree.DefaultListNode Node(Tree.TreeValue value, int width, Tree.DocumentSite site)
        => value is Tree.DefaultListNode node && node.Width == width
            ? node
            : throw site.Mismatch($"{site.Property?.Name ?? "The value"} is a list of {width}-byte values.");

    private JsonValue Value(long value, EncodeContext context, DocumentNodePath path)
        => Element is null ? new JsonInteger(value) : Element.Write(value, context, path);

    private long Read(byte[] data, int at) => width == 1 ? data[at] : BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at, length: 4));

    /// <summary>The default and the items of a stored list.</summary>
    private (List<long> Items, long Default) Parse(DecodeContext context, int start, int end, DocumentNodePath path)
    {
        context.Need(start, count: width + 4, end, path, what: "list header");
        long defaultValue = Read(context.Data, at: start);
        int count = context.Int32(start + width);
        if (count < 0)
        {
            throw Mismatch(context, start, path, message: "A list has a negative count.");
        }

        context.CheckItems(count, offset: start, path);
        if (Element is EnumListElement defaultEnum)
        {
            defaultEnum.RequireDeclared(defaultValue, context, offset: start, path: path);
        }
        List<long> items = [with(count)];
        int at = start + width + 4;
        while (items.Count < count)
        {
            context.Need(at, count: width, end, path, what: "list item");
            long v = Read(context.Data, at);
            at += width;
            if (Element is EnumListElement itemEnum)
            {
                itemEnum.RequireDeclared(v, context, offset: at - width, path: path.Item(items.Count));
            }
            if (v == defaultValue)
            {
                context.Need(at, count: width, end, path, what: "list run");
                long run = Read(context.Data, at);
                at += width;
                if (run < 0 || items.Count + run > count)
                {
                    throw Mismatch(context, start: at, path, message: "A list run passes the stored count.");
                }

                for (long k = 0; k < run; k++)
                {
                    items.Add(defaultValue);
                }
            }
            else
            {
                items.Add(v);
            }
        }
        return (at != end ? throw Mismatch(context, start: at, path, message: "Bytes follow the list items.") : items, defaultValue);
    }

    private void Put(ByteBuffer b, long v)
    {
        if (width == 1)
        {
            b.Byte((byte)v);
        }
        else
        {
            b.Int32((int)v);
        }
    }

    private byte[] Canonical(long defaultValue, List<long> items)
    {
        ByteBuffer b = new((items.Count * width) + 8);
        Put(b, v: defaultValue);
        b.Int32(items.Count);
        int i = 0;
        while (i < items.Count)
        {
            if (items[i] == defaultValue)
            {
                int j = i;
                while (j < items.Count && items[j] == defaultValue)
                {
                    j++;
                }

                int run = j - i;
                while (width == 1 && run > 255)
                {
                    Put(b, v: defaultValue);
                    Put(b, v: 255);
                    run -= 255;
                }
                Put(b, v: defaultValue);
                Put(b, v: run);
                i = j;
            }
            else
            {
                Put(b, v: items[i++]);
            }
        }
        return b.ToArray();
    }
}

/// <summary>
/// A TUnitIndexListCollection stream (Unit.PAS 2413): one TUnitIndexList cut into groups of a
/// fixed size, where -1 is an empty entry. The image is the flat run list. The document is the
/// list of the groups, <c>[[...], ...]</c>. Each group drops its trailing -1 entries. The residue
/// holds <c>count</c> when the stored length is not the group size times the number of groups, and
/// <c>default</c> when it is not -1, the constructor's.
/// The tree holds the flat list as a <see cref="Tree.DefaultListNode"/> of width 4, and the
/// direct path writes its canonical runs.
/// </summary>
internal sealed class GroupedListCodec(int size, string? domain = null) : PropertyCodec
{
    private const long Empty = -1;

    private readonly RunListCodec _flat = new(4);

    public int Size { get; } = size;

    /// <summary>The reference domain of the values, an annotation only.</summary>
    public string? Domain { get; } = domain;

    internal override void WriteImage(Tree.TreeValue value, EncodeContext context, ByteBuffer data, ImageFrame frame)
        => _flat.WriteImage(value, context, data, frame);

    internal override Tree.TreeValue ReadImage(DecodeContext context, int start, int end, ImageFrame frame)
        => _flat.ReadImage(context, start, end, frame);

    internal override bool AcceptsDocumentArray(int version) => true;

    internal override JsonValue? DefaultDocument(Tree.DocumentSite site) => EmptyList;

    internal override JsonValue? WriteTree(Tree.TreeValue value, Tree.DocumentSite site)
    {
        Tree.DefaultListNode node = Node(value, site);
        if (node.Items.Count > site.Context.Limits.CollectionItems)
        {
            throw site.Fail(Codes.Limit, message: "A collection has too many items.", constraint: $"at most {site.Context.Limits.CollectionItems} items");
        }

        foreach (long item in node.Items)
        {
            CheckRange(item, site);
        }

        JsonArray groups = new();
        for (int from = 0; from < node.Items.Count; from += Size)
        {
            int last = Math.Min(from + Size, node.Items.Count);
            while (last > from && node.Items[last - 1] == Empty)
            {
                last--;
            }

            JsonArray group = new();
            for (int i = from; i < last; i++)
            {
                _ = group.Add(new JsonInteger(node.Items[i]));
            }

            _ = groups.Add(group);
        }

        return groups;
    }

    internal override JsonValue? WriteResidue(Tree.TreeValue value, Tree.DocumentSite site)
    {
        Tree.DefaultListNode node = Node(value, site);
        CheckRange(node.Default, site);
        JsonObject residue = new();
        if (node.Default != Empty)
        {
            _ = residue.Add("default", new JsonInteger(node.Default));
        }

        if (node.Items.Count % Size != 0)
        {
            _ = residue.Add("count", new JsonInteger(node.Items.Count));
        }

        return residue.Members.Count == 0 ? null : residue;
    }

    internal override Tree.TreeValue? ReadTree(JsonValue value, Tree.DocumentSite site)
    {
        if (value is not JsonArray groups)
        {
            throw site.Mismatch($"{site.Property?.Name ?? "The value"} is a list of groups, [[...], ...].", at: value);
        }

        long full = (long)groups.Items.Count * Size;
        if (full > site.Context.Limits.CollectionItems)
        {
            throw site.Fail(Codes.Limit, message: "A collection has too many items.", at: groups, value: Text(full), constraint: $"at most {site.Context.Limits.CollectionItems} items");
        }

        List<long> items = [with((int)full)];
        for (int i = 0; i < groups.Items.Count; i++)
        {
            Tree.DocumentSite at = site.At(site.Path.Item(i), element: true);
            JsonArray group = groups.Items[i] as JsonArray ?? throw at.Mismatch("A group is an array of values.", at: groups.Items[i]);
            if (group.Items.Count > Size)
            {
                throw at.Fail(Codes.Range, message: $"A group holds at most {Size} values.", at: group, value: Text(group.Items.Count), constraint: $"at most {Size} values");
            }

            items.AddRange(group.Items.Select((item, index) => Integer(item, site: at.At(at.Path.Item(index), element: true))));
            items.AddRange(Enumerable.Repeat(Empty, count: Size - group.Items.Count));
        }

        JsonObject? residue = site.Original as JsonObject;
        // A count that does not end inside the last group no longer describes the list.
        if (residue?["count"] is JsonInteger { Value: >= 0 } count && count.Value < full && count.Value > full - Size && items.Skip((int)count.Value).All(static item => item == Empty))
        {
            items.RemoveRange((int)count.Value, count: (int)(full - count.Value));
        }

        return new Tree.DefaultListNode(4, defaultValue: residue?["default"] is { } stored ? Integer(stored, site) : Empty, items);
    }

    private static Tree.DefaultListNode Node(Tree.TreeValue value, Tree.DocumentSite site)
        => value as Tree.DefaultListNode is { Width: 4 } node ? node : throw site.Mismatch($"{site.Property?.Name ?? "The value"} is a list of 4-byte values.");

    private static void CheckRange(long value, Tree.DocumentSite site)
    {
        if (value is < int.MinValue or > int.MaxValue)
        {
            throw site.Fail(Codes.Range, message: "A list value is a signed 32-bit integer.", value: Text(value));
        }
    }

    private static long Integer(JsonValue value, Tree.DocumentSite site) => value is JsonInteger { Value: >= int.MinValue and <= int.MaxValue } number
        ? number.Value
        : throw site.Fail(value is JsonInteger ? Codes.Range : Codes.Type, message: "A list value is a signed 32-bit integer.", at: value, value: null, constraint: $"{int.MinValue} to {int.MaxValue}");
}

/// <summary>
/// TBitList streams: a default byte, the stored count and the bit bytes, bit i in byte i >> 3 at
/// mask 1 &lt;&lt; (i and 7). The document is the list of the set indices. The count is
/// <paramref name="usualCount"/>, or the highest index rounded up to 32 when the member declares
/// none. Another count, and a default that is not false, is residue. Bits past the count in the
/// last byte equal the default bit: load refuses any other tail bit and save writes the default
/// bit.
/// </summary>
internal sealed class BitListCodec(int? usualCount = null) : PropertyCodec
{
    internal override bool AcceptsDocumentArray(int version) => true;

    internal override JsonValue? DefaultDocument(Tree.DocumentSite site) => EmptyList;

    /// <summary>The tail bits past <paramref name="count"/> in the last byte, filled with the default bit.</summary>
    internal static byte ExpectedTail(byte defaultValue, int count)
    {
        int used = count & 7;
        return used == 0 || defaultValue == 0 ? (byte)0 : (byte)(0xFF << used);
    }

    // The tree and the direct path store the default byte, the count and the set bits (PE-2c-4).
    internal override void WriteImage(Tree.TreeValue value, EncodeContext context, ByteBuffer data, ImageFrame frame)
    {
        if (value is not Tree.BitListNode node)
        {
            throw context.Fail(Codes.Type, message: $"{frame.Property.Name} is a bit list.", at: null, frame.Path);
        }

        data.Byte(node.Default);
        data.Int32(node.Count);
        data.Bytes(Bits(node));
    }

    internal override Tree.TreeValue ReadImage(DecodeContext context, int start, int end, ImageFrame frame)
    {
        context.Need(start, count: 5, end, frame.Path, what: "bit list header");
        int count = context.Int32(start + 1);
        if (count < 0 || start + 5L + ((count + 7L) >> 3) != end)
        {
            throw context.Fail(Codes.Corrupt, message: $"A bit list of {count} bits does not fill its {end - start} stored bytes.", offset: start, frame.Path);
        }

        context.CheckItems(count, offset: start, frame.Path);
        byte defaultValue = context.Data[start];
        int[] set = Unpack(defaultValue, count, bytes: context.Data.AsSpan(start + 5, length: end - start - 5), (tail, expected) => context.Fail(Codes.Range, message: "Bits past the bit list count do not match the default bit.",
            offset: end - 1, path: frame.Path.Member("bits"), value: tail, constraint: expected));
        return new Tree.BitListNode(defaultValue, count, indices: set) { ReadPast = ReadPast(context.Data, count, end) };
    }

    /// <summary>
    /// The bytes <c>TBitList.LoadFromStream</c> reads past a list of <paramref name="count"/> bits
    /// whose stored bits end at <paramref name="end"/>. <c>SetCapacity</c> rounds the capacity up
    /// to a multiple of 32 and puts the default into each new bit through <c>Put</c>, and <c>Put</c>
    /// past the count raises the count, so <c>Stream.Read(FList^, (FCount + 7) shr 3)</c> reads
    /// the bytes of the whole capacity (Engine.pas 4743 to 4789). The bytes past the stored ones
    /// are the data the stream holds next, inside or outside the owner, and a read at the end of
    /// the stream takes fewer. The stream position after the read does not matter: the storage
    /// reader seeks to each member's offset before it reads it (<c>rwStreamProc</c>, Engine.pas
    /// 10157).
    /// </summary>
    internal static ReadOnlyMemory<byte> ReadPast(byte[] data, int count, int end)
    {
        long stored = (count + 7L) >> 3;
        long read = ((count + 31L) & ~31L) >> 3;
        int taken = (int)Math.Min(read - stored, Math.Max(data.Length - end, 0));
        // A copy, so the node does not keep the whole image alive.
        return data.AsSpan(end, length: taken).ToArray();
    }

    internal override JsonValue? WriteTree(Tree.TreeValue value, Tree.DocumentSite site)
        => BitArrayCodec.Document(Node(value, site).Indices);

    internal override JsonValue? WriteResidue(Tree.TreeValue value, Tree.DocumentSite site)
    {
        Tree.BitListNode node = Node(value, site);
        JsonObject residue = new();
        if (node.Default != 0)
        {
            _ = residue.Add("default", RawBooleanCodec.Value(node.Default));
        }

        if (node.Count != UsualCount(node.Indices))
        {
            _ = residue.Add("count", new JsonInteger(node.Count));
        }

        return residue.Members.Count == 0 ? null : residue;
    }

    internal override Tree.TreeValue? ReadTree(JsonValue value, Tree.DocumentSite site)
    {
        string name = site.Property?.Name ?? "The value";
        JsonArray array = value as JsonArray ?? throw site.Mismatch($"{name} is an array of set bit indices.", at: value);
        int[] set = BitArrayCodec.ReadIndices(array, limit: site.Context.Limits.CollectionItems, site.Context, path: site.Path, name);
        JsonObject? residue = site.Original as JsonObject;
        int count = UsualCount(set);
        // A count below a set bit no longer describes the list.
        if (residue?["count"] is JsonInteger { Value: >= 0 } stored && stored.Value <= site.Context.Limits.CollectionItems && Array.TrueForAll(set, index => index < stored.Value))
        {
            count = (int)stored.Value;
        }

        byte defaultValue = residue?["default"] is { } bit ? RawBooleanCodec.ByteOf(site.Context, value: bit, site.Path, name: "default") : (byte)0;
        return new Tree.BitListNode(defaultValue, count, indices: set);
    }

    private static Tree.BitListNode Node(Tree.TreeValue value, Tree.DocumentSite site)
        => value as Tree.BitListNode ?? throw site.Mismatch($"{site.Property?.Name ?? "The value"} is a bit list.");

    private int UsualCount(IReadOnlyList<int> indices)
    {
        int needed = indices.Count == 0 ? 0 : (indices.Max() + 32) & ~31;
        return usualCount is int usual && usual >= needed ? usual : needed;
    }

    private static byte[] Bits(Tree.BitListNode node)
    {
        byte[] bits = new byte[(node.Count + 7) >> 3];
        foreach (int index in node.Indices)
        {
            bits[index >> 3] |= (byte)(1 << (index & 7));
        }

        if ((node.Count & 7) != 0 && bits.Length != 0)
        {
            bits[^1] |= ExpectedTail(node.Default, node.Count);
        }

        return bits;
    }

    private static int[] Unpack(byte defaultValue, int count, ReadOnlySpan<byte> bytes, Func<string, string, ConversionException> refuse)
    {
        int used = count & 7;
        if (used != 0 && bytes.Length != 0)
        {
            byte tail = (byte)(bytes[^1] & (byte)(0xFF << used));
            byte expected = ExpectedTail(defaultValue, count);
            if (tail != expected)
            {
                throw refuse(HexText.Encode([tail]), HexText.Encode([expected]));
            }
        }

        List<int> indices = [];
        for (int i = 0; i < count; i++)
        {
            if ((bytes[i >> 3] & (1 << (i & 7))) != 0)
            {
                indices.Add(i);
            }
        }

        return [.. indices];
    }
}
