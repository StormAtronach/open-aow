using Aow.Formats.Json;
using Aow.Formats.Original;
using Aow.Formats.Schema;
using Aow.Formats.Tree;
using Aow.Rtl;

namespace Aow.Formats.Mapping;

/// <summary>
/// A stored value that repeats what the rest of the document says. The document leaves it out. The
/// load computes it, and the export writes the computed value. Each rule is the one place that
/// computes its value. A document that states such a member is refused, so the two cannot differ.
/// An original file whose stored value is another one is refused too. A game that is saved gets the
/// computed value, and the log says so.
/// </summary>
internal abstract class ComputedRule
{
    internal static ComputedRule? Parse(JsonValue? source, string path)
        => source is null ? null : (source as JsonString)?.Value switch
        {
            "ability-count" => new AbilityCountRule(),
            "ability-data-ids" => new AbilityDataIdsRule(),
            "army-cell" => new ArmyCellRule(),
            "cell-x" => new CellRule(static cell => cell.X),
            "cell-y" => new CellRule(static cell => cell.Y),
            "child-count" => new ChildCountRule(),
            "city-count" => new CityCountRule(),
            "enchanted-unit" => new EnchantedUnitRule(),
            "enchantment-slot" => new EnchantmentSlotRule(),
            "hero-control" => new HeroControlRule(),
            "map-size" => new MapSizeRule(),
            "position" => new PositionRule(),
            "slot" => new SlotRule(),
            "unit-player" => new UnitPlayerRule(),
            _ => throw new InvalidOperationException($"{path} has an unknown computed rule."),
        };

    /// <summary>What gives the value, as the subject of a sentence.</summary>
    internal abstract string Source { get; }

    /// <summary>
    /// Whether the rule gives the value of a member of the object that stands at
    /// <paramref name="site"/>. A member of an object that stands elsewhere is an ordinary member.
    /// </summary>
    internal virtual bool AppliesTo(DocumentSite site) => true;

    /// <summary>The value of the member that stands at <paramref name="at"/>, in its document form.</summary>
    private protected abstract JsonValue Compute(DocumentSite at);

    /// <summary>
    /// Whether a stored value that differs is residue. That holds only for a difference that the
    /// game does not see: a document without it loads as the same game.
    /// </summary>
    private protected virtual bool IsResidue(JsonValue stored, JsonValue computed) => false;

    /// <summary>
    /// Whether a document states this value because the rest of the object does not give it. Such a
    /// value is no copy.
    /// </summary>
    internal virtual bool IsOwnValue(JsonValue stated, JsonObject document) => false;

    /// <summary>
    /// Checks the stored value of a member and writes to the residue what the rule does not give.
    /// The result is the value that the document states, or null.
    /// </summary>
    internal virtual JsonValue? Write(TreeValue? value, Residue residue, DocumentSite at)
    {
        SchemaProperty property = at.Property!;
        JsonValue defaultValue = Default(at);
        JsonValue stored = value is null ? defaultValue : property.Codec.WriteTree(value, site: at) ?? defaultValue;
        JsonValue computed = Compute(at);
        if (!JsonComparison.Same(stored, computed))
        {
            if (IsResidue(stored, computed))
            {
                residue.Add(property.Name, stored);
            }
            else
            {
                Contradict(at, stored: JsonWriter.ToMinimalText(stored), computed: JsonWriter.ToMinimalText(computed));
            }

            return null;
        }

        bool isDefault = JsonComparison.Same(stored, defaultValue);
        if (value is null)
        {
            if (isDefault && property.StoresDefault(at))
            {
                residue.AddAbsent(property.Name);
            }
        }
        else if (property.Codec.WriteResidue(value, site: at) is { } original)
        {
            residue.Add(property.Name, original);
        }
        else if (isDefault && !property.StoresDefault(at))
        {
            residue.Add(property.Name, stored);
        }

        return null;
    }

