using Aow.Formats.Json;
using Aow.Formats.Schema;
using Aow.Formats.Tree;

namespace Aow.Formats.Original;

/// <summary>
/// The fields of a map level on the tree and the direct path. The grid's width and height are the
/// level's Width and Height members, which the schema stores before the fields.
/// </summary>
internal sealed partial class MapFieldsCodec
{
    /// <summary>The field class the level's class names (MapFieldClass).</summary>
    private static SchemaClass TreeFieldClass(FormatSchema schema, SchemaClass? ownerClass, SchemaProperty property)
        => schema.Get((ownerClass ?? property.Owner).FieldClass ?? "MapField");

    private static int NodeDimension(ObjectNode? parent, string name) => parent?.Find(name) is IntegerNode n ? (int)n.Value : 0;

    internal override void WriteImage(TreeValue value, EncodeContext context, ByteBuffer data, ImageFrame frame)
    {
        if (value is not GridNode grid)
        {
            throw context.Fail(Codes.Type, message: "Fields is a grid of fields.", at: null, frame.Path);
        }

        int width = NodeDimension(frame.Parent, name: "Width"), height = NodeDimension(frame.Parent, name: "Height");
        CheckGrid(grid, width, height, (code, message, stated, constraint) => context.Fail(code, message, at: null, frame.Path, value: stated, constraint));
        SchemaClass fieldClass = TreeFieldClass(context.Schema, frame.OwnerClass, frame.Property);
        for (int i = 0; i < grid.Fields.Count; i++)
        {
            int at = data.Length;
            data.Int32(0);
            ImageTree.WriteBody(grid.Fields[i], classValue: fieldClass, context, data, path: FieldPath(frame.Path, index: i, width), allowIdentity: false);
            data.PatchInt32(at, value: data.Length - at - 4);
        }
    }

    internal override TreeValue ReadImage(DecodeContext context, int start, int end, ImageFrame frame)
    {
        int width = NodeDimension(frame.Parent, name: "Width"), height = NodeDimension(frame.Parent, name: "Height");
        long count = (long)width * height;
        if (count > context.Limits.CollectionItems)
        {
            throw context.Fail(Codes.Limit, message: "The map has too many fields.", offset: start, frame.Path, value: Text(count));
        }

        SchemaClass fieldClass = TreeFieldClass(context.Schema, frame.OwnerClass, frame.Property);
        ObjectNode[] fields = new ObjectNode[count];
        int position = start;
        for (int i = 0; i < fields.Length; i++)
        {
            int y = Math.DivRem(i, width, result: out int x);
            if (position + 4 > end)
            {
                throw context.Fail(Codes.Dimensions, message: $"The field stream ends before field [{y}][{x}] of a {width} by {height} level.", offset: position, frame.Path);
            }

            int length = context.Int32(position);
            if (length <= 0 || position + 4L + length > end)
            {
                throw context.Fail(Codes.Corrupt, message: $"Field [{y}][{x}] has an invalid length {length}.", offset: position, path: frame.Path.Item(y).Item(x));
            }

            fields[i] = ImageTree.ReadBody(context, start: position + 4, end: position + 4 + length, classValue: fieldClass, path: frame.Path.Item(y).Item(x), className: null, slot: null);
            position += 4 + length;
        }
        return position != end
            ? throw context.Fail(Codes.Dimensions, message: $"The field stream holds more than {width} by {height} fields.", offset: position, frame.Path)
            : (TreeValue)new GridNode(width, height, fields);
    }

    internal override JsonValue? WriteTree(TreeValue value, DocumentSite site)
    {
        if (value is not GridNode grid)
        {
            throw site.Mismatch("Fields is a grid of fields.");
        }

        int width = NodeDimension(site.Parent, name: "Width"), height = NodeDimension(site.Parent, name: "Height");
        CheckGrid(grid, width, height, (code, message, stated, constraint) => site.Fail(code, message, at: null, value: stated, constraint));
        SchemaClass fieldClass = TreeFieldClass(site.Schema, site.OwnerClass, site.Property!);
        JsonArray rows = new() { Layout = ArrayLayout.RowsOnLines };
        for (int y = 0; y < height; y++)
        {
            JsonArray row = new();
            for (int x = 0; x < width; x++)
            {
                _ = row.Add(DocumentBackend.WriteObject(grid.Fields[(y * width) + x], classValue: fieldClass, site: site.At(site.Path.Item(y).Item(x), element: false), created: false, slotted: false));
            }

            _ = rows.Add(row);
        }
        return rows;
    }

