using System.Globalization;
using Aow.Formats.Json;
using Aow.Formats.Original;
using Aow.Formats.Schema;

namespace Aow.Formats.Tree;

/// <summary>
/// Writes a tree value as an original property-table image and reads that image back.
/// The codecs write the bytes. This class walks the schema property table. An import, an export and
/// the engine share it.
/// A mapped class stores its flat members, as its ReadWrite does. A dynamic member without a slot
/// base stays refused. Layout residue is not kept.
/// </summary>
internal static class ImageTree
{
    // The value a diagnostic of an object image points at. The tree has no document position.
    private static readonly JsonObject s_marker = new();

    internal static byte[] Write(ObjectNode node, SchemaClass classValue, FormatSchema schema, string engine, string? profile = null, EncodeContext? context = null)
    {
        context ??= new EncodeContext(schema, engine: engine, profile: profile ?? engine, file: null, limits: FormatLimits.Default);
        ByteBuffer output = new();
        WriteBody(node, classValue, context, data: output, path: DocumentNodePath.Root, allowIdentity: false);
        return output.ToArray();
    }

    internal static ObjectNode Read(byte[] image, SchemaClass classValue, FormatSchema schema, string engine) => ReadBody(new DecodeContext(image, schema, engine, profile: engine, file: null, limits: FormatLimits.Default), start: 0, end: image.Length, classValue: classValue, path: DocumentNodePath.Root, className: null, slot: null);

    /// <summary>Reads the object image between two offsets of a decode context, such as the root of an engine image.</summary>
    internal static ObjectNode Read(DecodeContext context, int start, int end, SchemaClass classValue)
        => ReadBody(context, start: start, end: end, classValue: classValue, path: DocumentNodePath.Root, className: null, slot: null);

    internal static void WriteBody(ObjectNode node, SchemaClass classValue, EncodeContext context, ByteBuffer data, DocumentNodePath path, bool allowIdentity)
    {
        ObjectImage.Place(context, writer: WriteMembers(node, classValue: classValue, context: context, path: path, allowIdentity: allowIdentity), path: path, output: data);
        context.Leave();
    }

    /// <summary>The data of an object image without its property table, the values in table order.</summary>
    internal static byte[] WriteData(ObjectNode node, SchemaClass classValue, FormatSchema schema, string engine)
    {
        EncodeContext context = new(schema, engine: engine, profile: engine, file: null, limits: FormatLimits.Default);
        ObjectWriter writer = WriteMembers(node, classValue: classValue, context: context, path: DocumentNodePath.Root, allowIdentity: false);
        context.Leave();
        return writer.Data.Span.ToArray();
    }

    // Writes the members of an object into a new writer. The caller leaves the object's context.
    private static ObjectWriter WriteMembers(ObjectNode node, SchemaClass classValue, EncodeContext context, DocumentNodePath path, bool allowIdentity)
    {
        if (!allowIdentity)
        {
            if (node.ClassName is not null)
            {
                throw context.Fail(Codes.ReservedMember, message: "Reserved member \"$class\" is not allowed here.", at: null, path, value: "$class");
            }

            if (node.Slot is not null)
            {
                throw context.Fail(Codes.ReservedMember, message: "An object outside a list has no slot.", at: null, path);
            }
        }
        context.Enter(s_marker, path);
        ObjectWriter writer = new();
        int matched = 0;
        foreach (SchemaProperty prop in classValue.Properties)
        {
            TreeValue? value = node.Find(prop.Name);
            if (value is null)
            {
                continue;
            }

            DocumentNodePath memberPath = classValue.MemberPath(path, property: prop, plainList: !allowIdentity && classValue.IsPlainList);
            // Every original image refuses a member whose stored id sits in the port range or the
            // mod range. The own document keeps that member. Absence is not state.
            if (TransportProfile.Dropped(context, classValue, property: prop, path: memberPath))
            {
                continue;
            }

            if (prop.IsDynamic)
            {
                ImageFrame slots = new() { Property = prop, Id = prop.DynamicMinimum!.Value, Path = memberPath, Parent = node, OwnerClass = classValue };
                prop.Codec.WriteSlotsImage(value, context, writer, frame: slots);
                matched++;
                continue;
            }
            if (prop.Codec.ImageRefusal is string reason)
            {
                throw context.Fail(Codes.Type, message: reason, at: null, path: memberPath);
            }

            matched++;
            if (!prop.Codec.StoresImage(value))
            {
                continue;
            }

            if (prop.Id is not int id)
            {
                throw new InvalidOperationException($"{prop} has no stored id.");
            }

            ImageFrame frame = new() { Property = prop, Id = id, Path = memberPath, Parent = node, OwnerClass = classValue };
            prop.Codec.WriteMemberImage(value, context, writer, frame);
        }
        // The tree stores each name once, so a count short of the members names a member the class does not have.
        if (matched != node.Members.Count)
        {
            foreach ((string? name, TreeValue _) in node.Members)
            {
                if (classValue.PropertyByName(name) is null)
                {
                    throw context.Fail(Codes.UnknownMember, message: $"Class {classValue.Name} has no member \"{name}\".", at: null, path: path.Member(name), value: name);
                }
            }
        }

        return writer;
    }

