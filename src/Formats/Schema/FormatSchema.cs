
using System.Security.Cryptography;
using Aow.Formats.Json;
using Aow.Formats.Mapping;
using Aow.Formats.Original;
using Aow.Formats.Tree;
using Aow.Rtl;

namespace Aow.Formats.Schema;

/// <summary>
/// The embedded, hand-owned schema (own-formats.md 2.2): stable class names, parents, class ids
/// and engine enlistments, and per property its stable name, legacy id, codec and canonical
/// ordinal. Ordinary members follow the effective order of each class, which is the inherited
/// ReadWrite call order with the stored children last.
/// </summary>
public sealed class FormatSchema
{
    private readonly Dictionary<string, SchemaClass> _classes = [with(StringComparer.Ordinal)];
    private readonly Dictionary<string, Dictionary<int, SchemaClass>> _engines = [with(StringComparer.Ordinal)];
    private readonly List<string> _ambiguities = [];
    private readonly List<(string Engine, int Id)> _ambiguous = [];

    /// <summary>Class ids that one engine table enlists for two classes, measured at load.</summary>
    public IReadOnlyList<string> RegistrationAmbiguities => _ambiguities;

    /// <summary>The engine tables, by context name.</summary>
    public IReadOnlyCollection<string> Engines => _engines.Keys;

    public int Version { get; }

    /// <summary>The schema stores a generic list. The test schema sets this. Product schemas do not.</summary>
    public bool StoresLists { get; }

    /// <summary>SHA-256 of the normalized schema text, pinned in versions.json.</summary>
    public string Hash { get; }

    public IReadOnlyCollection<SchemaClass> Classes => _classes.Values;

    private static readonly Lazy<FormatSchema> s_embedded = new(LoadEmbedded);

    /// <summary>
    /// A test installs a schema here so one migration step can be observed not to read <see cref="Current"/>.
    /// Production leaves it null. <see cref="Current"/> is then the embedded schema after one null comparison.
    /// The persist path does not read this field.
    /// </summary>
    internal static FormatSchema? Substituted { get; }

    public static FormatSchema Current => Substituted ?? s_embedded.Value;

    private static FormatSchema LoadEmbedded()
    {
        using Stream stream = typeof(FormatSchema).Assembly.GetManifestResourceStream("Aow.Formats.schema.json")
            ?? throw new InvalidOperationException("The embedded schema is missing.");
        using MemoryStream memory = new();
        stream.CopyTo(memory);
        return Load(memory.ToArray(), file: "schema.json");
    }

    public static FormatSchema Load(byte[] utf8, string file)
    {
        JsonObject root = JsonReader.Parse(utf8, file) as JsonObject
            ?? throw new InvalidOperationException("The schema is not an object.");
        return new FormatSchema(root, hash: Convert.ToHexStringLower(SHA256.HashData(JsonWriter.ToUtf8(root))));
    }

    private FormatSchema(JsonObject root, string hash)
    {
        Hash = hash;
        Version = (int)((JsonInteger)root["version"]!).Value;
        StoresLists = root["lists"] is JsonBoolean { Value: true };
        JsonArray list = (JsonArray)root["classes"]!;
        foreach (JsonValue item in list.Items)
        {
            SchemaClass schemaClass = new((JsonObject)item, schema: this);
            _classes.Add(schemaClass.Name, schemaClass);
        }
        if (root["legacyShapes"] is JsonArray shapes)
        {
            foreach (JsonValue item in shapes.Items)
            {
                JsonObject shape = (JsonObject)item;
                SchemaClass schemaClass = new(shape, schema: this, shapeOf: ((JsonString)shape["class"]!).Value);
                _legacyShapes.Add((((JsonString)shape["context"]!).Value, schemaClass.Name), (((JsonString)shape["name"]!).Value, schemaClass));
            }
        }

        foreach (SchemaClass schemaClass in _classes.Values)
        {
            schemaClass.Link(this);
        }

        foreach ((_, SchemaClass? schemaClass) in _legacyShapes.Values)
        {
            schemaClass.Complete();
        }

        foreach (SchemaClass schemaClass in _classes.Values)
        {
            schemaClass.Complete();
        }

        foreach (SchemaClass schemaClass in _classes.Values)
        {
            foreach (string engine in schemaClass.Engines)
            {
                if (schemaClass.Id is not int id)
                {
                    throw new InvalidOperationException($"Class {schemaClass.Name} is enlisted without an id.");
                }

                if (!_engines.TryGetValue(engine, out Dictionary<int, SchemaClass>? table))
                {
                    _engines[engine] = table = [];
                }

                if (!table.TryAdd(id, schemaClass))
                {
                    _ambiguities.Add($"engine {engine} class id {id}: {table[id].Name} and {schemaClass.Name}");
                    _ambiguous.Add((engine, id));
                }
            }
        }
        // An _ambiguous id resolves to nothing, so a stored instance of it is refused, not guessed.
        foreach ((string? engine, int id) in _ambiguous)
        {
            _ = _engines[engine].Remove(id);
        }
    }

