using System.Text;
using Aow.Formats.Json;
using Aow.Formats.Mapping;
using Aow.Formats.Schema;
using Aow.Formats.Tree;

namespace Aow.Formats.Original;

/// <summary>Lowercase hexadecimal, the document form of raw bytes.</summary>
internal static class HexText
{
    public static bool IsLowerHex(string text)
        => text.Length % 2 == 0 && text.All(static character => character is (>= '0' and <= '9') or (>= 'a' and <= 'f'));

    public static byte[] Decode(string text) => Convert.FromHexString(text);

    public static string Encode(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(bytes);
}

internal sealed partial class IntegerCodec
{
    private long ModelMin => width == 4 && !signed ? 0 : int.MinValue;

    private long ModelMax => width == 4 && !signed ? uint.MaxValue : int.MaxValue;

    internal override JsonValue? WriteTree(TreeValue value, DocumentSite site)
    {
        long number;
        if (value is IntegerNode integer)
        {
            if (integer.Width != width || integer.Signed != LogicalSigned || integer.Mapping != Mapping)
            {
                throw site.Mismatch($"{Name(site)} is an integer.");
            }

            number = integer.Value;
        }
        else if (value is ReferenceNode reference && width == 4 && signed)
        {
            if (domain is not null && reference.Domain != domain)
            {
                throw site.Fail(Codes.Reference, message: $"{Name(site)} is in domain {reference.Domain}.", value: reference.Domain, constraint: domain);
            }

            number = reference.Key;
        }
        else
        {
            throw site.Mismatch($"{Name(site)} is an integer.");
        }

        return number < ModelMin || number > ModelMax
            ? throw site.Fail(Codes.Range, message: $"{Name(site)} is outside its model range.", value: Text(number), constraint: $"{ModelMin} to {ModelMax}")
            : (JsonValue)new JsonInteger(number);
    }

    internal override TreeValue? ReadTree(JsonValue value, DocumentSite site)
    {
        return value is not JsonInteger number
            ? throw site.Mismatch($"{Name(site)} is an integer.", at: value)
            : number.Value < ModelMin || number.Value > ModelMax
            ? throw site.Fail(Codes.Range, message: $"{Name(site)} is outside its model range.", at: value, value: Text(number.Value), constraint: $"{ModelMin} to {ModelMax}")
            : domain is not null ? new ReferenceNode(domain, key: (int)number.Value) : Node(number.Value);
    }

    /// <summary>The tree value of a number of this kind.</summary>
    internal IntegerNode Node(long value) => new(width, signed: LogicalSigned, value, Mapping);

    private static string Name(DocumentSite site) => site.Property?.Name ?? "The value";
}

internal sealed partial class BooleanCodec
{
    internal override bool StoresImage(TreeValue value) => value is not BooleanNode { Value: false };

    internal override JsonValue? WriteTree(TreeValue value, DocumentSite site)
    {
        return value is not BooleanNode node
            ? throw site.Mismatch($"{site.Property?.Name ?? "The value"} is a boolean.")
            : !node.Value && !site.Element ? null : (JsonValue)new JsonBoolean(node.Value);
    }

    internal override TreeValue? ReadTree(JsonValue value, DocumentSite site)
    {
        return value is not JsonBoolean node
            ? throw site.Mismatch($"{site.Property?.Name ?? "The value"} is a boolean.", at: value)
            : !node.Value && !site.Element ? null : (TreeValue)new BooleanNode(node.Value);
    }
}

internal sealed partial class StringCodec
{
    internal override JsonValue? WriteTree(TreeValue value, DocumentSite site)
    {
        if (value is not StringNode node)
        {
            throw site.Mismatch($"{site.Property?.Name ?? "The value"} is a string.");
        }

        site.RequireText(node.Value);
        return new JsonString(node.Value);
    }

    internal override TreeValue? ReadTree(JsonValue value, DocumentSite site)
    {
        if (value is not JsonString text)
        {
            throw site.Mismatch($"{site.Property?.Name ?? "The value"} is a string.", at: value);
        }

        site.RequireText(text.Value, at: text);
        return new StringNode(text.Value);
    }
}

internal partial class StringsCodec
{
    internal override bool AcceptsDocumentArray(int version) => true;

    internal override JsonValue? WriteTree(TreeValue value, DocumentSite site)
    {
        if (value is not LinesNode node)
        {
            throw site.Mismatch($"{site.Property?.Name ?? "The value"} is lines.");
        }

        string text = node.RawText ?? Join(node.Lines ?? []);
        site.RequireText(text);
        return TextValue(text);
    }

    internal override TreeValue? ReadTree(JsonValue value, DocumentSite site)
    {
        if (value is JsonObject objectValue)
        {
            CheckOnly(site.Context, objectValue, site.Path, "$text");
        }

        string text = TextOf(site.Context, value, site.Path, lines: out _);
        site.RequireText(text, at: value);
        return LinesNode.FromText(text);
    }

