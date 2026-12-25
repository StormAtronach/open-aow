using System.Globalization;
using Aow.Formats.Json;
using Aow.Formats.Tree;
using Aow.Rtl;

namespace Aow.Formats.Original;

/// <summary>
/// One map coordinate stored as three original properties and one document member.
/// Width 1 is an unsigned byte, the two's complement byte of an sbyte. Width 4 is a
/// signed 32-bit integer in the document. The original image accepts only -128 to 127.
/// A component the tree or the document carries is written, and a present zero is written
/// too. An empty coordinate writes no image entry. A document holds the coordinate as a place
/// (<see cref="Mapping.CoordinatePlace"/>). The object with the parts is the form of its residue.
/// </summary>
internal sealed class CoordinateCodec : PropertyCodec
{
    private readonly int _width;
    private readonly int _modelWidth;
    private readonly bool _signed;
    private readonly IntegerCodec _integers;
    private readonly (string Name, int Id)[] _parts;

    private CoordinateCodec(int width, int modelWidth, (string Name, int Id)[] parts)
    {
        _width = width;
        _modelWidth = modelWidth;
        _signed = width != 1;
        _integers = new IntegerCodec(width, signed: _signed, mapping: width == 1 ? IntegerMapping.TwosComplement : IntegerMapping.None);
        _parts = parts;
    }

    internal override bool GroupsEntries => true;

    /// <summary>The three parts of a stored coordinate. An absent part is zero.</summary>
    internal static (int X, int Y, int Level) Parts(RecordNode? node)
    {
        int Part(string name) => node?.Find(name) is IntegerNode number ? (int)number.Value : 0;
        return (Part("X"), Part("Y"), Part("MapLevel"));
    }

