using System.Globalization;
using Aow.Formats.Json;
using Aow.Formats.Schema;
using Aow.Formats.Tree;

namespace Aow.Formats.Mapping;

/// <summary>
/// What the slot of an item means in one list, and so how the document says it. The schema
/// declares the form of each list whose slot is not the position. A slot that the form does not
/// give is residue of the item.
/// </summary>
internal abstract class SlotForm
{
    /// <summary>The slot is the position in the list. It is the form of a list that declares nothing.</summary>
    internal static SlotForm Position { get; } = new PositionSlots();

    /// <summary>The member of the document that names the slot and that no member of the class holds, or null.</summary>
    internal virtual string? KeyName => null;

    internal static SlotForm Parse(JsonValue? source, string path)
    {
        if (source is null)
        {
            return Position;
        }

        JsonObject facts = source as JsonObject ?? throw new InvalidOperationException($"{path} slots is an object.");
        string Text(string name) => (facts[name] as JsonString)?.Value ?? throw new InvalidOperationException($"{path} slots needs {name}.");
        int Number(string name) => facts[name] is JsonInteger number ? (int)number.Value : throw new InvalidOperationException($"{path} slots needs {name}.");
        string kind = Text("kind");
        return kind is "position" or "unread" ? Position
            : kind == "member" ? new MemberSlots(Text("member"))
            : kind == "number" ? new NumberedSlots(Text("name"), first: Number("first"), count: facts["count"] is null ? null : Number("count"))
            : kind == "name" ? new NamedSlots([.. ((JsonArray)facts["names"]!).Items.Cast<JsonString>().Select(static name => name.Value)], isDense: facts["dense"] is JsonBoolean { Value: true })
            : kind == "fixed" ? new FixedSlot(Number("slot"))
            : throw new InvalidOperationException($"{path} has the unknown slot kind {kind}.");
    }

    /// <summary>The path of an item in the document.</summary>
    internal virtual DocumentNodePath ItemPath(DocumentNodePath list, int position, int slot, int count) => list.Item(position);

    /// <summary>
    /// Why the document has no place for a slot, or null. An original file with such a slot is refused
    /// when it is read. A game that starts from it cannot be saved.
    /// </summary>
    internal virtual string? Refusal(int slot, SchemaClass? ownerClass) => null;

    /// <summary>What the slots of the list are limited to, or null.</summary>
    internal virtual string? Constraint => null;

    /// <summary>The document member that names the slot of an item, and the slot when the document does not give it.</summary>
    internal abstract (JsonMember? Key, int? Original) Mark(ObjectNode? item, int slot, int position, DocumentSite site);

    /// <summary>The document value of the list, from its items in stored order.</summary>
    internal virtual JsonValue Pack(IReadOnlyList<(int Slot, JsonObject Item)> items)
    {
        JsonArray array = new();
        array.Items.AddRange(items.Select(static item => item.Item));
        return array;
    }

    /// <summary>The items of a document list with their slots and paths.</summary>
    internal List<(int Slot, JsonObject Item, DocumentSite Site)> Unpack(JsonValue value, DocumentSite site)
    {
        List<(int? Stated, JsonObject Item, DocumentSite Site)> items = Items(value, site);
        List<(int Slot, JsonObject Item, DocumentSite Site)> result = [with(items.Count)];
        for (int i = 0; i < items.Count; i++)
        {
            (int? stated, JsonObject item, DocumentSite at) = items[i];
            result.Add((Residue.SlotOf(item, site: at) ?? stated ?? i, item, at.AtItem(at.Path, position: i)));
        }

        HashSet<int> used = [];
        if (result.TrueForAll(item => used.Add(item.Slot)))
        {
            return result;
        }

        // An item with a stated slot stays where it is. A list that a person changed can hold the
        // slot of a residue twice, and the residue then no longer describes the list.
        used.Clear();
        for (int i = 0; i < items.Count; i++)
        {
            int? stated = items[i].Stated;
            (_, JsonObject item, DocumentSite at) = result[i];
            result[i] = used.Add(stated ?? i)
                ? (stated ?? i, item, at)
                : throw at.Fail(Codes.Slot, message: $"{site.Property?.Name ?? "The list"} holds slot {(stated ?? i).ToString(CultureInfo.InvariantCulture)} twice.", at: item);
        }

        return result;
    }

