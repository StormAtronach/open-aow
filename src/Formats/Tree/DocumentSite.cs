using Aow.Formats.Json;
using Aow.Formats.Original;
using Aow.Formats.Schema;

namespace Aow.Formats.Tree;

/// <summary>Where a tree value sits while a document is read or written.</summary>
internal sealed class DocumentSite
{
    public SchemaProperty? Property { get; init; }
    public required DocumentNodePath Path { get; init; }
    public required FormatSchema Schema { get; init; }
    public required string Engine { get; init; }
    public required EncodeContext Context { get; init; }
    public bool Element { get; init; }

    /// <summary>The object being read. A bit array takes its count from a sibling on this object.</summary>
    public JsonObject? Owner { get; init; }

    /// <summary>The tree object being written. A map level's grid checks its width and height against it.</summary>
    public ObjectNode? Parent { get; init; }

    /// <summary>The class of the object being read or written. A map level's class names its field class.</summary>
    public SchemaClass? OwnerClass { get; init; }

    /// <summary>The level of the map that the object stands on, or null when it stands on no level.</summary>
    public int? Level { get; init; }

    /// <summary>The object is a plain list, and its children stand at its own path.</summary>
    public bool PlainList { get; init; }

    /// <summary>What the residue of the holder says about the member that is read.</summary>
    public JsonValue? Original { get; init; }

    public DocumentSite For(SchemaProperty property) => For(property, Parent, OwnerClass);

    /// <summary>The site of a member of <paramref name="parent"/>, an object of <paramref name="ownerClass"/>.</summary>
    public DocumentSite For(SchemaProperty property, ObjectNode? parent, SchemaClass? ownerClass, JsonValue? original = null) => new()
    {
        Property = property,
        Path = ownerClass?.MemberPath(Path, property, PlainList) ?? Path.Member(property.Name),
        Level = Level,
        Original = original,
        Schema = Schema,
        Engine = Engine,
        Context = Context,
        Owner = Owner,
        Parent = parent,
        OwnerClass = ownerClass,
    };

    public DocumentSite At(DocumentNodePath path, bool element) => new()
    {
        Property = Property,
        Path = path,
        Schema = Schema,
        Engine = Engine,
        Context = Context,
        Element = element,
        Level = Level,
        PlainList = PlainList,
        Owner = Owner,
        Parent = Parent,
        OwnerClass = OwnerClass,
    };

    /// <summary>The site of an object that is read, on its own level or on the level around it.</summary>
    public DocumentSite WithOwner(JsonObject owner) => new()
    {
        Property = Property,
        Path = Path,
        Schema = Schema,
        Engine = Engine,
        Context = Context,
        Element = Element,
        Level = Level,
        PlainList = PlainList,
        Owner = owner,
        Parent = Parent,
        OwnerClass = OwnerClass,
    };

    /// <summary>The site of an object whose children stand on a level of the map.</summary>
    public DocumentSite OnLevel(int level) => Copy(level, PlainList);

    /// <summary>The site of an object whose document value is its list.</summary>
    public DocumentSite AsPlainList() => Copy(Level, plainList: true);

    private DocumentSite Copy(int? level, bool plainList) => new()
    {
        Property = Property,
        Path = Path,
        Schema = Schema,
        Engine = Engine,
        Context = Context,
        Element = Element,
        Level = level,
        PlainList = plainList,
        Owner = Owner,
        Parent = Parent,
        OwnerClass = OwnerClass,
    };

    public ConversionException Fail(string code, string message, JsonValue? at = null, string? value = null, string? constraint = null)
    {
        ConversionException error = TreeErrors.Fail(code, message, Path, at, value, constraint);
        return Context.File is null || error.Diagnostic.File is not null
            ? error
            : new ConversionException(error.Diagnostic with { File = Context.File });
    }

    public ConversionException Mismatch(string message, JsonValue? at = null)
        => Fail(Codes.Type, message, at, value: at?.KindName);

    public void RequireText(string text, JsonValue? at = null)
    {
        if (TextCodec.Problem(text, limit: Context.Limits.StringBytes) is { } problem)
        {
            throw Fail(problem.Code, problem.Message, at, problem.Value, problem.Constraint);
        }
    }
}