    /// <summary>Whether a part is stored although it is zero. The engine does not store such a part.</summary>
    internal static bool HoldsZero(RecordNode node)
    {
        foreach ((string _, TreeValue value) in node.Members)
        {
            if (value is IntegerNode { Value: 0 })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The coordinate as the engine stores it, without its zero parts.</summary>
    internal RecordNode Node((int X, int Y, int Level) place)
    {
        RecordNode node = new();
        foreach ((string name, int value) in new[] { ("X", place.X), ("Y", place.Y), ("MapLevel", place.Level) })
        {
            if (value != 0)
            {
                node.Add(name, new IntegerNode(_width, signed: _integers.LogicalSigned, value: value, _integers.Mapping));
            }
        }

        return node;
    }

    /// <summary>The coordinate of three document numbers without its zero parts, or null when each part is zero.</summary>
    internal TreeValue? ReadParts(JsonInteger x, JsonInteger y, JsonInteger level, DocumentSite site)
    {
        JsonObject parts = new();
        foreach ((string name, JsonInteger value) in new[] { ("X", x), ("Y", y), ("MapLevel", level) })
        {
            if (value.Value != 0)
            {
                _ = parts.Add(name, value);
            }
        }

        return parts.Members.Count == 0 ? null : ReadTree(parts, site);
    }

    /// <summary>Every original property id of the coordinate, in part order.</summary>
    internal IReadOnlyList<int> ImageIds
    {
        get
        {
            int[] ids = new int[_parts.Length];
            for (int i = 0; i < _parts.Length; i++)
            {
                ids[i] = _parts[i].Id;
            }

            return ids;
        }
    }

    internal static CoordinateCodec Create(JsonObject source, string path)
    {
        if (source["width"] is not JsonInteger width || width.Value is not (1 or 4))
        {
            throw new InvalidOperationException($"{path} coordinate width is 1 or 4.");
        }

        if (source["parts"] is not JsonArray parts || parts.Items.Count != 3)
        {
            throw new InvalidOperationException($"{path} coordinate has the parts X, Y and MapLevel.");
        }

        string[] expected = ["X", "Y", "MapLevel"];
        (string Name, int Id)[] parsed = new (string Name, int Id)[3];
        for (int i = 0; i < 3; i++)
        {
            if (parts.Items[i] is not JsonObject part
                || part["name"] is not JsonString { Value: var name }
                || part["id"] is not JsonInteger id)
            {
                throw new InvalidOperationException($"{path} coordinate part {expected[i]} names itself and its id.");
            }

            if (name != expected[i])
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, handler: $"{path} part {i} is {expected[i]}."));
            }

            parsed[i] = (name, (int)id.Value);
        }
        int modelWidth = source["modelWidth"] is JsonInteger declaredModelWidth ? (int)declaredModelWidth.Value : (int)width.Value;
        return modelWidth is not (1 or 4) || modelWidth < width.Value
            ? throw new InvalidOperationException($"{path} coordinate modelWidth is 1 or 4 and no smaller than width.")
            : source["id"] is not JsonInteger property || (int)property.Value != parsed[0].Id
            ? throw new InvalidOperationException($"{path} coordinate id is the id of X.")
            : new CoordinateCodec((int)width.Value, modelWidth, parts: parsed);
    }

    internal override bool StoresImage(TreeValue value) => value is not RecordNode node || node.Members.Count != 0;

    internal override void WriteMemberImage(TreeValue value, EncodeContext context, ObjectWriter writer, ImageFrame frame)
    {
        if (value is not RecordNode node)
        {
            throw context.Fail(Codes.Type, message: $"{frame.Property.Name} is a coordinate.", at: null, frame.Path);
        }

        foreach ((string? name, int id) in _parts)
        {
            TreeValue? found = node.Find(name);
            if (found is null)
            {
                continue;
            }

            DocumentNodePath part = frame.Path.Member(name);
            IntegerNode integer = Require(found, context, name, path: part);
            writer.Begin(id, prop: frame.Property);
            _integers.WriteImage(integer, context, writer.Data, frame: new ImageFrame { Property = frame.Property, Id = id, Path = part });
            writer.End();
        }
    }

    internal override TreeValue ReadGroupImage(DecodeContext context, IReadOnlyList<SlotImage> entries, ImageFrame frame)
    {
        RecordNode node = new();
        foreach (SlotImage entry in entries)
        {
            int index = IndexOf(entry.Id);
            if (index < 0)
            {
                throw context.Fail(Codes.UnknownProperty, message: string.Create(CultureInfo.InvariantCulture, handler: $"{frame.Property.Name} has no part {entry.Id}."), offset: entry.Start, frame.Path);
            }

            string name = _parts[index].Name;
            ImageFrame part = new() { Property = frame.Property, Id = entry.Id, Path = frame.Path.Member(name) };
            node.Add(name, ReadInteger(context, entry.Start, entry.End, name, frame: part));
        }
        return node;
    }

    internal override JsonValue? WriteTree(TreeValue value, DocumentSite site)
    {
        if (value is not RecordNode node)
        {
            throw site.Mismatch($"{site.Property?.Name ?? "The value"} is a coordinate.");
        }

        if (node.Members.Count == 0)
        {
            return null;
        }

        JsonObject json = new();
        foreach ((string? name, _) in _parts)
        {
            TreeValue? found = node.Find(name);
            if (found is null)
            {
                continue;
            }

            DocumentSite part = site.At(site.Path.Member(name), element: false);
            long number = RequireDocument(found, name, message => part.Mismatch(message));
            CheckDocumentRange(number, stored => part.Fail(Codes.Range, message: $"{name} is outside {DocumentRangeText}.", at: null, value: Text(stored), constraint: DocumentRangeText));
            _ = json.Add(name, _integers.WriteTree(new IntegerNode(_width, signed: _integers.LogicalSigned, value: number, _integers.Mapping), site: part)!);
        }
        foreach ((string? name, _) in node.Members)
        {
            if (IndexOf(name) < 0)
            {
                throw site.At(site.Path.Member(name), element: false).Fail(Codes.UnknownMember, message: $"The coordinate has no member \"{name}\".", value: name);
            }
        }

        return json;
    }

    internal override TreeValue? ReadTree(JsonValue value, DocumentSite site)
    {
        if (value is not JsonObject objectValue)
        {
            throw site.Mismatch($"{site.Property?.Name ?? "The value"} is a coordinate.", at: value);
        }

        RejectUnknown(objectValue, (member, code, message) => site.At(site.Path.Member(member.Name), element: false).Fail(code, message, at: member.Value, value: member.Name));
        RecordNode node = new();
        foreach ((string? name, int _) in _parts)
        {
            JsonMember? member = objectValue.Find(name);
            if (member is null)
            {
                continue;
            }

            DocumentSite part = site.At(site.Path.Member(name), element: false);
            if (_integers.ReadTree(member.Value, site: part) is not IntegerNode integer)
            {
                throw part.Mismatch($"{name} is an integer.", at: member.Value);
            }

            CheckDocumentRange(integer.Value, number => part.Fail(Codes.Range, message: $"{name} is outside {DocumentRangeText}.", at: member.Value, value: Text(number), constraint: DocumentRangeText));
            node.Add(name, integer);
        }
        return node;
    }

    private int IndexOf(int id) => _parts.FindIndex(item => item.Id == id);
    private int IndexOf(string name) => _parts.FindIndex(item => item.Name == name);

    private IntegerNode ReadInteger(DecodeContext context, int start, int end, string name, ImageFrame frame)
    {
        if (_integers.ReadImage(context, start, end, frame) is not IntegerNode number)
        {
            throw context.Fail(Codes.Type, message: $"{name} is an integer.", offset: start, frame.Path);
        }

        CheckRange(number.Value, value => context.Fail(Codes.Range, message: $"{name} is outside -128 to 127.", offset: start, frame.Path, value: Text(value), constraint: "-128 to 127"));
        return number;
    }

    private IntegerNode Require(TreeValue found, EncodeContext context, string name, DocumentNodePath path)
    {
        if (found is not IntegerNode integer || integer.Width != _width || integer.Signed != _integers.LogicalSigned || integer.Mapping != _integers.Mapping)
        {
            throw context.Fail(Codes.Type, message: $"{name} is an integer.", at: null, path);
        }

        CheckRange(integer.Value, value => context.Fail(_modelWidth == 4 ? Codes.Unrepresentable : Codes.Range, message: $"{name} is outside -128 to 127.", at: null, path, value: Text(value), constraint: "-128 to 127"));
        return integer;
    }

    private long RequireDocument(TreeValue found, string name, Func<string, ConversionException> mismatch)
    {
        return found is not IntegerNode integer || integer.Width != _width || integer.Signed != _integers.LogicalSigned || integer.Mapping != _integers.Mapping
            ? throw mismatch($"{name} is an integer.")
            : integer.Value;
    }

    private string DocumentRangeText => _width == 1 && _modelWidth == 4 ? $"{int.MinValue} to {int.MaxValue}" : "-128 to 127";

    private void CheckDocumentRange(long number, Func<long, ConversionException> fail)
    {
        if (_width != 1 || _modelWidth != 4)
        {
            CheckRange(number, fail);
        }
    }

    private void CheckRange(long number, Func<long, ConversionException> fail)
    {
        if (number is >= -128 and <= 127)
        {
            return;
        }

        throw fail(number);
    }

    private static void RejectUnknown(JsonObject objectValue, Func<JsonMember, string, string, ConversionException> fail)
    {
        foreach (JsonMember member in objectValue.Members)
        {
            if (member.Name is "X" or "Y" or "MapLevel")
            {
                continue;
            }

            string code = member.Name.StartsWith('$') ? Codes.ReservedMember : Codes.UnknownMember;
            throw fail(member, code, $"The coordinate has no member \"{member.Name}\".");
        }
    }
}