    private readonly Dictionary<(string Context, string Class), (string Rule, SchemaClass Shape)> _legacyShapes = [];

    /// <summary>A named legacy shape of a class in one context, such as LEGACY_VALLEY01_SPRITE.</summary>
    public (string Rule, SchemaClass Shape)? LegacyShape(string context, string className)
    {
        foreach (string candidate in Contexts(context))
        {
            (string Rule, SchemaClass Shape)? found = Lookup(candidate, className: className);
            if (found is not null)
            {
                return found;
            }
        }
        return null;
    }

    private (string Rule, SchemaClass Shape)? Lookup(string context, string className)
    {
        if (_legacyShapes.TryGetValue((context, className), out (string Rule, SchemaClass Shape) shape))
        {
            return shape;
        }

        string? resolved = NameTable.ResolveStored(className);
        return resolved is null || resolved == className || !_legacyShapes.TryGetValue((context, resolved), out shape) ? null : shape;
    }

    // The stored context names the class with its current name or with the Delphi name.
    private static IEnumerable<string> Contexts(string context)
    {
        yield return context;
        int dot = context.LastIndexOf('.');
        if (dot <= 0)
        {
            yield break;
        }

        string head = context[..dot];
        string tail = context[(dot + 1)..];
        string? delphi = NameTable.DelphiName(head);
        if (delphi is not null && delphi != head)
        {
            yield return $"{delphi}.{tail}";
        }

        string? stored = NameTable.ResolveStored(head);
        if (stored is not null && stored != head)
        {
            yield return $"{stored}.{tail}";
        }
    }

    public SchemaClass? Find(string name)
    {
        if (_classes.TryGetValue(name, out SchemaClass? found))
        {
            return found;
        }

        string? resolved = NameTable.ResolveStored(name);
        if (resolved is not null && resolved != name && _classes.TryGetValue(resolved, out found))
        {
            return found;
        }
        // A current schema answers a Delphi name. A version 1 or 2 schema answers the current name.
        string? delphi = resolved is null ? null : NameTable.DelphiName(resolved);
        return delphi is not null && delphi != name && _classes.TryGetValue(delphi, out found) ? found : null;
    }

    public SchemaClass Get(string name)
        => Find(name) ?? throw new InvalidOperationException($"The schema has no class {name}.");

    /// <summary>Resolves a stored class id through one engine table only (own-formats.md 2.2).</summary>
    public SchemaClass? Resolve(string engine, int classId)
        => _engines.TryGetValue(engine, out Dictionary<int, SchemaClass>? table) ? table.GetValueOrDefault(classId) : null;

    public IReadOnlyDictionary<int, SchemaClass> EngineTable(string engine) => _engines[engine];
}

