using Aow.Formats.Json;
using Aow.Formats.Schema;
using Aow.Formats.Tree;

namespace Aow.Formats.Mapping;

/// <summary>
/// The values of one original object that the rules of the document cannot compute back. The
/// document keeps them in <c>$original</c>, by original member name. A document that loses its
/// <c>$original</c> still loads, and an export then writes the computed values.
/// </summary>
internal sealed class Residue
{
    internal const string Member = "$original";

    /// <summary>The slot of an item, where its list does not give it.</summary>
    internal const string Slot = "$slot";

    /// <summary>The members that the original does not store, although their kind is always stored.</summary>
    internal const string Absent = "$absent";

    private readonly JsonObject _values = new();
    private readonly SortedSet<string> _absent = [with(StringComparer.Ordinal)];
    private int? _slot;

    internal void AddAbsent(string name) => _ = _absent.Add(name);

    internal void AddSlot(int slot) => _slot = slot;

    internal void Add(string name, JsonValue value) => _ = _values.Add(name, value);

    /// <summary>Appends <c>$original</c> to an object that has any residue.</summary>
    internal void WriteTo(JsonObject json)
    {
        JsonObject original = new();
        if (_slot is int slot)
        {
            _ = original.Add(Slot, new JsonInteger(slot));
        }

        if (_absent.Count != 0)
        {
            JsonArray names = new();
            names.Items.AddRange(_absent.Select(static name => new JsonString(name)));
            _ = original.Add(Absent, names);
        }

        original.Members.AddRange(_values.Members);
        if (original.Members.Count != 0)
        {
            _ = json.Add(Member, original);
        }
    }

    /// <summary>The slot that the residue of an item states, or null.</summary>
    internal static int? SlotOf(JsonObject item, DocumentSite site)
    {
        return (item[Member] as JsonObject)?[Slot] is not { } value
            ? null
            : value is JsonInteger { Value: >= 0 and <= int.MaxValue } slot
            ? (int)slot.Value
            : throw site.ForName(Member).ForName(Slot).Fail(Codes.Range, message: "The $slot is a non-negative integer.", at: value);
    }
}

/// <summary>The <c>$original</c> of one object of a document that is read.</summary>
internal sealed class StoredResidue
{
    private readonly JsonObject? _values;
    private readonly HashSet<string> _absent = [with(StringComparer.Ordinal)];

    internal StoredResidue(JsonObject document, SchemaClass classValue, DocumentSite site)
    {
        if (document.Find(Residue.Member) is not { } member)
        {
            return;
        }

        DocumentSite at = site.ForName(Residue.Member);
        _values = member.Value as JsonObject ?? throw at.Mismatch("$original is an object.", at: member.Value);
        foreach (JsonMember value in _values.Members)
        {
            if (value.Name == Residue.Absent)
            {
                ReadAbsent(value.Value, classValue, site: at.ForName(Residue.Absent));
            }
            else if (value.Name != Residue.Slot && classValue.PropertyByName(value.Name) is null)
            {
                throw at.ForName(value.Name).Fail(value.Name.StartsWith('$') ? Codes.ReservedMember : Codes.UnknownMember,
                    message: $"Class {classValue.Name} has no original member \"{value.Name}\".", at: value.Value, value: value.Name);
            }
        }
    }

    internal bool IsAbsent(string name) => _absent.Contains(name);

    internal JsonValue? this[string name] => _values?[name];

    private void ReadAbsent(JsonValue value, SchemaClass classValue, DocumentSite site)
    {
        JsonArray names = value as JsonArray ?? throw site.Mismatch("$absent is a list of member names.", at: value);
        for (int i = 0; i < names.Items.Count; i++)
        {
            DocumentSite at = site.At(site.Path.Item(i), element: true);
            string name = names.Items[i] is JsonString text ? text.Value : throw at.Mismatch("$absent is a list of member names.", at: names.Items[i]);
            if (classValue.PropertyByName(name) is null)
            {
                throw at.Fail(Codes.UnknownMember, message: $"Class {classValue.Name} has no original member \"{name}\".", at: names.Items[i], value: name);
            }

            _ = _absent.Add(name);
        }
    }
}