    /// <summary>The value of a member that the document leaves out.</summary>
    internal virtual TreeValue? Read(StoredResidue residue, DocumentSite at)
    {
        SchemaProperty property = at.Property!;
        JsonValue value = Compute(at);
        if (at.Original is { } original && IsResidue(original, computed: value))
        {
            value = original;
        }

        bool isLeftOut = JsonComparison.Same(value, Default(at)) && (property.StoresDefault(at) ? residue.IsAbsent(property.Name) : at.Original is null);
        return isLeftOut ? null : property.Codec.ReadTree(value, site: at);
    }

    /// <summary>
    /// The stored value is not the one that the rest of the object gives. A file is refused. The
    /// save of a game goes on with the computed value, because a player loses more by a game that
    /// cannot be saved than by a copy that is right again.
    /// </summary>
    private protected void Contradict(DocumentSite at, string stored, string computed)
    {
        string message = $"{at.Property} is {stored}, and {Source} gives {computed}.";
        if (!at.Context.RepairsCopies)
        {
            throw at.Fail(Codes.Computed, message, value: stored, constraint: computed);
        }

        HostLog.Warning(RtlHost.Logger, text: $"The save writes another value than the game holds. {at.Path}: {message}");
    }

    private static JsonValue Default(DocumentSite at)
        => at.OwnerClass!.DefaultOf(at.Property!, site: at) ?? throw new InvalidOperationException($"{at.Property} has no default.");

    private protected static JsonInteger Number(ObjectNode? node, string name)
        => new(node?.Find(name) is IntegerNode number ? number.Value : 0);
}

/// <summary>The x or the y of a map object is the one of the cell that holds it.</summary>
internal sealed class CellRule(Func<(int X, int Y), int> part) : ComputedRule
{
    internal override string Source => "the cell that holds the object";

    internal override bool AppliesTo(DocumentSite site) => site.Holder?.Cell is not null;

    private protected override JsonValue Compute(DocumentSite at) => new JsonInteger(part(at.Holder!.Holder!.Cell!.Value));
}

/// <summary>
/// The place of an army that stands on the map is its cell. An army in column 0 has no place in
/// the original once the game activated it (<c>Army.Activate</c>), and each load does the same
/// again. So -1, -1, -1 is residue there.
/// </summary>
internal sealed class ArmyCellRule : ComputedRule
{
    private static readonly (int X, int Y, int Level) s_none = (-1, -1, -1);

    internal override string Source => "the cell that holds the army";

    internal override bool AppliesTo(DocumentSite site) => site.IsHeldBy("ArmyHexSprite") && site.Holder?.Holder?.Cell is not null;

    private protected override JsonValue Compute(DocumentSite at)
    {
        (int x, int y, int level) = Cell(at);
        return PlaceText.Write(x, y, level, holderLevel: at.Level)!;
    }

    internal override JsonValue? Write(TreeValue? value, Residue residue, DocumentSite at)
    {
        (int X, int Y, int Level) stored = CoordinateCodec.Parts(value as RecordNode);
        JsonValue? written = value is null ? null : at.Property!.Codec.WriteTree(value, site: at);
        if (stored == Cell(at))
        {
            if (value is RecordNode node && CoordinateCodec.HoldsZero(node))
            {
                residue.Add(at.Property!.Name, written!);
            }
        }
        else if (stored == s_none && Cell(at).X == 0)
        {
            residue.Add(at.Property!.Name, written!);
        }
        else
        {
            Contradict(at, stored: written is null ? "the corner of the map" : JsonWriter.ToMinimalText(written), computed: JsonWriter.ToMinimalText(Compute(at)));
        }

        return null;
    }

    internal override TreeValue? Read(StoredResidue residue, DocumentSite at)
    {
        TreeValue? original = at.Original is null ? null : at.Property!.Codec.ReadTree(at.Original, site: at);
        return original is not null && CoordinateCodec.Parts(original as RecordNode) == s_none && Cell(at).X == 0
            ? original
            : at.Property!.Place!.Read(Compute(at), original: at.Original, site: at);
    }