    internal static string Join(IReadOnlyList<string> lines)
    {
        StringBuilder builder = new();
        foreach (string line in lines)
        {
            _ = builder.Append(line).Append("\r\n");
        }

        return builder.ToString();
    }
}

internal sealed partial class StringsWithValuesCodec
{
    internal override JsonValue? WriteTree(TreeValue value, DocumentSite site)
    {
        if (value is not LinesWithValuesNode node)
        {
            throw site.Mismatch($"{site.Property?.Name ?? "The value"} is lines with objects.");
        }

        string text = node.RawText ?? Join(node.Lines ?? []);
        int lines = LineCount(text);
        if (lines != node.Objects.Count)
        {
            throw site.Fail(Codes.Corrupt, message: $"The text has {lines} lines and {node.Objects.Count} object values.");
        }

        site.RequireText(text);
        JsonArray objects = new();
        objects.Items.AddRange(node.Objects.Select(static item => new JsonInteger(item)));
        // The document stores an array only when the block rule reproduces the bytes. A line that
        // holds CR, LF or NUL stays $text, the same choice ReadImage makes for the engine image.
        List<string>? canonical = node.RawText is null ? Lines(text) : null;
        if (canonical is null)
        {
            return new JsonObject().Add("$text", new JsonString(text)).Add("objects", objects);
        }

        JsonArray array = new();
        array.Items.AddRange(canonical.Select(static line => new JsonString(line)));

        return new JsonObject().Add("lines", array).Add("objects", objects);
    }

    internal override TreeValue? ReadTree(JsonValue value, DocumentSite site)
    {
        if (value is not JsonObject objectValue)
        {
            throw site.Mismatch($"{site.Property?.Name ?? "The value"} is an object with lines or $text, and objects.", at: value);
        }

        (string? text, List<int>? ids) = ReadMembers(site.Context, objectValue, site.Path);
        site.RequireText(text, at: value);
        return LinesWithValuesNode.FromText(text, objects: ids);
    }
}

internal sealed partial class DataCodec
{
    internal override JsonValue? WriteTree(TreeValue value, DocumentSite site)
    {
        return value is not BytesNode node
            ? throw site.Mismatch($"{site.Property?.Name ?? "The value"} is lowercase hexadecimal bytes.")
            : Size is int n && node.Data.Length != n
            ? throw site.Fail(Codes.Range, message: $"{site.Property?.Name ?? "The value"} holds exactly {n} bytes.", value: Text(node.Data.Length), constraint: $"{n} bytes")
            : node.Data.Length > site.Context.Limits.DecompressedBytes
            ? throw site.Fail(Codes.Limit, message: "A payload is too large.")
            : (JsonValue)new JsonString(HexText.Encode(node.Data));
    }

    internal override TreeValue? ReadTree(JsonValue value, DocumentSite site)
    {
        if (value is not JsonString text || !HexText.IsLowerHex(text.Value))
        {
            throw site.Mismatch($"{site.Property?.Name ?? "The value"} is lowercase hexadecimal bytes.", at: value);
        }

        if (text.Value.Length / 2 > site.Context.Limits.DecompressedBytes)
        {
            throw site.Fail(Codes.Limit, message: "A payload is too large.", at: text);
        }

        byte[] bytes = HexText.Decode(text.Value);
        return Size is int n && bytes.Length != n
            ? throw site.Fail(Codes.Range, message: $"{site.Property?.Name ?? "The value"} holds exactly {n} bytes.", at: text, value: Text(bytes.Length), constraint: $"{n} bytes")
            : (TreeValue)new BytesNode(bytes);
    }
}

internal sealed partial class FixedObjectCodec
{
    internal override void WriteImage(TreeValue value, EncodeContext context, ByteBuffer data, ImageFrame frame)
    {
        if (value is not ObjectNode node)
        {
            throw context.Fail(Codes.Type, message: $"{frame.Property.Name} is an object.", at: null, frame.Path);
        }

        ImageTree.WriteBody(node, classValue: context.Schema.Get(ClassName), context, data, frame.Path, allowIdentity: false);
    }

    internal override TreeValue ReadImage(DecodeContext context, int start, int end, ImageFrame frame)
        => ImageTree.ReadBody(context, start, end, classValue: context.Schema.Get(ClassName), frame.Path, className: null, slot: null);

    internal override JsonValue? DefaultDocument(DocumentSite site) => site.Schema.Get(ClassName) is { IsPlainList: true, Slots: not NamedSlots } ? EmptyList : EmptyObject;

    internal override bool AcceptsDocumentArray(int version) => true;

    // A plain list is its list, unless the object around it has residue.
    internal override JsonValue? WriteTree(TreeValue value, DocumentSite site)
    {
        if (value is not ObjectNode node)
        {
            throw site.Mismatch($"{site.Property?.Name ?? "The value"} is an object.");
        }

        SchemaClass classValue = site.Schema.Get(ClassName);
        JsonObject json = DocumentBackend.WriteObject(node, classValue, site: classValue.IsPlainList ? site.AsPlainList() : site, created: false);
        return !classValue.IsPlainList ? json
            : json.Members.Count == 0 ? DefaultDocument(site)
            : json.Members is [{ } only] && only.Name == classValue.ListName ? only.Value : json;
    }

    internal override TreeValue? ReadTree(JsonValue value, DocumentSite site)
    {
        SchemaClass classValue = site.Schema.Get(ClassName);
        if (classValue.IsPlainList && !(value is JsonObject around && (around.Find(Residue.Member) is not null || around.Find(classValue.ListName) is not null)))
        {
            JsonObject wrapper = new JsonObject { Span = value.Span }.Add(classValue.ListName, value);
            return DocumentBackend.ReadObject(wrapper, classValue, site: site.AsPlainList(), created: false);
        }

        return value is not JsonObject objectValue
            ? throw site.Mismatch($"{site.Property?.Name ?? "The value"} is an object.", at: value)
            : (TreeValue)DocumentBackend.ReadObject(objectValue, classValue, site, created: false);
    }

