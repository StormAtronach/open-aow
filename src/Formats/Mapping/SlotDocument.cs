using System.Globalization;
using Aow.Formats.Json;
using Aow.Formats.Tree;

namespace Aow.Formats.Mapping;

/// <summary>
/// The document of a list whose items have slots: the children of a node, or a member with a slot
/// base. The <see cref="SlotForm"/> of the list says how the document names a slot.
/// </summary>
internal static class SlotDocument
{
    internal static JsonValue Write(TreeValue value, DocumentSite site, Func<TreeValue, DocumentSite, (JsonMember? Key, int? Original), JsonObject> writeItem)
        => value is SlotListNode node
            ? Write(node.Entries, slots: site.Property!.Slots, site, writeItem)
            : throw site.Mismatch($"{site.Property?.Name ?? "The value"} is objects at slots.");

    internal static JsonValue Write(IReadOnlyList<SlotEntry> items, SlotForm slots, DocumentSite site, Func<TreeValue, DocumentSite, (JsonMember? Key, int? Original), JsonObject> writeItem)
    {
        if (items.Count > site.Context.Limits.CollectionItems)
        {
            throw site.Fail(Codes.Limit, message: "A collection has too many items.", constraint: $"at most {site.Context.Limits.CollectionItems} items");
        }

        HashSet<int> used = [];
        List<(int Slot, JsonObject Item)> written = [with(items.Count)];
        for (int i = 0; i < items.Count; i++)
        {
            (int slot, TreeValue item) = items[i];
            DocumentSite at = site.AtItem(slots.ItemPath(site.Path, position: i, slot, count: items.Count), position: i);
            CheckSlot(slot, site: at);
            if (!used.Add(slot))
            {
                throw at.Fail(Codes.Slot, message: $"Slot {slot.ToString(CultureInfo.InvariantCulture)} of {site.Property?.Name ?? "the list"} is stored twice.");
            }

            if (item is ObjectNode { Slot: int stated } && stated != slot)
            {
                throw at.Fail(Codes.Slot, message: $"The item at slot {slot.ToString(CultureInfo.InvariantCulture)} states slot {stated.ToString(CultureInfo.InvariantCulture)}.");
            }

            written.Add((slot, writeItem(item, at, slots.Mark(item as ObjectNode, slot, position: i, site: at))));
        }

        return slots.Pack(written);
    }

    internal static SlotListNode Read(JsonValue value, DocumentSite site, Func<JsonObject, DocumentSite, int, TreeValue> readItem)
    {
        SlotListNode node = new();
        foreach ((int slot, JsonObject item, DocumentSite at) in site.Property!.Slots.Unpack(value, site))
        {
            CheckSlot(slot, site: at, at: item);
            node.Add(slot, value: readItem(item, at, slot));
        }

        return node;
    }

    internal static void CheckSlot(int slot, DocumentSite site, JsonValue? at = null)
    {
        if (slot < 0)
        {
            throw site.Fail(Codes.MissingMember, message: "A slot is a non-negative integer.", at);
        }

        if (slot >= site.Context.Limits.CollectionItems)
        {
            throw site.Fail(Codes.Limit, message: "A collection has too many items.", at, value: slot.ToString(CultureInfo.InvariantCulture), constraint: $"a slot below {site.Context.Limits.CollectionItems}");
        }
    }
}