    internal override TreeValue? ReadTree(JsonValue value, DocumentSite site)
    {
        int width = site.Owner is { } owner ? Dimension(owner, name: "Width") : 0;
        int height = site.Owner is { } level ? Dimension(level, name: "Height") : 0;
        if (value is not JsonArray rows)
        {
            throw site.Mismatch("Fields is an array of rows.", at: value);
        }

        if (rows.Items.Count != height)
        {
            throw site.Fail(Codes.Dimensions, message: $"Fields has {rows.Items.Count} rows and Height is {height}.", at: rows, value: Text(rows.Items.Count), constraint: $"{height} rows");
        }

        if ((long)width * height > site.Context.Limits.CollectionItems)
        {
            throw site.Fail(Codes.Limit, message: "The map has too many fields.", at: rows, value: Text((long)width * height));
        }

        SchemaClass fieldClass = TreeFieldClass(site.Schema, site.OwnerClass, site.Property!);
        ObjectNode[] fields = new ObjectNode[width * height];
        for (int y = 0; y < height; y++)
        {
            DocumentSite rowSite = site.At(site.Path.Item(y), element: false);
            if (rows.Items[y] is not JsonArray row)
            {
                throw rowSite.Mismatch("A row is an array of fields.", at: rows.Items[y]);
            }

            if (row.Items.Count != width)
            {
                throw rowSite.Fail(Codes.Dimensions, message: $"Row {y} has {row.Items.Count} fields and Width is {width}.", at: row, value: Text(row.Items.Count), constraint: $"{width} fields");
            }

            for (int x = 0; x < width; x++)
            {
                DocumentSite fieldSite = site.At(site.Path.Item(y).Item(x), element: false);
                if (row.Items[x] is not JsonObject field)
                {
                    throw fieldSite.Mismatch("A field is an object.", at: row.Items[x]);
                }

                fields[(y * width) + x] = DocumentBackend.ReadObject(field, classValue: fieldClass, site: fieldSite, created: false, slotted: false);
            }
        }
        return new GridNode(width, height, fields);
    }

    private static void CheckGrid(GridNode grid, int width, int height, Func<string, string, string?, string?, ConversionException> fail)
    {
        if (grid.Width != width || grid.Height != height)
        {
            throw fail(Codes.Dimensions, $"Fields is a {grid.Width} by {grid.Height} grid and the level is {width} by {height}.", $"{grid.Width} by {grid.Height}", $"{width} by {height}");
        }

        if (grid.Fields.Count != (long)width * height)
        {
            throw fail(Codes.Dimensions, $"Fields holds {grid.Fields.Count} fields for a {width} by {height} level.", Text(grid.Fields.Count), Text((long)width * height));
        }
    }

    private static DocumentNodePath FieldPath(DocumentNodePath grid, int index, int width)
    {
        int y = Math.DivRem(index, width, result: out int x);
        return grid.Item(y).Item(x);
    }
}

/// <summary>
/// The campaign map on the tree and the direct path. The tree holds the whole HSM file as the
/// engine keeps it, or the map's own document when the original image cannot carry the map. The
/// image stores its size (id 5) and its bytes (id 6). The document holds the file as a nested
/// document of profile world-hsm. A representable map is imported and exported through that
/// profile and compressed again at the level the container names. A map the image cannot carry
/// stays that nested document. Strict export refuses it and names the member path.
/// </summary>
internal sealed partial class CampaignMapCodec
{
    internal override void WriteMemberImage(TreeValue value, EncodeContext context, ObjectWriter writer, ImageFrame frame)
    {
        byte[] image = Image(value, (code, message) => context.Fail(code, message, at: null, frame.Path));
        // An own document is not an image. A strict export refuses port-only state and names the member.
        // A lossy export drops a member whose projection is drop and still refuses one with no projection.
        if (IsOwnDocument(image))
        {
            image = ExportOwnDocument(image, context, frame.Path);
        }

        writer.Begin(frame.Property.Id!.Value, prop: frame.Property);
        writer.Data.Int32(image.Length);
        writer.End();
        writer.Begin(frame.Property.DataId!.Value, prop: frame.Property);
        writer.Data.Bytes(image);
        writer.End();
    }