    // A fixed dynamic member (TAbilityControl, TSpellControl) stores each object at its slot plus the
    // slot base, as rwEObject stores one, with no class id. The object is never nil.
    internal override void WriteSlotsImage(TreeValue value, EncodeContext context, ObjectWriter writer, ImageFrame frame)
    {
        string name = frame.Property.Name;
        if (frame.Property.SlotBase is not int slotBase)
        {
            throw context.Fail(Codes.Type, message: $"{name} has no slot base.", at: null, path: frame.Path);
        }

        if (value is not SlotListNode node)
        {
            throw context.Fail(Codes.Type, message: $"{name} is fixed objects at slots.", at: null, path: frame.Path);
        }

        if (node.Entries.Count > context.Limits.CollectionItems)
        {
            throw context.Fail(Codes.Limit, message: "A collection has too many items.", at: null, path: frame.Path, value: null, constraint: $"at most {context.Limits.CollectionItems} items");
        }

        SchemaClass classValue = context.Schema.Get(ClassName);
        HashSet<int> used = [];
        for (int i = 0; i < node.Entries.Count; i++)
        {
            (int slot, TreeValue? item) = node.Entries[i];
            DocumentNodePath itemPath = frame.Property.Slots.ItemPath(frame.Path, position: i, slot, count: node.Entries.Count);
            long id = (long)slot + slotBase;
            if (slot < 0 || id < frame.Property.DynamicMinimum!.Value || id > int.MaxValue)
            {
                throw context.Fail(Codes.Range, message: "The slot is outside the stored id range.", at: null, path: itemPath, value: Text(slot));
            }

            if (!used.Add(slot))
            {
                throw context.Fail(Codes.Slot, message: $"Slot {Text(slot)} of {name} is declared twice.", at: null, path: itemPath);
            }

            if (item is not ObjectNode { ClassName: null } objectNode || (objectNode.Slot is int stated && stated != slot))
            {
                throw context.Fail(Codes.Type, message: $"An item of {name} is a fixed object at its slot.", at: null, path: itemPath);
            }

            writer.Begin((int)id, prop: frame.Property, elementIndex: i);
            ImageTree.WriteBody(objectNode, classValue, context, writer.Data, path: itemPath, allowIdentity: true);
            writer.End();
        }
    }

    internal override TreeValue ReadSlotsImage(DecodeContext context, IReadOnlyList<SlotImage> entries, ImageFrame frame)
    {
        if (frame.Property.SlotBase is not int slotBase)
        {
            throw context.Fail(Codes.Type, message: $"{frame.Property.Name} has no slot base.", offset: entries[0].Start, frame.Path);
        }

        context.CheckItems(entries.Count, offset: entries[0].Start, frame.Path);
        SchemaClass classValue = context.Schema.Get(ClassName);
        SlotListNode node = new();
        for (int i = 0; i < entries.Count; i++)
        {
            (int id, int start, int end) = entries[i];
            context.CheckSlot(id - slotBase, offset: start, path: frame.Path.Item(i));
            node.Add(id - slotBase, value: ImageTree.ReadBody(context, start, end, classValue, path: frame.Path.Item(i), className: null, slot: id - slotBase));
        }
        return node;
    }

    internal override JsonValue WriteSlotsTree(TreeValue value, DocumentSite site)
    {
        SchemaClass classValue = site.Schema.Get(ClassName);
        return SlotDocument.Write(value, site, writeItem: (item, at, mark) => item is ObjectNode { ClassName: null } node
            ? DocumentBackend.WriteObject(node, classValue, site: at, created: false, mark)
            : throw at.Mismatch($"An item of {site.Property!.Name} is a fixed object at its slot."));
    }

    internal override TreeValue ReadSlotsTree(JsonValue value, DocumentSite site)
    {
        SchemaClass classValue = site.Schema.Get(ClassName);
        return SlotDocument.Read(value, site, readItem: (item, at, slot) => DocumentBackend.ReadObject(item, classValue, site: at, created: false, slot, site.Property!.Slots.KeyName));
    }
}

internal sealed partial class CreatedObjectCodec
{
    internal override void WriteImage(TreeValue value, EncodeContext context, ByteBuffer data, ImageFrame frame)
    {
        if (value is NullNode)
        {
            data.Int32(0);
            return;
        }
        if (value is not ObjectNode node || node.ClassName is not string name)
        {
            throw context.Fail(Codes.Type, message: $"{frame.Property.Name} is an object or null.", at: null, frame.Path);
        }

        SchemaClass classValue = Resolve(context, name, frame);
        (string Rule, SchemaClass Shape)? shape = context.Schema.LegacyShape($"{frame.Property.Owner.Name}.{frame.Property.Name}", className: classValue.Name);
        data.Int32(classValue.Id!.Value);
        ImageTree.WriteBody(node, classValue: shape?.Shape ?? classValue, context, data, frame.Path, allowIdentity: true);
    }

    internal override TreeValue ReadImage(DecodeContext context, int start, int end, ImageFrame frame)
        => ReadCreated(context, start, end, frame, slot: null);

