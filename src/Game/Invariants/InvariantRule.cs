using System.Globalization;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;

namespace Aow.Game.Invariants;

/// <summary>
/// One invariant of the game state, checked after every turn and, when it is cheap, after every
/// executed token event (issue 404). A rule only reads the state. It never mutates game objects,
/// draws from RandSeed or takes the first identity hash of any object on the game thread (issue
/// 417). The oracle neutrality check verifies that headless runs with the checker on and off
/// produce byte-equal saves and random traces.
/// </summary>
public abstract class InvariantRule
{
    /// <summary>The name a violation carries, in lower case words joined by hyphens.</summary>
    public abstract string Name { get; }

    /// <summary>
    /// True for a rule cheap enough to run after every executed token event. Its cost grows with
    /// the number of units, armies or structures, never with the size of the map.
    /// </summary>
    public virtual bool IsCheap => false;

    /// <summary>The violations of this rule in the world, none when the world keeps it.</summary>
    public abstract IEnumerable<InvariantViolation> Check(InvariantWorld world);

    /// <summary>A violation of this rule under a stable identity key, by the subject on the world's day.</summary>
    protected InvariantViolation Violation(InvariantWorld world, string key, object? subject, string message)
        => new(Rule: Name, Key: $"{Name}:{key}", Day: world.Day, Subject: subject?.ToString() ?? "(none)", Message: message);

    /// <summary>The first troop's unit id in an army, or -1 if the army is disposed, empty or holds a non-troop first child.</summary>
    protected static int FirstUnitId(Army army)
        => army.IsDisposed || army.Count <= 0 ? -1 : army.GetChild(0) is Troop first ? first.UnitId : -1;

    /// <summary>
    /// A stable deduplication key component for an army, built from its site, first unit id, field
    /// or coordinate so distinct armies stay separate and a moving army keeps one key.
    /// </summary>
    protected static string ArmyKeyPart(Army army, Structure? site = null, MapField? field = null, int? listSlot = null, int? listIndex = null)
    {
        if (site is not null)
        {
            return string.Create(CultureInfo.InvariantCulture, handler: $"site:{site.StructureId}:{(army is PrisonersArmy ? "prisoners" : "defenders")}");
        }

        int firstUnitId = FirstUnitId(army);
        return firstUnitId >= 0
            ? string.Create(CultureInfo.InvariantCulture, handler: $"army:u{firstUnitId}")
            : field is not null
                ? string.Create(CultureInfo.InvariantCulture, handler: $"army:f{field.HexX},{field.HexY},{field.HexLevel}")
                : army.Location != MapCoordinate.None
                    ? string.Create(CultureInfo.InvariantCulture, handler: $"army:l{army.Location.X},{army.Location.Y},{army.Location.MapLevel}")
                    : listSlot is int slot && listIndex is int index
                        ? string.Create(CultureInfo.InvariantCulture, handler: $"army:p{slot}:i{index}")
                        : string.Create(CultureInfo.InvariantCulture, handler: $"army:p{PlayerIdExtensions.ToOriginal(army.Player)}");
    }

    /// <summary>
    /// An army as a violation names it, with its location when placed or its first unit id when
    /// off-map so distinct armies of one player stay separate.
    /// </summary>
    protected static string Describe(Army army)
    {
        if (army.Location != MapCoordinate.None)
        {
            return $"{army} at {Describe(army.Location)}";
        }

        int firstUnitId = FirstUnitId(army);
        return firstUnitId >= 0
            ? string.Create(CultureInfo.InvariantCulture, handler: $"{army} unit #{firstUnitId}")
            : $"{army} at {Describe(army.Location)}";
    }

    /// <summary>A player id as a violation names it: its slot, or none.</summary>
    protected static string Describe(PlayerId? player) => player?.ToString() ?? "none";

    /// <summary>A map coordinate as a violation names it.</summary>
    protected static string Describe(MapCoordinate location) => $"{location.X},{location.Y} L{location.MapLevel}";
}