    internal override TreeValue ReadPairImage(DecodeContext context, (int Start, int End)? first, (int Start, int End)? second, ImageFrame frame)
    {
        if (first is not { } size || second is not { } bytes)
        {
            throw context.Fail(Codes.Corrupt, message: "A campaign map needs both its size (id 5) and its bytes (id 6).", offset: (first ?? second)!.Value.Start, frame.Path);
        }

        if (size.End - size.Start != 4)
        {
            throw context.Fail(Codes.Corrupt, message: "The campaign map size is not a 32-bit integer.", offset: size.Start, frame.Path);
        }

        int length = context.Int32(size.Start);
        return length <= 0 || length != bytes.End - bytes.Start
            ? throw context.Fail(Codes.Corrupt, message: $"The campaign map size {length} differs from its {bytes.End - bytes.Start} stored bytes.", offset: size.Start, frame.Path)
            : (TreeValue)new NestedDocumentNode(Nested.Name, image: context.Data.AsSpan(bytes.Start, length).ToArray());
    }

    internal override JsonValue? WriteTree(TreeValue value, DocumentSite site)
    {
        byte[] image = Image(value, (code, message) => site.Fail(code, message));
        if (IsOwnDocument(image))
        {
            return NestedOwnDocument(image, site);
        }

        ImportSession session = new()
        {
            Schema = site.Schema,
            Limits = site.Context.Limits,
            LegacyRules = [with(StringComparer.Ordinal)],
            File = site.Context.File,
            Nested = site.Path.ToString(),
        };
        (JsonObject? container, JsonObject? root) = Nested.Import(image, session);
        return new JsonObject().Add("$container", container).Add("root", root);
    }

    internal override TreeValue? ReadTree(JsonValue value, DocumentSite site)
    {
        if (value is not JsonObject map)
        {
            throw site.Mismatch("Map is a nested document.", at: value);
        }

        foreach (JsonMember m in map.Members)
        {
            if (m.Name is not ("$container" or "root"))
            {
                throw site.At(site.Path.Member(m.Name), element: false).Fail(m.Name.StartsWith('$') ? Codes.ReservedMember : Codes.UnknownMember, message: $"Map has no member \"{m.Name}\".", at: m.Value, value: m.Name);
            }
        }

        JsonObject container = map["$container"] as JsonObject ?? throw site.Fail(Codes.MissingMember, message: "Map needs $container.", at: map);
        JsonValue root = map["root"] ?? throw site.Fail(Codes.MissingMember, message: "Map needs root.", at: map);
        if (container["profile"] is not JsonString { Value: "world-hsm" })
        {
            throw site.At(site.Path.Member("$container").Member("profile"), element: false).Fail(Codes.Profile, message: "A campaign map has profile world-hsm.", at: container["profile"] ?? container);
        }

        // A dropped port member cannot sit in the original image. Taking that path without
        // attempting the export avoids the refusal a host records as a gameplay exception.
        // Strict export still refuses the member by name.
        if (root is JsonObject mapRoot && HoldsDroppedMember(mapRoot, site.Schema))
        {
            AcceptNestedMap(mapRoot, site);
            return new NestedDocumentNode(Nested.Name, image: OwnDocument(container, root: mapRoot));
        }

        EncodeContext nested = new(site.Schema, Nested.Engine, profile: Nested.Name, site.Context.File, site.Context.Limits);
        try
        {
            byte[] payload = Nested.ExportPayload(container, root, context: nested, out string compression, out int level);
            return new NestedDocumentNode(Nested.Name, image: compression == "cfs" ? Cfs.Wrap(payload, level) : payload);
        }
        catch (ConversionException error) when (GameBoundary.LacksImage(error))
        {
            // The image cannot carry the map. The document read accepts that state and still
            // refuses a malformed root. The bytes are the map's own document, which the stream
            // holds after a load. Strict export keeps the refusal above.
            if (root is not JsonObject rootObject)
            {
                throw;
            }

            AcceptNestedMap(rootObject, site);
            return new NestedDocumentNode(Nested.Name, image: OwnDocument(container, root: rootObject));
        }
    }

    private static byte[] Image(TreeValue value, Func<string, string, ConversionException> fail)
    {
        return value is not NestedDocumentNode node
            ? throw fail(Codes.Type, "Map is a nested document.")
            : node.Profile != Nested.Name
            ? throw fail(Codes.Profile, "A campaign map has profile world-hsm.")
            : node.Image.Length == 0 ? throw fail(Codes.Corrupt, "A stored campaign map is not empty.") : node.Image;
    }