    // A keyed member's entry stores the same image as a created object. Its id less the slot base is the slot.
    internal override void WriteSlotsImage(TreeValue value, EncodeContext context, ObjectWriter writer, ImageFrame frame)
    {
        if (frame.Property.SlotBase is not int slotBase)
        {
            WriteSequenceImage(value, context, writer, frame);
            return;
        }
        string name = frame.Property.Name;
        if (value is not SlotListNode node)
        {
            throw context.Fail(Codes.Type, message: $"{name} is created objects at slots.", at: null, frame.Path);
        }

        if (node.Entries.Count > context.Limits.CollectionItems)
        {
            throw context.Fail(Codes.Limit, message: "A collection has too many items.", at: null, frame.Path, value: null, constraint: $"at most {context.Limits.CollectionItems} items");
        }

        HashSet<int> used = [];
        for (int i = 0; i < node.Entries.Count; i++)
        {
            (int slot, TreeValue? item) = node.Entries[i];
            DocumentNodePath itemPath = frame.Property.Slots.ItemPath(frame.Path, position: i, slot, count: node.Entries.Count);
            long id = (long)slot + slotBase;
            if (slot < 0 || id < frame.Property.DynamicMinimum!.Value || id > int.MaxValue)
            {
                throw context.Fail(Codes.Range, message: "The slot is outside the stored id range.", at: null, path: itemPath, value: Text(slot));
            }

            if (!used.Add(slot))
            {
                throw context.Fail(Codes.Slot, message: $"Slot {Text(slot)} of {name} is declared twice.", at: null, path: itemPath);
            }

            if (item is ObjectNode { Slot: int stated } && stated != slot)
            {
                throw context.Fail(Codes.Slot, message: $"An item of {name} states slot {Text(stated)} at slot {Text(slot)}.", at: null, path: itemPath);
            }

            writer.Begin((int)id, prop: frame.Property, elementIndex: i);
            WriteImage(item, context, writer.Data, frame: new ImageFrame { Property = frame.Property, Id = (int)id, Path = itemPath, Parent = frame.Parent });
            writer.End();
        }
    }

    internal override TreeValue ReadSlotsImage(DecodeContext context, IReadOnlyList<SlotImage> entries, ImageFrame frame)
    {
        if (frame.Property.SlotBase is not int slotBase)
        {
            return ReadSequenceImage(context, entries, frame);
        }

        context.CheckItems(entries.Count, offset: entries[0].Start, frame.Path);
        SlotListNode node = new();
        for (int i = 0; i < entries.Count; i++)
        {
            (int id, int start, int end) = entries[i];
            context.CheckSlot(id - slotBase, offset: start, path: frame.Path.Item(i));
            node.Add(id - slotBase, value: ReadCreated(frame: new ImageFrame { Property = frame.Property, Id = id, Path = frame.Path.Item(i), Parent = frame.Parent }, context: context, start: start, end: end, slot: id - slotBase));
        }
        return node;
    }

    internal override JsonValue WriteSlotsTree(TreeValue value, DocumentSite site)
    {
        return site.Property?.SlotBase is null ? WriteSequenceTree(value, site) : SlotDocument.Write(value, site, writeItem: (item, at, mark) =>
        {
            if (item is ObjectNode { ClassName: string className } node)
            {
                return DocumentBackend.WriteObject(node, classValue: DocumentBackend.RequireClass(at, name: className, Family, at: null), site: at, created: true, mark);
            }

            if (item is not NullNode)
            {
                throw at.Mismatch($"An item of {site.Property.Name} is a created object or null at its slot.");
            }

            JsonObject nil = new JsonObject().Add("$class", new JsonNull());
            DocumentBackend.WriteMark(nil, mark);
            return nil;
        });
    }

    internal override TreeValue ReadSlotsTree(JsonValue value, DocumentSite site)
    {
        return site.Property?.SlotBase is null ? ReadSequenceTree(value, site) : SlotDocument.Read(value, site, readItem: (item, at, slot) =>
        {
            string? keyName = site.Property.Slots.KeyName;
            if (item["$class"] is JsonNull)
            {
                RequireNil(item, site: at, keyName);
                return NullNode.Instance;
            }

            JsonString className = item["$class"] as JsonString ?? throw at.Fail(Codes.MissingMember, message: "A created object needs $class.", at: item);
            return DocumentBackend.ReadObject(item, classValue: DocumentBackend.RequireClass(at, name: className.Value, Family, at: className), site: at, created: true, slot, keyName);
        });
    }

    // A nil item has its class null and nothing but what names its slot.
    private static void RequireNil(JsonObject item, DocumentSite site, string? keyName)
    {
        foreach (JsonMember member in item.Members)
        {
            if (member.Name != "$class" && member.Name != Residue.Member && member.Name != keyName)
            {
                throw site.ForName(member.Name).Fail(Codes.UnknownMember, message: "A nil object has no members.", at: member.Value, value: member.Name);
            }
        }
    }

    // A dynamic member without a slot base stores its objects at ids from the dynamic minimum in
    // order (TMapField sprites from 50). The id carries no identity, so the document does not hold it.
    private void WriteSequenceImage(TreeValue value, EncodeContext context, ObjectWriter writer, ImageFrame frame)
    {
        string name = frame.Property.Name;
        if (value is not SequenceNode node)
        {
            throw context.Fail(Codes.Type, message: $"{name} is a sequence of created objects.", at: null, frame.Path);
        }

        if (node.Items.Count > context.Limits.CollectionItems)
        {
            throw context.Fail(Codes.Limit, message: "A collection has too many items.", at: null, frame.Path, value: null, constraint: $"at most {context.Limits.CollectionItems} items");
        }

        int first = frame.Property.DynamicMinimum!.Value;
        if ((long)first + node.Items.Count - 1 > int.MaxValue)
        {
            throw context.Fail(Codes.Range, message: $"{name} has more items than its ids hold.", at: null, frame.Path);
        }

        for (int i = 0; i < node.Items.Count; i++)
        {
            TreeValue item = node.Items[i];
            if (item is ObjectNode { Slot: not null })
            {
                throw context.Fail(Codes.ReservedMember, message: $"Items of {name} have no slot.", at: null, path: frame.Path.Item(i));
            }

            writer.Begin(first + i, prop: frame.Property, elementIndex: i);
            WriteImage(item, context, writer.Data, frame: new ImageFrame { Property = frame.Property, Id = first + i, Path = frame.Path.Item(i), Parent = frame.Parent });
            writer.End();
        }
    }

