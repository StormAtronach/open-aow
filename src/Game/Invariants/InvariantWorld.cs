using Aow.Engine.Nodes;
using Aow.Game.AI.Groups;
using Aow.Game.Draw;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using Aow.Rtl.Host;

namespace Aow.Game.Invariants;

/// <summary>
/// The parts of a game the invariant rules read (issue 404). A running game takes them from its
/// strategic map. A rule test builds a small world by hand.
/// </summary>
public sealed class InvariantWorld
{
    /// <summary>The day of the game.</summary>
    public required int Day { get; init; }

    /// <summary>The players in their slots. Slot 0 is the independent player.</summary>
    public required IReadOnlyList<Player> Players { get; init; }

    /// <summary>The registry of the activated units and heroes, by id.</summary>
    public UnitControl? UnitControl { get; init; }

    /// <summary>The registry of the heroes, including unrecruited and dead heroes.</summary>
    public HeroControl? HeroControl { get; init; }

    /// <summary>The registry of the structures, by id.</summary>
    public StructureControl? StructureControl { get; init; }

    /// <summary>The AI group manager, when the world comes from a map.</summary>
    public AIGroupManager? GroupManager { get; init; }

    /// <summary>The AI groups of every player.</summary>
    public IReadOnlyList<AIGroup> Groups { get; init; } = [];

    /// <summary>The order in which the players take their turns, by player slot.</summary>
    public IReadOnlyList<byte> TurnOrder { get; init; } = [];

    /// <summary>Every field of every map level.</summary>
    public IEnumerable<MapField> Fields { get; init; } = [];

    /// <summary>
    /// Whether the rules apply the original-bug waivers of <c>deviations.md</c>. Defaults to
    /// <see cref="GateSwitches.EmulateOriginalBugs"/>.
    /// </summary>
    public bool EmulateOriginalBugs { get; init; } = GateSwitches.EmulateOriginalBugs;

    private List<(MapField Field, ArmyHexSprite Sprite)>? _armySprites;
    private List<(MapField Field, ArmyHexSprite Sprite)>? _unownedArmySprites;

    /// <summary>The army sprites each field owns, with that field.</summary>
    public IReadOnlyList<(MapField Field, ArmyHexSprite Sprite)> ArmySprites
    {
        get
        {
            EnsureArmySprites();
            return _armySprites!;
        }
    }

    /// <summary>
    /// The army sprites in a field's sprite list whose owner is not that field. Normal draw-overlap
    /// entries from <see cref="HexSprite.Connect"/> land here with their home field as owner, and
    /// mis-owned sprites are caught by <see cref="Rules.ArmyLocationRule"/>.
    /// </summary>
    public IReadOnlyList<(MapField Field, ArmyHexSprite Sprite)> UnownedArmySprites
    {
        get
        {
            EnsureArmySprites();
            return _unownedArmySprites!;
        }
    }

    /// <summary>The defenders and prisoners armies held by registered exploration sites and dungeons.</summary>
    public IReadOnlyList<(Structure Site, Army Army)> SiteArmies => field ??= CollectSiteArmies();

    /// <summary>The world of a running game. When <paramref name="isFullCheck"/> is set, the shared army-sprite and site-army lists are built up front.</summary>
    public static InvariantWorld Of(StrategicMap map, bool? emulateOriginalBugs = null, bool isFullCheck = false)
    {
        InvariantWorld world = new()
        {
            Day = map.Day,
            Players = CollectPlayers(map.Players),
            UnitControl = map.UnitControl,
            HeroControl = map.HeroControl,
            StructureControl = map.StructureControl,
            GroupManager = map.AIGroupManager,
            Groups = CollectGroups(map.AIGroupManager),
            TurnOrder = [.. map.TurnOrder],
            Fields = FieldsOf(map.MapContainer),
            EmulateOriginalBugs = emulateOriginalBugs ?? GateSwitches.EmulateOriginalBugs,
        };
        if (isFullCheck)
        {
            world.BuildSharedLists();
        }

        return world;
    }

    internal void BuildSharedLists()
    {
        EnsureArmySprites();
        _ = SiteArmies;
    }

    private static List<Player> CollectPlayers(PlayerCollection? players)
    {
        List<Player> result = [];
        if (players is null)
        {
            return result;
        }

        int count = players.GetCount();
        for (int i = 0; i < count; i++)
        {
            if (players.GetChild(i) is Player player)
            {
                result.Add(player);
            }
        }

        return result;
    }

    private static List<AIGroup> CollectGroups(AIGroupManager? manager)
    {
        List<AIGroup> result = [];
        if (manager is null)
        {
            return result;
        }

        int count = manager.GetCount();
        for (int i = 0; i < count; i++)
        {
            if (manager.GetChild(i) is AIGroup group)
            {
                result.Add(group);
            }
        }

        return result;
    }

    private void EnsureArmySprites()
    {
        if (_armySprites is not null)
        {
            return;
        }

        List<(MapField Field, ArmyHexSprite Sprite)> owned = [];
        List<(MapField Field, ArmyHexSprite Sprite)> unowned = [];
        foreach (MapField mapField in Fields)
        {
            int limit = Math.Clamp(mapField.Count, min: 0, max: mapField.HexSpriteList.Length);
            for (int i = 0; i < limit; i++)
            {
                if (mapField.HexSpriteList[i] is ArmyHexSprite sprite)
                {
                    if (ReferenceEquals(sprite.Owner, mapField))
                    {
                        owned.Add((mapField, sprite));
                    }
                    else
                    {
                        unowned.Add((mapField, sprite));
                    }
                }
            }
        }

        _armySprites = owned;
        _unownedArmySprites = unowned;
    }

    private List<(Structure Site, Army Army)> CollectSiteArmies()
    {
        List<(Structure Site, Army Army)> result = [];
        if (StructureControl is not StructureControl structures)
        {
            return result;
        }

        for (int i = 0; i < structures.GetCount(); i++)
        {
            EngineObject? child = structures.GetRawChild(i);
            if (child is ExplorationSite site)
            {
                result.Add((site, site.GetDefenders()));
            }

            if (child is Dungeon dungeon)
            {
                result.Add((dungeon, dungeon.Prisoners));
            }
        }

        return result;
    }

    private static IEnumerable<MapField> FieldsOf(MapContainer? container)
    {
        if (container is null)
        {
            yield break;
        }

        for (int level = 0; level < container.Count; level++)
        {
            if (container.GetChild(level) is not MapLevel mapLevel)
            {
                continue;
            }

            for (int y = 0; y < mapLevel.Height; y++)
            {
                for (int x = 0; x < mapLevel.Width; x++)
                {
                    yield return mapLevel.GetField(x, y);
                }
            }
        }
    }
}