    // CFS and HSM images stay on the import path. Anything else that parses as an own document
    // is the map document a campaign save stores when the image cannot carry the map.
    private static bool IsOwnDocument(byte[] image) => !Cfs.HasMagic(image) && (image.Length < 8 || !image.AsSpan(4, length: 4).SequenceEqual(HsmProfile.Magic)) && (GameFiles.IsGzip(image) || GameFiles.IsJsonCandidate(image));

    private static JsonObject NestedOwnDocument(byte[] image, DocumentSite site)
    {
        ReadResult read = GameFiles.Read(image, fileName: site.Context.File);
        (FileProfile? profile, _, JsonObject? container, JsonValue? root) = GameFiles.Envelope(read.Document, fileName: site.Context.File);
        return profile.Name != Nested.Name
            ? throw site.At(site.Path.Member("$container").Member("profile"), element: false).Fail(Codes.Profile, message: "A campaign map has profile world-hsm.", at: container["profile"] ?? container)
            : root is not JsonObject rootObject
            ? throw site.At(site.Path.Member("root"), element: false).Fail(Codes.Type, message: "Map root is an object.", at: root)
            : new JsonObject().Add("$container", container).Add("root", rootObject);
    }

    /// <summary>
    /// True when the map JSON holds a member whose schema projection is drop. A fixed object
    /// omits $class, so the declared class of that member supplies the lookup.
    /// </summary>
    internal static bool HoldsDroppedMember(JsonValue value, FormatSchema schema)
        => HoldsDroppedMember(value, declared: null, schema);

    private static bool HoldsDroppedMember(JsonValue value, SchemaClass? declared, FormatSchema schema)
    {
        if (value is JsonArray array)
        {
            foreach (JsonValue item in array.Items)
            {
                if (HoldsDroppedMember(item, declared: null, schema))
                {
                    return true;
                }
            }

            return false;
        }

        if (value is not JsonObject obj)
        {
            return false;
        }

        SchemaClass? classValue = declared;
        if (obj["$class"] is JsonString named && schema.Find(named.Value) is SchemaClass found)
        {
            classValue = found;
        }

        foreach (JsonMember member in obj.Members)
        {
            if (member.Name.StartsWith('$'))
            {
                continue;
            }

            SchemaProperty? property = classValue?.PropertyByName(member.Name);
            if (property?.Projection == "drop")
            {
                return true;
            }

            SchemaClass? next = property?.Codec is FixedObjectCodec fixedObject ? schema.Find(fixedObject.ClassName) : null;
            if (HoldsDroppedMember(member.Value, declared: next, schema: schema))
            {
                return true;
            }
        }

        return false;
    }

    private static void AcceptNestedMap(JsonObject root, DocumentSite site)
    {
        EncodeContext nested = new(site.Schema, Nested.Engine, profile: Nested.Name, site.Context.File, site.Context.Limits);
        SchemaClass classValue = Nested.RootClass(nested, root);
        JsonObject body = new() { Span = root.Span };
        body.Members.AddRange(root.Members.Where(item => item.Name != "$class"));
        _ = DocumentBackend.Read(body, classValue: classValue, schema: site.Schema, engine: Nested.Engine, path: site.Path.Member("root"), file: site.Context.File);
    }

    private static byte[] OwnDocument(JsonObject container, JsonObject root)
        => GameFiles.Write(GameFiles.NewDocument(GameProfile.WorldMap.WriteKind, container: container, root: root));

    private static byte[] ExportOwnDocument(byte[] image, EncodeContext context, DocumentNodePath path)
    {
        ReadResult read = GameFiles.Read(image, fileName: context.File);
        (FileProfile? profile, string _, JsonObject? container, JsonValue? root) = GameFiles.Envelope(read.Document, fileName: context.File);
        if (profile.Name != Nested.Name)
        {
            throw context.Fail(Codes.Profile, message: "A campaign map has profile world-hsm.", at: container["profile"] ?? container, path);
        }

        if (root is not JsonObject rootObject)
        {
            throw context.Fail(Codes.Type, message: "root is an object.", at: root, path);
        }

        // The nested map uses the caller's lossy flag. A strict caller still refuses the first port member.
        EncodeContext nested = new(context.Schema, engine: Nested.Engine, profile: Nested.Name, file: context.File, limits: context.Limits, allowLossy: context.AllowLossy, losses: context.Losses);
        byte[] payload = Nested.ExportPayload(container, root: rootObject, context: nested, out string compression, out int level);
        return compression == "cfs" ? Cfs.Wrap(payload, level) : payload;
    }
}