    private static (int X, int Y, int Level) Cell(DocumentSite at)
    {
        (int x, int y) = at.Holder!.Holder!.Holder!.Cell!.Value;
        return (x, y, at.Level ?? 0);
    }
}

/// <summary>The number of a player, a race or a map level is its position in its list.</summary>
internal sealed class PositionRule : ComputedRule
{
    internal override string Source => "the position in the list";

    internal override bool AppliesTo(DocumentSite site) => site.Position is not null;

    private protected override JsonValue Compute(DocumentSite at) => new JsonInteger(at.Holder!.Position!.Value);
}

/// <summary>The width and the height of a map level are those of its map.</summary>
internal sealed class MapSizeRule : ComputedRule
{
    internal override string Source => "the map that holds the level";

    internal override bool AppliesTo(DocumentSite site) => site.IsHeldBy("MapContainer");

    private protected override JsonValue Compute(DocumentSite at) => Number(at.Holder!.Parent, at.Property!.Name);
}

/// <summary>The number of levels of a map is the length of its list.</summary>
internal sealed class ChildCountRule : ComputedRule
{
    internal override string Source => "the length of the list";

    private protected override JsonValue Compute(DocumentSite at) => new JsonInteger(TreeChildren.Of(at.Parent!, classValue: at.OwnerClass!).Count);
}

/// <summary>The number of cities is counted over the cells of the map.</summary>
internal sealed class CityCountRule : ComputedRule
{
    internal override string Source => "the number of cities on the map";

    internal override bool AppliesTo(DocumentSite site) => site.IsHeldBy("StrategicMap");

    private protected override JsonValue Compute(DocumentSite at)
    {
        SchemaClass city = at.Schema.Get("City");
        IEnumerable<ObjectNode> levels = Objects(at.Holder!.Parent!, classValue: at.Holder.OwnerClass!).SelectMany(map => Objects(map, classValue: at.Schema.Get(map.ClassName!)));
        return new JsonInteger(levels.SelectMany(static level => (level.Find("Fields") as GridNode)?.Fields ?? [])
            .SelectMany(static cell => (cell.Find("HexSpriteList") as SequenceNode)?.Items ?? [])
            .Count(item => item is ObjectNode { ClassName: string name } && at.Schema.Get(name).InheritsFrom(city)));
    }

    private static IEnumerable<ObjectNode> Objects(ObjectNode node, SchemaClass classValue)
        => TreeChildren.Of(node, classValue);
}

/// <summary>The hero control that the original stores a second time.</summary>
internal sealed class HeroControlRule : ComputedRule
{
    private const string Copied = "HeroControl";

    internal override string Source => Copied;

    private protected override JsonValue Compute(DocumentSite at) => throw new InvalidOperationException("The copy of the hero control has no document form.");

    internal override JsonValue? Write(TreeValue? value, Residue residue, DocumentSite at)
    {
        TreeValue? copied = at.Parent!.Find(Copied);
        if (value is null)
        {
            residue.AddAbsent(at.Property!.Name);
        }
        else if (copied?.ValueEquals(value) != true)
        {
            Contradict(at, stored: "another list of heroes", computed: "its own");
        }

        return null;
    }

    internal override TreeValue? Read(StoredResidue residue, DocumentSite at)
        => residue.IsAbsent(at.Property!.Name) ? null : at.Parent!.Find(Copied);
}

/// <summary>
/// The player of a unit is the player of its army, and the player of a leader setup is the player
/// of the map that holds it. A unit that stands elsewhere has a player of its own.
/// </summary>
internal sealed class UnitPlayerRule : ComputedRule
{
    internal override string Source => "the army or the player that holds the unit";

    internal override bool AppliesTo(DocumentSite site) => InArmy(site) || (site.Property?.Name == "LeaderSetup" && site.IsHeldBy("Player") && site.Holder?.Position is not null);

    private protected override JsonValue Compute(DocumentSite at) => Number(at.Holder!.Parent, name: InArmy(at.Holder) ? "Player" : "PlayerIndex");

