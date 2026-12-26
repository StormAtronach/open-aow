using System.Diagnostics.CodeAnalysis;
using Aow.Formats.Json;
using Aow.Formats.Mapping;
using Aow.Formats.Original;
using Aow.Formats.Schema;

namespace Aow.Formats.Tree;

/// <summary>Where a tree value sits while a document is read or written.</summary>
internal sealed class DocumentSite
{
    public DocumentSite()
    {
    }

    [SetsRequiredMembers]
    private DocumentSite(DocumentSite other)
    {
        Property = other.Property;
        Path = other.Path;
        Schema = other.Schema;
        Engine = other.Engine;
        Context = other.Context;
        Element = other.Element;
        Owner = other.Owner;
        Parent = other.Parent;
        OwnerClass = other.OwnerClass;
        Level = other.Level;
        PlainList = other.PlainList;
        Original = other.Original;
        Holder = other.Holder;
        Position = other.Position;
        Cell = other.Cell;
        Unfilled = other.Unfilled;
    }

    public SchemaProperty? Property { get; init; }
    public required DocumentNodePath Path { get; init; }
    public required FormatSchema Schema { get; init; }
    public required string Engine { get; init; }
    public required EncodeContext Context { get; init; }
    public bool Element { get; init; }

    /// <summary>The object being read. A bit array takes its count from a sibling on this object.</summary>
    public JsonObject? Owner { get; init; }

    /// <summary>
    /// The tree object that holds the member. While a document is read, it has the members that were
    /// read so far. A map level's grid checks its width and height against it.
    /// </summary>
    public ObjectNode? Parent { get; init; }

    /// <summary>The class of the object that holds the member. A map level's class names its field class.</summary>
    public SchemaClass? OwnerClass { get; init; }

    /// <summary>The site of the object that holds the member, and so the way to the objects around it.</summary>
    public DocumentSite? Holder { get; init; }

    /// <summary>The position of the object in its list, or null for an object that is no item of a list.</summary>
    public int? Position { get; init; }

    /// <summary>The cell of the map level that the object is, or null for any other object.</summary>
    public (int X, int Y)? Cell { get; init; }

    /// <summary>The objects that were read and still need their computed values, in the order of the document.</summary>
    public List<UnfilledObject>? Unfilled { get; init; }

    /// <summary>The level of the map that the object stands on, or null when it stands on no level.</summary>
    public int? Level { get; init; }

    /// <summary>The object is a plain list, and its children stand at its own path.</summary>
    public bool PlainList { get; init; }

    /// <summary>What the residue of the holder says about the member that is read.</summary>
    public JsonValue? Original { get; init; }

    public DocumentSite For(SchemaProperty property) => For(property, Parent, OwnerClass);

    /// <summary>The site of a member of <paramref name="parent"/>, an object of <paramref name="ownerClass"/> that stands here.</summary>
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
        Holder = this,
        Unfilled = Unfilled,
    };

    public DocumentSite At(DocumentNodePath path, bool element) => new(this) { Path = path, Element = element, Original = null };

    /// <summary>The site of an item of the list that stands here.</summary>
    public DocumentSite AtItem(DocumentNodePath path, int position) => new(this) { Path = path, Element = false, Original = null, Position = position };

    /// <summary>The site of a cell of the map level whose grid stands here.</summary>
    public DocumentSite AtCell(int x, int y) => new(this) { Path = Path.Item(y).Item(x), Element = false, Original = null, Cell = (x, y) };

    /// <summary>The site of an object that is read. The first object of a document starts the list of computed values.</summary>
    public DocumentSite WithOwner(JsonObject owner) => new(this) { Owner = owner, Unfilled = Unfilled ?? [] };

    /// <summary>The site of an object whose children stand on a level of the map.</summary>
    public DocumentSite OnLevel(int level) => new(this) { Level = level };

    /// <summary>The site of an object whose document value is its list.</summary>
    public DocumentSite AsPlainList() => new(this) { PlainList = true };

    /// <summary>Whether the class of the object around this one is <paramref name="className"/> or inherits it.</summary>
    public bool IsHeldBy(string className) => OwnerClass is { } holder && Schema.Find(className) is { } sought && holder.InheritsFrom(sought);

    /// <summary>The nearest object around this one whose class is <paramref name="className"/> or inherits it, or null.</summary>
    public ObjectNode? Nearest(string className)
    {
        SchemaClass? sought = Schema.Find(className);
        for (DocumentSite? site = this; sought is not null && site is not null; site = site.Holder)
        {
            if (site.OwnerClass?.InheritsFrom(sought) == true)
            {
                return site.Parent;
            }
        }

        return null;
    }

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

/// <summary>An object of a document that was read and whose computed values are not filled in yet.</summary>
internal sealed record UnfilledObject(ObjectNode Node, SchemaClass Class, StoredResidue Residue, DocumentSite Site)
{
    // The synthesized hash takes the identity hash of the record's EqualityContract type, and game code takes no identity hash (issue 417).
    public override int GetHashCode()
        => throw new NotSupportedException("UnfilledObject does not support identity hashing on the game thread (issue 417).");
}