    // The entries in data order, the order the document lists them. A stored id that is not the
    // writer's is accepted and not kept, as the direct path keeps no layout.
    private TreeValue ReadSequenceImage(DecodeContext context, IReadOnlyList<SlotImage> entries, ImageFrame frame)
    {
        context.CheckItems(entries.Count, offset: entries[0].Start, frame.Path);
        TreeValue[] items = new TreeValue[entries.Count];
        for (int i = 0; i < entries.Count; i++)
        {
            (int id, int start, int end) = entries[i];
            items[i] = ReadCreated(context, start, end, frame: new ImageFrame { Property = frame.Property, Id = id, Path = frame.Path.Item(i), Parent = frame.Parent }, slot: null);
        }
        return new SequenceNode(items);
    }

    private JsonValue WriteSequenceTree(TreeValue value, DocumentSite site)
    {
        string name = site.Property!.Name;
        if (value is not SequenceNode node)
        {
            throw site.Mismatch($"{name} is a sequence of created objects.");
        }

        if (node.Items.Count > site.Context.Limits.CollectionItems)
        {
            throw site.Fail(Codes.Limit, message: "A collection has too many items.", constraint: $"at most {site.Context.Limits.CollectionItems} items");
        }

        JsonArray array = new();
        for (int i = 0; i < node.Items.Count; i++)
        {
            _ = array.Add(WriteItem(node.Items[i], site: site.At(site.Path.Item(i), element: false), key: null));
        }
        return array;
    }

    /// <summary>The document of an object of a sequence. <paramref name="key"/> is a member that the list adds to it, or null.</summary>
    internal JsonObject WriteItem(TreeValue item, DocumentSite site, JsonMember? key)
    {
        if (item is ObjectNode { ClassName: string className, Slot: null } node)
        {
            return DocumentBackend.WriteObject(node, classValue: Shape(site, classValue: DocumentBackend.RequireClass(site, name: className, family: LegacyFamily(site, className), at: null)), site: site, created: true, mark: (key, null));
        }

        if (item is not NullNode)
        {
            throw site.Mismatch($"An item of {site.Property!.Name} is a created object without a slot, or null.");
        }

        JsonObject nil = new JsonObject().Add("$class", new JsonNull());
        DocumentBackend.WriteMark(nil, mark: (key, null));
        return nil;
    }

    private TreeValue ReadSequenceTree(JsonValue value, DocumentSite site)
    {
        string name = site.Property!.Name;
        if (value is not JsonArray array)
        {
            throw site.Mismatch($"{name} is an array.", at: value);
        }

        if (array.Items.Count > site.Context.Limits.CollectionItems)
        {
            throw site.Fail(Codes.Limit, message: "A collection has too many items.", at: array, value: null, constraint: $"at most {site.Context.Limits.CollectionItems} items");
        }

        TreeValue[] items = new TreeValue[array.Items.Count];
        for (int i = 0; i < array.Items.Count; i++)
        {
            items[i] = ReadItem(array.Items[i], site: site.At(site.Path.Item(i), element: false), keyName: null);
        }
        return new SequenceNode(items);
    }

    /// <summary>The object of a sequence. <paramref name="keyName"/> is the member that its list adds to it, or null.</summary>
    internal TreeValue ReadItem(JsonValue value, DocumentSite site, string? keyName)
    {
        JsonObject item = value as JsonObject ?? throw site.Mismatch($"An item of {site.Property!.Name} is an object.", at: value);
        JsonValue? stated = item["$class"];
        if (stated is JsonNull)
        {
            RequireNil(item, site, keyName);
            return NullNode.Instance;
        }

        JsonString className = stated as JsonString ?? throw site.Fail(Codes.MissingMember, message: "A created object needs $class.", at: item);
        SchemaClass classValue = Shape(site, classValue: DocumentBackend.RequireClass(site, name: className.Value, family: LegacyFamily(site, className: className.Value), at: className));
        return DocumentBackend.ReadObject(item, classValue, site, created: true, slot: null, keyName);
    }

    // A legacy shape (schema legacyShapes) stores a class under another property set where its
    // context names it, as the image side reads it. The document keeps the class name.
    private static SchemaClass Shape(DocumentSite site, SchemaClass classValue)
        => site.Property is { } property ? site.Schema.LegacyShape($"{property.Owner.Name}.{property.Name}", className: classValue.Name)?.Shape ?? classValue : classValue;

    // The family check does not apply to a class the legacy shape names, as on the image side.
    private string? LegacyFamily(DocumentSite site, string className)
        => site.Property is { } property && site.Schema.LegacyShape($"{property.Owner.Name}.{property.Name}", className) is not null ? null : Family;

