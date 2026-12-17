using Aow.Formats.Original;
using Aow.Formats.Schema;

namespace Aow.Formats.Tree;

/// <summary>
/// Removes members whose schema projection is <c>drop</c>. Equivalence tests compare an original
/// image, which cannot carry those members, so they strip them after the own document is captured.
/// </summary>
public static class ProjectedMembers
{
    public static void Omit(ObjectNode node, SchemaClass classValue, FormatSchema schema)
    {
        foreach (SchemaProperty property in classValue.Properties)
        {
            TreeValue? child = node.Find(property.Name);
            if (child is null)
            {
                continue;
            }

            if (property.Projection == "drop")
            {
                _ = node.Remove(property.Name);
                continue;
            }

            Walk(child, property, schema);
        }
    }

    /// <summary>
    /// True when <paramref name="node"/> holds a member whose schema projection is drop.
    /// The walk matches <see cref="Omit"/> and leaves the member in place.
    /// </summary>
    public static bool HoldsDrop(ObjectNode node, SchemaClass classValue, FormatSchema schema)
    {
        foreach (SchemaProperty property in classValue.Properties)
        {
            TreeValue? child = node.Find(property.Name);
            if (child is null)
            {
                continue;
            }

            if (property.Projection == "drop")
            {
                return true;
            }

            if (ContainsDrop(child, property, schema))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsDrop(TreeValue value, SchemaProperty? property, FormatSchema schema)
    {
        if (value is ObjectNode child)
        {
            string? className = property?.Codec is FixedObjectCodec fixedObject ? fixedObject.ClassName : child.ClassName;
            return className is not null && schema.Find(className) is SchemaClass nested
                ? HoldsDrop(child, classValue: nested, schema)
                : child.ClassName is not null
                    && schema.Find(child.ClassName) is SchemaClass created
                    && HoldsDrop(child, classValue: created, schema);
        }

        if (value is ChildListNode children)
        {
            foreach (ObjectNode item in children.Children)
            {
                if (ContainsDrop(item, property: null, schema))
                {
                    return true;
                }
            }

            return false;
        }

        if (value is SlotListNode slots)
        {
            foreach (SlotEntry entry in slots.Entries)
            {
                if (ContainsDrop(entry.Value, property: null, schema))
                {
                    return true;
                }
            }

            return false;
        }

        if (value is SequenceNode sequence)
        {
            foreach (TreeValue item in sequence.Items)
            {
                if (ContainsDrop(item, property: null, schema))
                {
                    return true;
                }
            }

            return false;
        }

        if (value is ListNode list)
        {
            foreach (TreeValue item in list.Items)
            {
                if (ContainsDrop(item, property: null, schema))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static void Walk(TreeValue value, SchemaProperty? property, FormatSchema schema)
    {
        if (value is ObjectNode child)
        {
            string? className = property?.Codec is FixedObjectCodec fixedObject ? fixedObject.ClassName : child.ClassName;
            if (className is not null && schema.Find(className) is SchemaClass nested)
            {
                Omit(child, classValue: nested, schema);
            }
            else if (child.ClassName is not null && schema.Find(child.ClassName) is SchemaClass created)
            {
                Omit(child, classValue: created, schema);
            }

            return;
        }

        if (value is ChildListNode children)
        {
            foreach (ObjectNode item in children.Children)
            {
                Walk(item, property: null, schema);
            }

            return;
        }

        if (value is SlotListNode slots)
        {
            foreach (SlotEntry entry in slots.Entries)
            {
                Walk(entry.Value, property: null, schema);
            }

            return;
        }

        if (value is SequenceNode sequence)
        {
            foreach (TreeValue item in sequence.Items)
            {
                Walk(item, property: null, schema);
            }

            return;
        }

        if (value is ListNode list)
        {
            foreach (TreeValue item in list.Items)
            {
                Walk(item, property: null, schema);
            }
        }
    }
}