/// <summary>
/// The current version's pins in versions.json (own-formats.md 2.6 and 3.1): the persisted
/// classes whose game load needs a unit mapping registered by Aow.Game, and the kind classes
/// that keep their accepted flat mapping until the briefs that map their cases.
/// </summary>
public static class FormatVersions
{
    private static readonly Lazy<JsonObject> s_current = new(() =>
    {
        using Stream stream = typeof(FormatSchema).Assembly.GetManifestResourceStream("Aow.Formats.versions.json")
            ?? throw new InvalidOperationException("The embedded versions.json is missing.");
        using MemoryStream memory = new();
        stream.CopyTo(memory);
        JsonObject current = (JsonObject)JsonReader.Parse(memory.ToArray(), file: "versions.json");
        return current["version"] is not JsonInteger { Value: OwnFormat.CurrentVersion }
            ? throw new InvalidOperationException("versions.json does not pin the current version.")
            : current;
    });

    public static IReadOnlyList<string> UnitMappings => Names("unitMappings");

    public static IReadOnlyList<string> FlatMappings => Names("flatMappings");

    private static string[] Names(string member)
        => s_current.Value[member] is JsonArray names ? [.. names.Items.Select(name => ((JsonString)name).Value)] : [];
}

public sealed class SchemaClass
{
    private readonly JsonObject _source;
    private readonly List<SchemaProperty> _own = [];
    private readonly List<int> _ownSkippedIds = [];
    private List<SchemaProperty> _effective = [];
    private readonly Dictionary<int, SchemaProperty> _byId = [];
    private readonly HashSet<int> _skippedIds = [];
    private readonly Dictionary<string, SchemaProperty> _byName = [with(StringComparer.Ordinal)];
    private readonly List<SchemaProperty> _dynamic = [];
    private readonly Dictionary<string, SchemaProperty> _byDocumentName = [with(StringComparer.Ordinal)];
    private readonly Dictionary<string, int> _ordinals = [with(StringComparer.Ordinal)];
    private readonly string? _parentName;
    private bool _completed;

    internal SchemaClass(JsonObject source, FormatSchema schema, string? shapeOf = null)
    {
        _source = source;
        Name = shapeOf ?? ((JsonString)source["name"]!).Value;
        if (shapeOf is not null)
        {
            Inherits = false;
            KeepsChildren = false;
            Engines = [];
            _own.AddRange(((JsonArray)source["properties"]!).Items.Select(item => new SchemaProperty((JsonObject)item, owner: this, schema: schema)));

            if (source["skippedIds"] is JsonArray shapeSkipped)
            {
                ReadSkippedIds(shapeSkipped);
            }

            return;
        }
        _parentName = (source["parent"] as JsonString)?.Value;
        Id = source["id"] is JsonInteger id ? (int)id.Value : null;
        Engines = source["engines"] is JsonArray engines ? engines.Items.Select(engine => ((JsonString)engine).Value).ToArray() : [];
        Inherits = source["inherits"] is not JsonBoolean { Value: false };
        KeepsChildren = source["children"] is not JsonBoolean { Value: false };
        FieldClassName = (source["fieldClass"] as JsonString)?.Value;
        Mapping = source["mapping"] is JsonObject mapping ? new SchemaMapping(mapping) : null;
        OwnListName = (source["list"] as JsonString)?.Value;
        OwnChildClass = (source["childClass"] as JsonString)?.Value;
        OwnLayers = source["layers"] is JsonArray layers ? [.. layers.Items.Select(static layer => ((JsonString)layer).Value)] : null;
        OwnLayer = (source["layer"] as JsonString)?.Value;
        OwnMoveMarks = MoveMarks.Parse(source["moveMarks"], path: Name);
        OwnSlots = source["slots"] is { } slots ? SlotForm.Parse(slots, path: Name) : null;
        if (source["properties"] is JsonArray properties)
        {
            _own.AddRange(properties.Items.Select(item => new SchemaProperty((JsonObject)item, owner: this, schema: schema)));
        }
        if (source["skippedIds"] is JsonArray skipped)
        {
            ReadSkippedIds(skipped);
        }
    }