    private TreeValue ReadCreated(DecodeContext context, int start, int end, ImageFrame frame, int? slot)
    {
        context.Need(start, count: 4, end, frame.Path, what: "class id");
        int classId = context.Int32(start);
        if (classId == 0)
        {
            return end != start + 4
                ? throw context.Fail(Codes.Corrupt, message: "Bytes follow a nil object.", offset: start + 4, frame.Path)
                : (TreeValue)NullNode.Instance;
        }
        SchemaClass classValue = context.Schema.Resolve(context.Engine, classId)
            ?? throw context.Fail(Codes.UnknownClass, message: string.Create(System.Globalization.CultureInfo.InvariantCulture, handler: $"Class id {classId} is not in the {context.Engine} engine table."), offset: start, frame.Path, value: classId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        (string Rule, SchemaClass Shape)? shape = context.Schema.LegacyShape($"{frame.Property.Owner.Name}.{frame.Property.Name}", className: classValue.Name);
        if (shape is null && Family is not null && !classValue.InheritsFrom(Family))
        {
            throw context.Fail(Codes.ClassFamily, message: $"Class {classValue.Name} is not a {Family}.", offset: start, frame.Path, value: classValue.Name, constraint: Family);
        }

        if (shape is { } legacy)
        {
            context.LegacyRules[legacy.Rule] = context.LegacyRules.GetValueOrDefault(legacy.Rule) + 1;
        }

        return ImageTree.ReadBody(context, start: start + 4, end, classValue: shape?.Shape ?? classValue, frame.Path, className: classValue.Name, slot);
    }

    private SchemaClass Resolve(EncodeContext context, string name, ImageFrame frame)
    {
        SchemaClass classValue = context.Schema.Find(name)
            ?? throw context.Fail(Codes.UnknownClass, message: $"Unknown class {name}.", at: null, frame.Path, value: name);
        return classValue.Id is not int id || context.Schema.Resolve(context.Engine, classId: id) != classValue
            ? throw context.Fail(Codes.UnknownClass, message: $"Class {classValue.Name} is not in the {context.Engine} engine table.", at: null, frame.Path, value: classValue.Name)
            : Family is not null && context.Schema.LegacyShape($"{frame.Property.Owner.Name}.{frame.Property.Name}", className: classValue.Name) is null && !classValue.InheritsFrom(Family)
            ? throw context.Fail(Codes.ClassFamily, message: $"Class {classValue.Name} is not a {Family}.", at: null, frame.Path, value: classValue.Name, constraint: Family)
            : classValue;
    }

    private static readonly JsonValue s_null = new JsonNull();

    internal override JsonValue? DefaultDocument(DocumentSite site) => s_null;

    internal override JsonValue? WriteTree(TreeValue value, DocumentSite site)
    {
        return value is NullNode
            ? new JsonNull()
            : value is not ObjectNode node || node.ClassName is not string name
            ? throw site.Mismatch($"{site.Property?.Name ?? "The value"} is an object or null.")
            : (JsonValue)DocumentBackend.WriteObject(classValue: DocumentBackend.RequireClass(site, name, Family, at: null), node: node, site: site, created: true);
    }

    internal override TreeValue? ReadTree(JsonValue value, DocumentSite site)
    {
        return value is JsonNull
            ? NullNode.Instance
            : value is not JsonObject objectValue
            ? throw site.Mismatch($"{site.Property?.Name ?? "The value"} is an object or null.", at: value)
            : objectValue["$class"] is not JsonString name
            ? throw site.Fail(Codes.MissingMember, message: "A created object needs $class.", at: objectValue)
            : (TreeValue)DocumentBackend.ReadObject(classValue: DocumentBackend.RequireClass(site, name: name.Value, Family, at: name), document: objectValue, site: site, created: true);
    }
}

internal sealed partial class ChildrenCodec
{
    internal override void WriteImage(TreeValue value, EncodeContext context, ByteBuffer data, ImageFrame frame)
    {
        if (value is not ChildListNode node)
        {
            throw context.Fail(Codes.Type, message: $"{frame.Property.Name} is an array.", at: null, frame.Path);
        }

        if (node.Children.Count > context.Limits.CollectionItems)
        {
            throw context.Fail(Codes.Limit, message: "A collection has too many items.", at: null, frame.Path, value: null, constraint: $"at most {context.Limits.CollectionItems} items");
        }

        ObjectWriter writer = new();
        HashSet<int> slots = [];
        for (int i = 0; i < node.Children.Count; i++)
        {
            ObjectNode child = node.Children[i];
            if (child.Slot is not int slot || slot < 0)
            {
                throw context.Fail(Codes.MissingMember, message: "A child needs a non-negative slot.", at: null, path: frame.Path.Item(i));
            }

            DocumentNodePath itemPath = ItemPath(frame, position: i, slot, count: node.Children.Count);

            if (!slots.Add(slot))
            {
                throw context.Fail(Codes.Slot, message: $"Child slot {slot} is declared twice.", at: null, path: itemPath);
            }

            if (child.ClassName is not string name)
            {
                throw context.Fail(Codes.MissingMember, message: "A child needs a class.", at: null, path: itemPath);
            }

            SchemaClass classValue = context.Schema.Find(name)
                ?? throw context.Fail(Codes.UnknownClass, message: $"Unknown class {name}.", at: null, path: itemPath, value: name);
            if (classValue.Id is not int id || context.Schema.Resolve(context.Engine, classId: id) != classValue)
            {
                throw context.Fail(Codes.UnknownClass, message: $"Class {classValue.Name} is not in the {context.Engine} engine table.", at: null, path: itemPath, value: classValue.Name);
            }

            (string Rule, SchemaClass Shape)? shape = context.Schema.LegacyShape($"{frame.Property.Owner.Name}.{frame.Property.Name}", className: classValue.Name);
            writer.Begin(slot, prop: frame.Property, elementIndex: i);
            writer.Data.Int32(id);
            ImageTree.WriteBody(child, classValue: shape?.Shape ?? classValue, context, writer.Data, path: itemPath, allowIdentity: true);
            writer.End();
        }
        ObjectImage.Place(context, writer, frame.Path, output: data);
    }