    internal static ObjectNode ReadBody(DecodeContext context, int start, int end, SchemaClass classValue, DocumentNodePath path, string? className, int? slot)
    {
        context.Enter(start, path);
        PropertyTable table = PropertyTable.Read(context, start, end, path);
        int db = table.DataBase;
        int length = end - db;
        List<TableEntry> entries = table.Entries;
        int count = entries.Count;
        HashSet<int>? seen = count >= 32 ? [with(count)] : null;
        bool Duplicate(int index, int id)
        {
            if (seen is not null)
            {
                return !seen.Add(id);
            }
            for (int k = 0; k < index; k++)
            {
                if (entries[k].Id == id)
                {
                    return true;
                }
            }
            return false;
        }
        // The entries with their properties, sorted by schema order and then by data order. Small
        // tables allocate no dictionary. A long table checks ids in constant time per entry.
        Located[] located = new Located[count];
        for (int i = 0; i < count; i++)
        {
            TableEntry entry = entries[i];
            if (classValue.IsSkippedId(entry.Id))
            {
                if (Duplicate(i, id: entry.Id))
                {
                    throw context.Fail(Codes.Duplicate, message: $"Property {entry.Id} of class {classValue.Name} is stored twice.", offset: start, path);
                }

                located[i] = new Located(entry, Property: null, Ordinal: int.MaxValue, Start: db + entry.Offset, End: db + entry.Offset);
                continue;
            }

            SchemaProperty prop = classValue.PropertyById(entry.Id)
                ?? throw context.Fail(Codes.UnknownProperty, message: $"Class {classValue.Name} has no property {entry.Id}.", offset: db + entry.Offset, path, value: entry.Id.ToString(CultureInfo.InvariantCulture));
            if (Duplicate(i, id: entry.Id))
            {
                throw context.Fail(Codes.Duplicate, message: $"{(prop.IsDynamic ? "Dynamic id " : "Property ")}{entry.Id} of class {classValue.Name} is stored twice.", offset: start, path);
            }

            located[i] = new Located(entry, Property: prop, Ordinal: classValue.Ordinal(prop), Start: db + entry.Offset, End: db + entry.Offset);
        }
        // Each valued entry runs to the next larger stored offset, or to the end of the object.
        Array.Sort(located, static (left, right) => left.Entry.Offset != right.Entry.Offset
            ? left.Entry.Offset.CompareTo(right.Entry.Offset) : left.Entry.Index.CompareTo(right.Entry.Index));
        int valuedAt = -1;
        for (int i = 0; i < count; i++)
        {
            if (located[i].Property is not { } prop || prop.Codec.ZeroSize)
            {
                continue;
            }

            int offset = located[i].Entry.Offset;
            if (offset == valuedAt)
            {
                throw context.Fail(Codes.Layout, message: $"Two valued properties of class {classValue.Name} share offset {offset}.", offset: db + offset, path);
            }

            valuedAt = offset;
            int next = length;
            for (int k = i + 1; k < count; k++)
            {
                if (located[k].Entry.Offset > offset)
                {
                    next = located[k].Entry.Offset;
                    break;
                }
            }

            located[i] = located[i] with { End = db + next };
        }
        Array.Sort(located, static (left, right) => left.Ordinal != right.Ordinal ? left.Ordinal.CompareTo(right.Ordinal)
            : left.Entry.Offset != right.Entry.Offset ? left.Entry.Offset.CompareTo(right.Entry.Offset) : left.Entry.Index.CompareTo(right.Entry.Index));
        ObjectNode node = new(className, slot);
        for (int first = 0; first < count;)
        {
            if (located[first].Property is not { } prop)
            {
                break;
            }
            int last = first + 1;
            while (last < count && located[last].Ordinal == located[first].Ordinal)
            {
                last++;
            }

            DocumentNodePath memberPath = classValue.MemberPath(path, property: prop, plainList: className is null && classValue.IsPlainList);
            if (prop.IsDynamic)
            {
                // The entries in data order, the order the document lists them.
                SlotImage[] images = new SlotImage[last - first];
                for (int k = first; k < last; k++)
                {
                    images[k - first] = new SlotImage(located[k].Entry.Id, located[k].Start, located[k].End);
                }

                ImageFrame slots = new() { Property = prop, Id = prop.DynamicMinimum!.Value, Path = memberPath, Parent = node, OwnerClass = classValue };
                node.Add(prop.Name, prop.Codec.ReadSlotsImage(context, entries: images, frame: slots));
            }
            else if (prop.Codec.ImageRefusal is string reason)
            {
                throw context.Fail(Codes.Type, message: reason, offset: located[first].Start, path: memberPath);
            }
            else if (prop.Codec.GroupsEntries)
            {
                SlotImage[] images = new SlotImage[last - first];
                for (int k = first; k < last; k++)
                {
                    images[k - first] = new SlotImage(located[k].Entry.Id, located[k].Start, located[k].End);
                }

                ImageFrame grouped = new() { Property = prop, Id = prop.Id!.Value, Path = memberPath, Parent = node, OwnerClass = classValue };
                node.Add(prop.Name, prop.Codec.ReadGroupImage(context, entries: images, frame: grouped));
            }
            else if (prop.DataId is int dataId)
            {
                // A member of two entries, its id and its data id. Either one can be absent.
                (int Start, int End)? pairFirst = null, pairSecond = null;
                for (int k = first; k < last; k++)
                {
                    if (located[k].Entry.Id == prop.Id)
                    {
                        pairFirst = (located[k].Start, located[k].End);
                    }
                    else if (located[k].Entry.Id == dataId)
                    {
                        pairSecond = (located[k].Start, located[k].End);
                    }
                }
                ImageFrame pair = new() { Property = prop, Id = prop.Id!.Value, Path = memberPath, Parent = node, OwnerClass = classValue };
                node.Add(prop.Name, prop.Codec.ReadPairImage(context, first: pairFirst, second: pairSecond, frame: pair));
            }
            else
            {
                Located one = located[first];
                ImageFrame frame = new() { Property = prop, Id = one.Entry.Id, Path = memberPath, Parent = node, OwnerClass = classValue };
                if (prop.Codec is BitArrayCodec)
                {
                    context.CheckItems((one.End - one.Start) * 8L, offset: one.Start, path: memberPath);
                }
                node.Add(prop.Name, prop.Codec.ReadImage(context, one.Start, one.End, frame));
            }
            first = last;
        }
        if (classValue.Mapping is { } mapping)
        {
            CaseCodec.CheckTree(context, mapping, node, path, offset: start);
        }

        context.Leave();
        return node;
    }

    private readonly record struct Located(TableEntry Entry, SchemaProperty? Property, int Ordinal, int Start, int End)
    {
        // The default hash reaches the identity hash of a reference field, and game code takes no identity hash (issue 417).
        public override int GetHashCode()
            => throw new NotSupportedException("Located does not support identity hashing on the game thread (issue 417).");
    }
}