    private void ReadSkippedIds(JsonArray skipped)
    {
        foreach (JsonValue item in skipped.Items)
        {
            if (item is not JsonInteger number || number.Value is < int.MinValue or > int.MaxValue)
            {
                throw new InvalidOperationException($"Class {Name} has a non-integer skipped id.");
            }

            _ownSkippedIds.Add((int)number.Value);
        }
    }

    public string Name { get; }
    public int? Id { get; }
    public IReadOnlyList<string> Engines { get; }
    public SchemaClass? Parent { get; private set; }
    public bool Inherits { get; }
    public bool KeepsChildren { get; }
    public string? FieldClassName { get; }

    /// <summary>The case table of a class whose document form is a unit mapping, or null.</summary>
    public SchemaMapping? Mapping { get; }

    private string? OwnListName { get; }

    private SlotForm? OwnSlots { get; }

    /// <summary>The member of the document that holds the children of a node of this class.</summary>
    internal string ListName => OwnListName ?? Parent?.ListName ?? "Items";

    /// <summary>What the slot of a child of this class means.</summary>
    internal SlotForm Slots => OwnSlots ?? Parent?.Slots ?? SlotForm.Position;

    private string? OwnChildClass { get; }

    /// <summary>The class of a child that states none, or null when each child states its class.</summary>
    internal string? ChildClass => OwnChildClass ?? Parent?.ChildClass;

    private IReadOnlyList<string>? OwnLayers { get; }

    /// <summary>The layers of a level of this class, from the bottom. A level without layers lists the objects of each cell.</summary>
    internal IReadOnlyList<string> Layers => OwnLayers ?? Parent?.Layers ?? [];

    private string? OwnLayer { get; }

    /// <summary>The layer that holds the objects of this class that have no state, or null.</summary>
    internal string? Layer => OwnLayer ?? Parent?.Layer;

    private MoveMarks? OwnMoveMarks { get; }

    /// <summary>The move marks that an object of this class sets, or null.</summary>
    internal MoveMarks? MoveMarks => OwnMoveMarks ?? Parent?.MoveMarks;

    /// <summary>
    /// The class holds nothing but its children and facts of the class. A member of this class has
    /// the list itself in the document, without an object around it.
    /// </summary>
    internal bool IsPlainList { get; private set; }

    /// <summary>The class is a level of a map. The places below it leave out its level.</summary>
    public bool HoldsCells { get; private set; }

    /// <summary>The class of the fields of a map level, inherited along the chain.</summary>
    public string? FieldClass => FieldClassName ?? Parent?.FieldClass;

    public IReadOnlyList<SchemaProperty> Own => _own;

    /// <summary>The members in canonical order.</summary>
    public IReadOnlyList<SchemaProperty> Properties => _effective;

    /// <summary>Property ids ignored on original read, not kept in documents and not written.</summary>
    public IReadOnlySet<int> SkippedIds => _skippedIds;

    internal void Link(FormatSchema schema)
    {
        if (_parentName is not null)
        {
            Parent = schema.Find(_parentName)
            ?? throw new InvalidOperationException($"Class {Name} names an unknown parent {_parentName}.");
        }
    }