    private protected virtual List<(int? Stated, JsonObject Item, DocumentSite Site)> Items(JsonValue value, DocumentSite site)
    {
        string name = site.Property?.Name ?? "The value";
        JsonArray array = value as JsonArray ?? throw site.Mismatch($"{name} is an array.", at: value);
        if (array.Items.Count > site.Context.Limits.CollectionItems)
        {
            throw site.Fail(Codes.Limit, message: "A collection has too many items.", at: array, value: null, constraint: $"at most {site.Context.Limits.CollectionItems} items");
        }

        List<(int?, JsonObject, DocumentSite)> items = [with(array.Items.Count)];
        for (int i = 0; i < array.Items.Count; i++)
        {
            DocumentSite at = site.At(site.Path.Item(i), element: false);
            JsonObject item = array.Items[i] as JsonObject ?? throw at.Mismatch($"An item of {name} is an object.", at: array.Items[i]);
            items.Add((Stated(item, site: at), item, at));
        }

        return items;
    }

    /// <summary>The slot that the document states for an item, or null when it is the position.</summary>
    private protected abstract int? Stated(JsonObject item, DocumentSite site);
}

/// <summary>The slot is the position. The load drops a gap between two slots, so a gap is residue.</summary>
internal sealed class PositionSlots : SlotForm
{
    internal override (JsonMember? Key, int? Original) Mark(ObjectNode? item, int slot, int position, DocumentSite site)
        => (null, slot == position ? null : slot);

    private protected override int? Stated(JsonObject item, DocumentSite site) => null;
}

/// <summary>The slot is the value of an integer member of the item, such as the number of a player.</summary>
internal sealed class MemberSlots(string member) : SlotForm
{
    internal override (JsonMember? Key, int? Original) Mark(ObjectNode? item, int slot, int position, DocumentSite site)
        => (null, (item?.Find(member) is IntegerNode number ? number.Value : 0) == slot ? null : slot);

    private protected override int? Stated(JsonObject item, DocumentSite site)
        => item[member] switch
        {
            null => 0,
            JsonInteger { Value: >= 0 and <= int.MaxValue } number => (int)number.Value,
            JsonValue value => throw site.ForName(member).Fail(Codes.Range, message: $"{member} is a non-negative integer.", at: value),
        };
}

/// <summary>The slot is a number that the document names, such as the place in a bag. The class of the item has no such member.</summary>
internal sealed class NumberedSlots(string name, int first, int? count) : SlotForm
{
    internal override string? KeyName => name;

    internal override (JsonMember? Key, int? Original) Mark(ObjectNode? item, int slot, int position, DocumentSite site)
        => count is int limit && slot >= limit
            ? throw site.Fail(Codes.Range, message: $"Slot {slot.ToString(CultureInfo.InvariantCulture)} is outside the list.", constraint: Range(limit))
            : (new JsonMember(name, new JsonInteger((long)slot + first)), null);

    private protected override int? Stated(JsonObject item, DocumentSite site)
    {
        if (item[name] is not JsonInteger number)
        {
            throw item[name] is { } value
                ? site.ForName(name).Mismatch($"{name} is an integer.", at: value)
                : site.Fail(Codes.MissingMember, message: $"An item of {site.Property?.Name ?? "the list"} needs {name}.", at: item);
        }

        long slot = number.Value - first;
        return slot >= 0 && slot < (count ?? int.MaxValue)
            ? (int)slot
            : throw site.ForName(name).Fail(Codes.Range, message: $"{name} is outside the list.", at: number, value: number.Value.ToString(CultureInfo.InvariantCulture), constraint: count is int limit ? Range(limit) : $"at least {first}");
    }

    private string Range(int limit) => string.Create(CultureInfo.InvariantCulture, handler: $"{first} to {first + limit - 1}");
}

/// <summary>
/// Each slot has a fixed name. The document is an object keyed by it, such as the worn items of a
/// hero. The order of its members means nothing, so the items are always in the order of the slots.
/// A dense list has no gap, such as the levels of a map: the game numbers them by their position.
/// </summary>
internal sealed class NamedSlots(string[] names, bool isDense) : SlotForm
{
    /// <summary>The places of the list.</summary>
    internal override string Constraint => $"one of {string.Join(", ", value: names)}";