    internal override TreeValue ReadImage(DecodeContext context, int start, int end, ImageFrame frame)
    {
        PropertyTable table = PropertyTable.Read(context, start, end, frame.Path);
        int db = table.DataBase;
        int[] boundaries = [.. table.Entries.Select(entry => entry.Offset).Append(end - db).Distinct().Order()];
        List<TableEntry> order = [.. table.Entries.OrderBy(entry => entry.Offset).ThenBy(entry => entry.Index)];
        HashSet<int> slots = [];
        List<ObjectNode> children = [];
        for (int i = 0; i < order.Count; i++)
        {
            TableEntry entry = order[i];
            if (i + 1 < order.Count && order[i + 1].Offset == entry.Offset)
            {
                throw context.Fail(Codes.Layout, message: "Two children share one offset.", offset: db + entry.Offset, frame.Path);
            }

            if (!slots.Add(entry.Id))
            {
                throw context.Fail(Codes.Duplicate, message: $"Child slot {entry.Id} is stored twice.", offset: db + entry.Offset, frame.Path);
            }

            int next = PropertyTable.FollowingBoundary(boundaries, offset: entry.Offset);
            if (next < 0)
            {
                throw context.Fail(Codes.Corrupt, message: $"Child {entry.Id} starts at the end of its data.", offset: db + entry.Offset, frame.Path);
            }

            DocumentNodePath itemPath = ItemPath(frame, position: i, slot: entry.Id, count: order.Count);
            int childStart = db + entry.Offset;
            int childEnd = db + next;
            SlotForm slotForm = frame.OwnerClass?.Slots ?? SlotForm.Position;
            if (slotForm.Refusal(entry.Id, ownerClass: frame.OwnerClass) is { } refusal)
            {
                throw context.Fail(Codes.Range, message: refusal, offset: childStart, path: itemPath, value: entry.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), constraint: slotForm.Constraint);
            }

            context.Need(childStart, count: 4, end: childEnd, path: itemPath, what: "class id");
            int classId = context.Int32(childStart);
            if (classId == 0)
            {
                throw context.Fail(Codes.Type, message: "A stored child is never nil.", offset: childStart, path: itemPath);
            }

            SchemaClass classValue = context.Schema.Resolve(context.Engine, classId)
                ?? throw context.Fail(Codes.UnknownClass, message: string.Create(System.Globalization.CultureInfo.InvariantCulture, handler: $"Class id {classId} is not in the {context.Engine} engine table."), offset: childStart, path: itemPath, value: classId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            (string Rule, SchemaClass Shape)? shape = context.Schema.LegacyShape($"{frame.Property.Owner.Name}.{frame.Property.Name}", className: classValue.Name);
            if (shape is { } legacy)
            {
                context.LegacyRules[legacy.Rule] = context.LegacyRules.GetValueOrDefault(legacy.Rule) + 1;
            }

            context.CheckSlot(entry.Id, offset: childStart, path: itemPath);
            children.Add(ImageTree.ReadBody(path: itemPath, context: context, start: childStart + 4, end: childEnd, classValue: shape?.Shape ?? classValue, className: classValue.Name, slot: entry.Id));
        }
        return children.Count > context.Limits.CollectionItems
            ? throw context.Fail(Codes.Limit, message: "A collection has too many items.", offset: start, frame.Path, value: null, constraint: $"at most {context.Limits.CollectionItems} items")
            : (TreeValue)new ChildListNode(children);
    }

    private static DocumentNodePath ItemPath(ImageFrame frame, int position, int slot, int count)
        => (frame.OwnerClass?.Slots ?? SlotForm.Position).ItemPath(frame.Path, position, slot, count);

    internal override JsonValue? DefaultDocument(DocumentSite site) => site.OwnerClass?.Slots is NamedSlots ? EmptyObject : EmptyList;

    private static SlotForm Slots(DocumentSite site) => site.OwnerClass?.Slots ?? SlotForm.Position;

    internal override JsonValue? WriteTree(TreeValue value, DocumentSite site)
    {
        if (value is not ChildListNode node)
        {
            throw site.Mismatch($"{site.Property?.Name ?? "The value"} is an array.");
        }

        List<SlotEntry> children = [with(node.Children.Count)];
        for (int i = 0; i < node.Children.Count; i++)
        {
            children.Add(new SlotEntry(node.Children[i].Slot ?? throw site.At(site.Path.Item(i), element: false).Fail(Codes.MissingMember, message: "A child needs a slot."), Value: node.Children[i]));
        }

        return SlotDocument.Write(children, slots: Slots(site), site, writeItem: (child, at, mark) => child is ObjectNode { ClassName: string name } childNode
            ? DocumentBackend.WriteObject(childNode, classValue: DocumentBackend.RequireClass(at, name, family: null, at: null), site: at, created: true, mark, defaultClass: site.OwnerClass?.ChildClass)
            : throw at.Fail(Codes.MissingMember, message: "A child needs a class."));
    }

    internal override TreeValue? ReadTree(JsonValue value, DocumentSite site)
    {
        SlotForm slots = Slots(site);
        string? defaultClass = site.OwnerClass?.ChildClass;
        return new ChildListNode([.. slots.Unpack(value, site).Select(child =>
        {
            JsonValue? stated = child.Item["$class"];
            string name = stated switch
            {
                JsonString text => text.Value,
                JsonNull => throw child.Site.Fail(Codes.Type, message: "A stored child is never nil.", at: child.Item),
                null when defaultClass is not null => defaultClass,
                _ => throw child.Site.Fail(Codes.MissingMember, message: "A child needs a class.", at: child.Item),
            };
            return DocumentBackend.ReadObject(child.Item, classValue: DocumentBackend.RequireClass(child.Site, name, family: null, at: stated), site: child.Site, created: true, child.Slot, slots.KeyName, defaultClass);
        })]);
    }
}

/// <summary>A variable-length list. The schema declares whether it stores one. Version 1 refuses the shape.</summary>
internal sealed class ListCodec(PropertyCodec element, bool storesList) : PropertyCodec
{
    internal override string? ImageRefusal => "The direct path does not store a list.";