    public bool InheritsFrom(SchemaClass ancestor)
    {
        for (SchemaClass? current = this; current is not null; current = current.Parent)
        {
            if (current == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    public bool InheritsFrom(string ancestor)
    {
        ArgumentNullException.ThrowIfNull(ancestor);
        string? resolved = StoredName(ancestor);
        for (SchemaClass? current = this; current is not null; current = current.Parent)
        {
            if (current.Name == ancestor || (resolved is not null && current.Name == resolved))
            {
                return true;
            }

            string? stored = StoredName(current.Name);
            if (stored is not null && (stored == ancestor || (resolved is not null && stored == resolved)))
            {
                return true;
            }
        }
        return false;
    }

    // An ambiguous Delphi name has no single stored name. The exact class name still matches above.
    private static string? StoredName(string name)
    {
        try
        {
            return NameTable.ResolveStored(name);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    internal void Complete()
    {
        if (_completed)
        {
            return;
        }

        _completed = true;
        Parent?.Complete();
        List<SchemaProperty> readWrite = [];
        List<SchemaProperty> children = [];
        bool keepChildren = true;
        for (SchemaClass? schemaClass = this; schemaClass is not null; schemaClass = schemaClass.Parent)
        {
            if (!schemaClass.KeepsChildren)
            {
                keepChildren = false;
            }
        }
        // Walk the chain base first, stopping at the first class whose ReadWrite skips its base.
        List<SchemaClass> chain = [];
        for (SchemaClass? schemaClass = this; schemaClass is not null; schemaClass = schemaClass.Parent)
        {
            chain.Add(schemaClass);
            if (!schemaClass.Inherits)
            {
                break;
            }
        }
        chain.Reverse();
        foreach (SchemaClass schemaClass in chain)
        {
            foreach (SchemaProperty property in schemaClass._own)
            {
                // A subclass property with an inherited id shadows the inherited one: the base
                // never writes it for this class (THuntAG id 30, TAoWTerrainResource id 20).
                // A coordinate shadows on any of its three ids, and a subclass id that matches
                // any of those three drops the whole coordinate.
                _ = readWrite.RemoveAll(existing => SharesImageId(existing, incoming: property));
                (property.IsChildrenPhase ? children : readWrite).Add(property);
            }
        }

        if (keepChildren && children.Count == 0)
        {
            // Children come from the custom node's main visit even when the field visit skips the base.
            for (SchemaClass? schemaClass = Parent; schemaClass is not null; schemaClass = schemaClass.Parent)
            {
                foreach (SchemaProperty property in schemaClass._own.Where(candidate => candidate.IsChildrenPhase && !children.Contains(candidate)))
                {
                    children.Add(property);
                }
            }
        }
        if (!keepChildren)
        {
            children.Clear();
        }

        List<SchemaProperty> all = [.. readWrite, .. children];
        if (_source["order"] is JsonArray order)
        {
            Dictionary<string, SchemaProperty> named = all.ToDictionary(property => property.Name, comparer: StringComparer.Ordinal);
            List<SchemaProperty> ordered = [];
            foreach (JsonValue item in order.Items)
            {
                string memberName = ((JsonString)item).Value;
                if (!named.Remove(memberName, out SchemaProperty? property))
                {
                    throw new InvalidOperationException($"Class {Name} orders an unknown member {memberName}.");
                }

                ordered.Add(property);
            }
            if (named.Count != 0)
            {
                throw new InvalidOperationException($"Class {Name} leaves {string.Join(", ", values: named.Keys)} out of its order.");
            }

            all = ordered;
        }
        _effective = all;
        foreach (SchemaProperty property in _effective)
        {
            if (!_byName.TryAdd(property.Name, property))
            {
                throw new InvalidOperationException($"Class {Name} has two members named {property.Name}.");
            }

            foreach (int imageId in property.ImageIds)
            {
                if (!_byId.TryAdd(imageId, property))
                {
                    throw new InvalidOperationException($"Class {Name} has two properties with id {imageId}.");
                }
            }

            if (property.DynamicMinimum is not null)
            {
                _dynamic.Add(property);
            }
        }
        foreach (SchemaProperty property in _effective)
        {
            if (property.IsClassFact)
            {
                continue;
            }

            foreach (string name in property.Codec.DocumentMembers(this) ?? [DocumentName(property)])
            {
                if (!_byDocumentName.TryAdd(name, property))
                {
                    throw new InvalidOperationException($"Class {Name} has two document members named {name}.");
                }
            }
        }

        for (int i = 0; i < _effective.Count; i++)
        {
            _ordinals.Add(_effective[i].Name, i);
        }

        Computed = [.. _effective.Where(static property => property.Computed is not null)];
        IsPlainList = _effective.Exists(static property => property.IsChildrenPhase) && _effective.TrueForAll(static property => property.IsChildrenPhase || property.IsClassFact);
        HoldsCells = _effective.Exists(static property => property.Codec is MapFieldsCodec);
        _dynamic.Sort((left, right) => right.DynamicMinimum!.Value.CompareTo(left.DynamicMinimum!.Value));
        foreach (SchemaClass schemaClass in chain)
        {
            foreach (int skippedId in schemaClass._ownSkippedIds)
            {
                if (schemaClass == this && _own.Any(property => property.ImageIds.Contains(skippedId)))
                {
                    throw new InvalidOperationException($"Class {Name} both declares and skips property id {skippedId}.");
                }

                if (!_byId.ContainsKey(skippedId))
                {
                    _ = _skippedIds.Add(skippedId);
                }
            }
        }
    }

    // True when the two properties share an original id. A coordinate counts each part id.
    private static bool SharesImageId(SchemaProperty existing, SchemaProperty incoming) => incoming.ImageIds.Any(imageId => existing.ImageIds.Contains(imageId));

    public SchemaProperty? PropertyById(int id)
    {
        if (_byId.TryGetValue(id, out SchemaProperty? property))
        {
            return property;
        }

        foreach (SchemaProperty dynamicProperty in _dynamic)
        {
            if (id >= dynamicProperty.DynamicMinimum)
            {
                return dynamicProperty;
            }
        }

        return null;
    }

    /// <summary>Whether this class ignores stored entries of <paramref name="id"/> on original read.</summary>
    public bool IsSkippedId(int id) => _skippedIds.Contains(id);

    /// <summary>The property of that stored name.</summary>
    public SchemaProperty? PropertyByName(string name) => _byName.GetValueOrDefault(name);

    /// <summary>The property that a member of the document names.</summary>
    internal SchemaProperty? PropertyByDocumentName(string name) => _byDocumentName.GetValueOrDefault(name);

    /// <summary>The name of a member in the document. The children of a node take the name that the class gives its list.</summary>
    internal string DocumentName(SchemaProperty property) => property.DocumentName ?? (property.IsChildrenPhase ? ListName : property.Name);

    /// <summary>
    /// The path of a member in the document. The list of a plain list stands at the path of its
    /// object. The root of a document is always an object.
    /// </summary>
    internal DocumentNodePath MemberPath(DocumentNodePath path, SchemaProperty property, bool plainList)
        => plainList && property.IsChildrenPhase && !path.IsRoot ? path : path.Member(DocumentName(property));

    /// <summary>
    /// The document value of a member that is left out, or null when the member has none and its
    /// absence is a value of its own. That is so for a kind without a zero, for the stored members
    /// of a case, and for each member that only the port stores: the load computes it when it is
    /// left out.
    /// </summary>
    internal JsonValue? DefaultOf(SchemaProperty property, DocumentSite site)
    {
        if (property.IsPortOnly || property.IsOptional || Mapping?.StoredMembers.Contains(property.Name) == true)
        {
            return null;
        }

        for (SchemaClass? schemaClass = this; property.IsClassFact && schemaClass is not null; schemaClass = schemaClass.Parent)
        {
            if ((schemaClass._source["defaults"] as JsonObject)?[property.Name] is { } value)
            {
                return value;
            }
        }

        return property.Default ?? property.Codec.DefaultDocument(site);
    }

    public int Ordinal(SchemaProperty property) => _effective.IndexOf(property);

    /// <summary>The members whose value the rest of the document can give, in canonical order.</summary>
    internal IReadOnlyList<SchemaProperty> Computed { get; private set; } = [];

    /// <summary>The place of a member in the canonical order.</summary>
    internal int OrdinalOf(string name) => _ordinals.TryGetValue(name, out int ordinal) ? ordinal : int.MaxValue;

    public override string ToString() => Name;
}

public sealed class SchemaProperty
{
    internal SchemaProperty(JsonObject source, SchemaClass owner, FormatSchema schema)
    {
        Owner = owner;
        Name = ((JsonString)source["name"]!).Value;
        Id = source["id"] is JsonInteger id ? (int)id.Value : null;
        DataId = source["dataId"] is JsonInteger dataId ? (int)dataId.Value : null;
        DynamicMinimum = source["dynamic"] is JsonInteger dynamicMinimum ? (int)dynamicMinimum.Value : null;
        SlotBase = source["slotBase"] is JsonInteger slotBase ? (int)slotBase.Value : null;
        IsChildrenPhase = source["phase"] is JsonString { Value: "children" };
        Codec = PropertyCodec.Create(source, schema, path: $"{owner.Name}.{Name}");
        Projection = source["projection"] is JsonString projection ? projection.Value : null;
        ImageIds = ImageIdList(Id, DataId, Codec);
        DocumentName = (source["document"] as JsonString)?.Value;
        Default = source["default"];
        IsWritten = source["written"] is JsonBoolean { Value: true };
        IsUnstored = source["unstored"] is JsonBoolean { Value: true };
        IsStored = source["stored"] is JsonBoolean { Value: true };
        IsOptional = source["optional"] is JsonBoolean { Value: true };
        IsClassFact = source["classFact"] is JsonBoolean { Value: true };
        Slots = SlotForm.Parse(source["slots"], path: $"{owner.Name}.{Name}");
        Computed = ComputedRule.Parse(source["computed"], path: $"{owner.Name}.{Name}");
        Names = source["names"] is JsonArray names ? new NumberNames([.. names.Items.Cast<JsonString>().Select(static name => name.Value)]) : null;
        Place = source["place"] is JsonBoolean { Value: true } && Codec is IntegerCodec packed
            ? new PackedPlace(packed, absent: source["none"] is JsonInteger none ? none.Value : PackedPlace.None)
            : Codec is CoordinateCodec coordinates ? new CoordinatePlace(coordinates, cornerIsDefault: Default is not null) : null;
    }

    private static int[] ImageIdList(int? id, int? dataId, PropertyCodec codec)
    {
        List<int> ids = [];
        if (id is int own)
        {
            ids.Add(own);
        }

        if (dataId is int storedDataId && !ids.Contains(storedDataId))
        {
            ids.Add(storedDataId);
        }

        if (codec is CoordinateCodec coordinate)
        {
            ids.AddRange(coordinate.ImageIds.Where(imageId => !ids.Contains(imageId)));
        }

        return [.. ids];
    }

    public SchemaClass Owner { get; }
    public string Name { get; }
    public int? Id { get; }

    /// <summary>The second id of a codec that stores two properties, the campaign map's data.</summary>
    public int? DataId { get; }

    /// <summary>Every original id of the property. A coordinate lists its three part ids.</summary>
    public IReadOnlyList<int> ImageIds { get; }
    public int? DynamicMinimum { get; }

    /// <summary>The id of a dynamic member minus this value is its slot. Null for sprites.</summary>
    public int? SlotBase { get; }
    public bool IsChildrenPhase { get; }

    public PropertyCodec Codec { get; }

    /// <summary>The lossy export projection, or null when strict export must keep the member.</summary>
    public string? Projection { get; }

    /// <summary>
    /// Whether only the port stores the member. An empty value and an absent one differ, so the
    /// document writes the member whenever it is stored. The ids of the original lie below.
    /// </summary>
    internal bool IsPortOnly => Id >= 0x4000_0000;

    public bool IsDynamic => DynamicMinimum is not null;

    /// <summary>The name in the document, when it is not the original one.</summary>
    internal string? DocumentName { get; }

    /// <summary>
    /// The document value of a member that is left out, when it is not the zero of the type. It is
    /// also the value that the original does not store, unless <see cref="IsStored"/> says otherwise.
    /// </summary>
    internal JsonValue? Default { get; }

    /// <summary>The writer keeps the member at its default, so that a document reads without the schema.</summary>
    internal bool IsWritten { get; }

    /// <summary>Whether the original leaves out this member at its default, although it stores the default of other members of the kind.</summary>
    internal bool IsUnstored { get; }

    /// <summary>Whether the original stores this member at its default, because it leaves out the zero and the default is another value.</summary>
    internal bool IsStored { get; }

    /// <summary>Whether neither the document nor the original says anything about the member when it is at its default.</summary>
    internal bool IsSilentAtDefault => Place is null && !IsWritten && !IsClassFact && (IsUnstored || Codec.LeavesDefaultOut);

    /// <summary>Whether the original stores the member at its default. The other case is residue.</summary>
    internal bool StoresDefault(DocumentSite site) => IsStored || (!IsUnstored && Codec.StoresDefault(site));

    /// <summary>
    /// Whether the game does something else when the original does not store the member, so an empty
    /// value and an absent one differ and the document writes the member whenever it is stored.
    /// </summary>
    internal bool IsOptional { get; }

    /// <summary>The value is a fact of the class. The class declares it in its defaults.</summary>
    internal bool IsClassFact { get; }

    /// <summary>What the slot of an item of a dynamic member means.</summary>
    internal SlotForm Slots { get; }

    /// <summary>The rule that gives the value of the member, or null when the document states it.</summary>
    internal ComputedRule? Computed { get; }

    /// <summary>The names of the numbers of the member, or null when the document holds the number.</summary>
    internal NumberNames? Names { get; }

    /// <summary>The rule of a member that holds a place of the map, or null.</summary>
    internal PlaceRule? Place { get; }

    public override string ToString() => $"{Owner.Name}.{Name}";
}

/// <summary>
/// The case table of a unit mapping (own-formats.md 2.2 and 2.3): the stored discriminator,
/// the cases by their registration key, and the unknown case that keeps every stored value.
/// Each case field names the stored member it holds.
/// </summary>
public sealed class SchemaMapping
{
    internal SchemaMapping(JsonObject source)
    {
        Name = ((JsonString)source["name"]!).Value;
        Discriminator = ((JsonString)source["discriminator"]!).Value;
        Cases = ((JsonArray)source["cases"]!).Items.Cast<JsonObject>()
            .Select(caseObject => new SchemaCase(((JsonInteger)caseObject["key"]!).Value, Name: ((JsonString)caseObject["case"]!).Value, Fields: Fields(caseObject), Refused: Refused(caseObject))).ToArray();
        JsonObject unknown = (JsonObject)source["unknown"]!;
        Unknown = new SchemaCase(null, Name: ((JsonString)unknown["case"]!).Value, Fields: Fields(unknown), Refused: Refused(unknown));
        StoredMembers = [.. Cases.Append(Unknown).SelectMany(schemaCase => schemaCase.Fields.Select(field => field.Member)).Append(Discriminator).Distinct()];
    }

    private static (string Field, string Member)[] Fields(JsonObject caseObject)
        => [.. ((JsonArray)caseObject["fields"]!).Items.Cast<JsonArray>().Select(pair => (((JsonString)pair.Items[0]).Value, ((JsonString)pair.Items[1]).Value))];

    private static HashSet<string> Refused(JsonObject caseObject)
        => caseObject["refuse"] is JsonArray list
            ? [with(StringComparer.Ordinal), .. list.Items.Cast<JsonString>().Select(fieldName => fieldName.Value)]
            : [with(StringComparer.Ordinal)];

    /// <summary>The name of the unit mapping, such as ProductionOrder.</summary>
    public string Name { get; }

    public string Discriminator { get; }

    public IReadOnlyList<SchemaCase> Cases { get; }

    public SchemaCase Unknown { get; }

    /// <summary>The stored members the mapping owns.</summary>
    public IReadOnlyList<string> StoredMembers { get; }
}

/// <summary>One case: its key (null for the unknown case), its name, its fields and the unused stored members refused when nonzero.</summary>
public sealed record SchemaCase(long? Key, string Name, IReadOnlyList<(string Field, string Member)> Fields, IReadOnlySet<string> Refused)
{
    // The synthesized hash takes the identity hash of the record's EqualityContract type, and game code takes no identity hash (issue 417).
    public override int GetHashCode()
        => throw new NotSupportedException("SchemaCase does not support identity hashing on the game thread (issue 417).");
}