    internal override string? Refusal(int slot, SchemaClass? ownerClass)
        => slot < names.Length ? null
            : ownerClass?.InheritsFrom("MapContainer") == true ? MapLevels.TooMany
            : $"Slot {slot.ToString(CultureInfo.InvariantCulture)} has no name.";

    internal override DocumentNodePath ItemPath(DocumentNodePath list, int position, int slot, int count)
        => slot >= 0 && slot < names.Length ? list.Member(names[slot]) : list.Item(position);

    internal override (JsonMember? Key, int? Original) Mark(ObjectNode? item, int slot, int position, DocumentSite site)
        => Refusal(slot, ownerClass: site.OwnerClass) is { } refusal ? throw site.Fail(Codes.Range, message: refusal, constraint: Constraint)
            : isDense && slot != position ? throw Gap(slot, position, site, at: null)
            : (null, null);

    internal override JsonValue Pack(IReadOnlyList<(int Slot, JsonObject Item)> items)
    {
        JsonObject table = new();
        table.Members.AddRange(items.OrderBy(static item => item.Slot).Select(item => new JsonMember(names[item.Slot], item.Item)));
        return table;
    }

    private protected override List<(int? Stated, JsonObject Item, DocumentSite Site)> Items(JsonValue value, DocumentSite site)
    {
        // An empty list reads as an empty table. It is the default of every list.
        if (value is JsonArray { Items.Count: 0 })
        {
            return [];
        }

        string name = site.Property?.Name ?? "The value";
        JsonObject table = value as JsonObject ?? throw site.Mismatch($"{name} is an object with a member for each place.", at: value);
        List<(int?, JsonObject, DocumentSite)> items = [with(table.Members.Count)];
        foreach (JsonMember member in table.Members)
        {
            DocumentSite at = site.ForName(member.Name);
            int slot = Array.IndexOf(names, value: member.Name);
            items.Add(slot < 0
                ? throw at.Fail(Codes.UnknownMember, message: $"{name} has no place \"{member.Name}\".", at: member.Value, value: member.Name, constraint: Constraint)
                : (slot, member.Value as JsonObject ?? throw at.Mismatch($"An item of {name} is an object.", at: member.Value), at));
        }

        items = [.. items.OrderBy(static item => item.Item1)];
        for (int i = 0; isDense && i < items.Count; i++)
        {
            (int? slot, JsonObject item, DocumentSite at) = items[i];
            _ = slot == i ? i : throw Gap(slot!.Value, position: i, site: at, at: item);
        }

        return items;
    }

    private protected override int? Stated(JsonObject item, DocumentSite site) => null;

    private ConversionException Gap(int slot, int position, DocumentSite site, JsonValue? at)
        => site.Fail(Codes.Slot, message: $"The list has {names[slot]} without {names[Math.Min(position, names.Length - 1)]}.", at, value: names[slot]);
}

/// <summary>
/// The node has one child, at a fixed slot. The document holds the child itself. A node with
/// another number of children keeps the list form.
/// </summary>
internal sealed class FixedSlot(int fixedSlot) : SlotForm
{
    internal override DocumentNodePath ItemPath(DocumentNodePath list, int position, int slot, int count) => count == 1 ? list : list.Item(position);

    internal override (JsonMember? Key, int? Original) Mark(ObjectNode? item, int slot, int position, DocumentSite site)
        => (null, slot == position + fixedSlot ? null : slot);

    internal override JsonValue Pack(IReadOnlyList<(int Slot, JsonObject Item)> items) => items.Count == 1 ? items[0].Item : base.Pack(items);

    private protected override List<(int? Stated, JsonObject Item, DocumentSite Site)> Items(JsonValue value, DocumentSite site)
    {
        if (value is JsonObject only)
        {
            return [(fixedSlot, only, site)];
        }

        List<(int? Stated, JsonObject Item, DocumentSite Site)> items = base.Items(value, site);
        return [.. items.Select((item, position) => ((int?)(fixedSlot + position), item.Item, item.Site))];
    }

    private protected override int? Stated(JsonObject item, DocumentSite site) => null;
}