    private static bool InArmy(DocumentSite site) => site.Property?.IsChildrenPhase == true && site.IsHeldBy("Army");
}

/// <summary>The abilities that have data are the slots of the data, in their order.</summary>
internal sealed class AbilityDataIdsRule : ComputedRule
{
    internal override string Source => "the ability data";

    private protected override JsonValue Compute(DocumentSite at)
    {
        JsonArray ids = new();
        ids.Items.AddRange(((at.Parent!.Find("AbilityData") as SlotListNode)?.Entries ?? []).Select(static entry => new JsonInteger(entry.Slot)));
        return ids;
    }
}

/// <summary>
/// The length of the bit list of the abilities is the highest ability plus one. The original
/// keeps a longer list, and nothing in the game tells a longer list from a short one, so a higher
/// count is residue. A lower count is state and the document states it. The bits past it are no
/// abilities, and they are again once the list grows inside its last byte.
/// </summary>
internal sealed class AbilityCountRule : ComputedRule
{
    private const string Bits = "AbilityBits";

    internal override string Source => "the highest ability";

    internal override bool IsOwnValue(JsonValue stated, JsonObject document)
        => stated is JsonInteger { Value: >= 0 } count && document[Bits] is JsonArray { Items: [.., JsonInteger last] } && last.Value >= count.Value;

    internal override JsonValue? Write(TreeValue? value, Residue residue, DocumentSite at)
        => value is IntegerNode count && Compute(at) is JsonInteger shortest && count.Value < shortest.Value ? new JsonInteger(count.Value) : base.Write(value, residue, at);

    internal override TreeValue? Read(StoredResidue residue, DocumentSite at)
        => at.Owner?[at.Property!.Name] is { } stated ? at.Property.Codec.ReadTree(stated, site: at) : base.Read(residue, at);

    private protected override JsonValue Compute(DocumentSite at)
        => new JsonInteger(at.Parent!.Find(Bits) is BitArrayNode { Indices: [.., int last] } ? last + 1 : 0);

    private protected override bool IsResidue(JsonValue stored, JsonValue computed) => stored is JsonInteger { Value: var count } && computed is JsonInteger { Value: var shortest } && count > shortest;
}

/// <summary>The ability of ability data is the slot of the data.</summary>
internal sealed class SlotRule : ComputedRule
{
    internal override string Source => "the Ability of the data";

    internal override bool AppliesTo(DocumentSite site) => site.Property?.Name == "AbilityData" && site.Position is not null;

    private protected override JsonValue Compute(DocumentSite at) => new JsonInteger(at.Parent!.Slot!.Value);
}

/// <summary>The ability of the enchantment of a unit is the slot of the data that holds it.</summary>
internal sealed class EnchantmentSlotRule : ComputedRule
{
    internal override string Source => "the Ability of the data around the enchantment";

    internal override bool AppliesTo(DocumentSite site) => site.Parent?.Slot is not null && site.IsHeldBy("AbilityData");

    private protected override JsonValue Compute(DocumentSite at) => new JsonInteger(at.Holder!.Parent!.Slot!.Value);
}

/// <summary>The unit of the enchantment of a unit is the unit around it.</summary>
internal sealed class EnchantedUnitRule : ComputedRule
{
    internal override string Source => "the unit around the enchantment";

    internal override bool AppliesTo(DocumentSite site) => site.Nearest("Troop") is not null;

    private protected override JsonValue Compute(DocumentSite at)
        => at.Holder!.Nearest("Troop")!.Find("UnitId") is IntegerNode number ? new JsonInteger(number.Value) : new JsonInteger(-1);
}

/// <summary>The stored children of a tree object.</summary>
internal static class TreeChildren
{
    internal static IReadOnlyList<ObjectNode> Of(ObjectNode node, SchemaClass classValue)
        => classValue.Properties.FirstOrDefault(static property => property.IsChildrenPhase) is { } children && node.Find(children.Name) is ChildListNode list ? list.Children : [];
}