    internal override bool AcceptsList(int version) => storesList;

    internal override JsonValue? WriteTree(TreeValue value, DocumentSite site)
    {
        if (site.Schema.Version == 1)
        {
            throw site.Fail(Codes.Type, message: "Version 1 does not store a list.");
        }

        if (value is not ListNode node)
        {
            throw site.Mismatch($"{site.Property?.Name ?? "The value"} is a list.");
        }

        if (node.Items.Count > site.Context.Limits.CollectionItems)
        {
            throw site.Fail(Codes.Limit, message: "A collection has too many items.", constraint: $"at most {site.Context.Limits.CollectionItems} items");
        }

        JsonArray array = new();
        for (int i = 0; i < node.Items.Count; i++)
        {
            DocumentSite item = site.At(site.Path.Item(i), element: true);
            _ = array.Add(element.WriteTree(node.Items[i], site: item) ?? throw item.Fail(Codes.MissingMember, message: "A list item stores one value."));
        }
        return array;
    }

    internal override TreeValue? ReadTree(JsonValue value, DocumentSite site)
    {
        if (site.Schema.Version == 1)
        {
            throw site.Fail(Codes.Type, message: "Version 1 does not store a list.", at: value);
        }

        if (value is not JsonArray array)
        {
            throw site.Mismatch($"{site.Property?.Name ?? "The value"} is a list.", at: value);
        }

        if (array.Items.Count > site.Context.Limits.CollectionItems)
        {
            throw site.Fail(Codes.Limit, message: "A collection has too many items.", at: array, value: null, constraint: $"at most {site.Context.Limits.CollectionItems} items");
        }

        ListNode node = new();
        node.Items.AddRange(array.Items.Select((value, index) =>
        {
            DocumentSite item = site.At(site.Path.Item(index), element: true);
            return element.ReadTree(value, site: item) ?? throw item.Fail(Codes.MissingMember, message: "A list item stores one value.", at: value);
        }));
        return node;
    }
}

/// <summary>Named fields with no class. Version 1 has no record, and the backend refuses the shape.</summary>
internal sealed class RecordCodec(JsonObject source, FormatSchema schema, string path) : PropertyCodec
{
    internal override string? ImageRefusal => "A record has no image.";

    internal override JsonValue? DefaultDocument(DocumentSite site) => EmptyObject;

    private readonly (string Name, PropertyCodec Codec)[] _fields = [.. ((JsonArray)source["fields"]!).Items.Cast<JsonObject>().Select(f =>
        {
            string name = ((JsonString)f["name"]!).Value;
            return (name, Create(f, schema, path: $"{path}.{name}"));
        })];

    internal override JsonValue? WriteTree(TreeValue value, DocumentSite site)
    {
        if (site.Schema.Version == 1)
        {
            throw site.Fail(Codes.Type, message: "Version 1 does not store a record.");
        }

        if (value is not RecordNode node)
        {
            throw site.Mismatch($"{site.Property?.Name ?? "The value"} is a record.");
        }

        JsonObject json = new();
        HashSet<string> seen = [with(StringComparer.Ordinal)];
        foreach ((string? name, PropertyCodec? codec) in _fields)
        {
            TreeValue? field = node.Find(name);
            if (field is null)
            {
                continue;
            }

            JsonValue? written = codec.WriteTree(site: site.At(site.Path.Member(name), element: false), value: field);
            if (written is not null)
            {
                _ = json.Add(name, written);
            }

            _ = seen.Add(name);
        }
        foreach ((string? name, _) in node.Members)
        {
            if (!seen.Contains(name))
            {
                throw site.At(site.Path.Member(name), element: false).Fail(Codes.UnknownMember, message: $"The record has no member \"{name}\".", value: name);
            }
        }

        return json;
    }

    internal override TreeValue? ReadTree(JsonValue value, DocumentSite site)
    {
        if (site.Schema.Version == 1)
        {
            throw site.Fail(Codes.Type, message: "Version 1 does not store a record.", at: value);
        }

        if (value is not JsonObject objectValue)
        {
            throw site.Mismatch($"{site.Property?.Name ?? "The value"} is a record.", at: value);
        }

        HashSet<string> known = _fields.Select(f => f.Name).ToHashSet(StringComparer.Ordinal);
        foreach (JsonMember member in objectValue.Members)
        {
            if (member.Name.StartsWith('$') && member.Name != "$text")
            {
                throw site.At(site.Path.Member(member.Name), element: false).Fail(Codes.ReservedMember,
                    message: Reserved.IsKnown(member.Name) ? $"Reserved member \"{member.Name}\" is not allowed here." : $"Unknown reserved member \"{member.Name}\".",
                    at: member.Value, value: member.Name);
            }

            if (!known.Contains(member.Name))
            {
                throw site.At(site.Path.Member(member.Name), element: false).Fail(Codes.UnknownMember, message: $"The record has no member \"{member.Name}\".", at: member.Value, value: member.Name);
            }
        }
        RecordNode node = new();
        foreach ((string? name, PropertyCodec? codec) in _fields)
        {
            JsonMember? member = objectValue.Find(name);
            if (member is null)
            {
                continue;
            }

            TreeValue? read = codec.ReadTree(member.Value, site: site.At(site.Path.Member(name), element: false));
            if (read is not null)
            {
                node.Add(name, read);
            }
        }
        return node;
    }
}
