// Translated from AoWE.pas.
using Aow.Engine.Buffers;
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;

using Aow.Game.Session;

using Aow.Game.Units;

using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Rtl;

namespace Aow.Game.AI.Groups;

// { TDamageStrengths is shared with TDefenseRequirements in intf_P1_01.inc. }
// defenders, selected defense location
public sealed class GroupDefenseSelector : IDisposable
{
    // AIGroup.pas:1640
    public GroupDefenseSelector(EngineObject creator)
    {
        Creator = creator;
        Defenders = new UnitUserList(null) { Holder = Creator.CreationHolder() };
    }

    // The node that created this selector. It and the nodes it creates reach the engine through it.
    public EngineObject Creator { get; }

    public UnitUserList Defenders { get; }

    public MapCoordinate DefenseLocation { get; private set; }

    // AIGroup.pas:1646
    public void Dispose() => Defenders.Dispose();

    // AIGroup.pas:1652
    public bool GetDefenders(PlayerId? player, int x, int y, int mapLevel, UnitUserList units)
    {
        bool result = false;
        MapCoordinate location = new((sbyte)x, (sbyte)y, (sbyte)mapLevel);
        DefensePriority priority = (DefensePriority)Creator.GetEngine().StrategicMap.MapContainer.GetField(x, y, mapLevel).GetDefensePriority();
        Player? defendingPlayer = Creator.GetEngine().StrategicMap.Players.GetPlayers(player);
        for (int i = defendingPlayer.AIGroups.Count - 1; i >= 0; i--)
        {
            AIGroup group = defendingPlayer.AIGroups.GetGroups(i);
            if (group.DefendLocation(location, priority))
            {
                _ = units.AddUnits(group.Units);
                result = true;
            }
        }

        return result;
    }

    // AIGroup.pas:1676
    public bool EnoughStrength(ReadOnlySpan<int> strengths)
    {
        bool result = default;
        for (int damageTypeOrdinal = (int)DamageType.Fire; damageTypeOrdinal <= (int)DamageType.NonSpecific; damageTypeOrdinal++)
        {
            DamageType damageType = (DamageType)damageTypeOrdinal;
            result = strengths[(int)damageType] <= 0;
            if (!result)
            {
                break;
            }
        }

        return result;
    }

    // AIGroup.pas:1687
    public bool UsefulUnit(Troop troop, ReadOnlySpan<int> strengths)
    {
        bool result = default;
        for (int damageTypeOrdinal = (int)DamageType.Fire; damageTypeOrdinal <= (int)DamageType.NonSpecific; damageTypeOrdinal++)
        {
            DamageType damageType = (DamageType)damageTypeOrdinal;
            result = strengths[(int)damageType] > 0 && troop.GetStrength(damageType) > 0;
            if (result)
            {
                break;
            }
        }

        return result;
    }

    // AIGroup.pas:1699
    public void UpdateDefenseLocation(MapField mapField)
    {
        if (DefenseLocation == MapCoordinate.None || mapField.FindOwnedHexSprite(typeof(Structure)) is not null)
        {
            MapCoordinate mapCoordinate = mapField.MapCoordinate;
            DefenseLocation = mapCoordinate;
        }
    }

    // AIGroup.pas:1728
    public bool Execute(AIGroup group, int x, int y, int mapLevel, UnitUserList? units)
    {
        DefenseRequirements strengths = default;
        Defenders.Clear();
        MapLevel level = Creator.GetEngine().StrategicMap.MapContainer.GetMapLevel(mapLevel);
        DefenseLocation = MapCoordinate.None;
        UnitUserList candidates = new(null)
        {
            Holder = Creator.CreationHolder()
        };
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, x, y, radius: 0);
        int index;
        while (walk.Radius <= 1 && Defenders.Count != group.Units.Count)
        {
            // The original reads a field off the map beside an edge (deviations.md section 129).
            MapField? mapField = walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height
                ? level.GetField(walk.X, walk.Y)
                : null;
            if (mapField is not null && mapField.GetPlayer() == group.Player)
            {
                candidates.Clear();
                mapField.GetDefenseRequirements(group.Player, requirements: out strengths);
                Array10<int> openedStrengths = strengths.DamageStrengths;
                if (!EnoughStrength(openedStrengths))
                {
                    UpdateDefenseLocation(mapField);
                    _ = GetDefenders(group.Player, walk.X.TruncateToSByte(), walk.Y.TruncateToSByte(), mapLevel, units: candidates);
                    candidates.SortChildren<Troop>((firstTroop, secondTroop) => CompareDefenseUnits(firstTroop, secondTroop, sortedGroupId: group.GroupId, listedUnits: units));
                    index = 0;
                    Troop? troop;
                    DamageType damageType;
                    while (candidates.Count != index && candidates.GetUnit(index).GroupId != group.GroupId)
                    {
                        troop = candidates.GetUnit(index);
                        for (int damageTypeOrdinal = (int)DamageType.Fire; damageTypeOrdinal <= (int)DamageType.NonSpecific; damageTypeOrdinal++)
                        {
                            damageType = (DamageType)damageTypeOrdinal;
                            int strength = troop.GetStrength(damageType);
                            Array10<int> damageStrengths = strengths.DamageStrengths;
                            damageStrengths[(int)damageType] -= strength;
                            strengths.DamageStrengths = damageStrengths;
                        }

                        index += 1;
                    }

                    int start = index;
                    index = 0;
                    int last = Defenders.Count - 1;
                    for (; index <= last; index += 1)
                    {
                        troop = Defenders.GetUnit(index);
                        for (int damageTypeOrdinal = (int)DamageType.Fire; damageTypeOrdinal <= (int)DamageType.NonSpecific; damageTypeOrdinal++)
                        {
                            damageType = (DamageType)damageTypeOrdinal;
                            int strength = troop.GetStrength(damageType);
                            Array10<int> damageStrengths = strengths.DamageStrengths;
                            damageStrengths[(int)damageType] -= strength;
                            strengths.DamageStrengths = damageStrengths;
                        }
                    }

                    index = start;
                    while (true)
                    {
                        Array10<int> required = strengths.DamageStrengths;
                        if (EnoughStrength(required) || candidates.Count <= index || candidates.GetUnit(index).GroupId != group.GroupId)
                        {
                            break;
                        }

                        troop = candidates.GetUnit(index);
                        if (Defenders.IndexOfChild(troop) == -1 && UsefulUnit(troop, strengths: required))
                        {
                            _ = Defenders.AddUnit(troop);
                            for (int damageTypeOrdinal = (int)DamageType.Fire; damageTypeOrdinal <= (int)DamageType.NonSpecific; damageTypeOrdinal++)
                            {
                                damageType = (DamageType)damageTypeOrdinal;
                                int strength = troop.GetStrength(damageType);
                                Array10<int> damageStrengths = strengths.DamageStrengths;
                                damageStrengths[(int)damageType] -= strength;
                                strengths.DamageStrengths = damageStrengths;
                            }
                        }

                        index += 1;
                    }
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        candidates.Dispose();
        bool result;
        if (units is not null)
        {
            // GetUnit(i) is the enumerated troop while i is in range. IndexOf reads the defender list.
            // FindLastIndex keeps the backward walk. The defender list is state, so the predicate allocates nothing.
            result = units.FindLastIndex(Defenders, match: static (defenders, unit) => defenders.IndexOf(unit) != -1) < 0;
        }
        else
        {
            result = Defenders.Count == 0;
        }

        Creator.GetEngine().StrategicMap.AIExecutor.UseProcessTime(30);
        return result;
    }

    // The order the selection of one group takes. Among the units of that group a listed unit comes after
    // one that is not listed.
    private static int CompareDefenseUnits(Troop firstTroop, Troop secondTroop, int sortedGroupId, UnitUserList? listedUnits)
    {
        // GetDefenders lists only units of AI groups.
        int comparison = firstTroop.Group!.RecruitmentPriority - secondTroop.Group!.RecruitmentPriority;
        if (comparison == 0)
        {
            comparison = firstTroop.GroupId - secondTroop.GroupId;
            if (comparison == 0 && firstTroop.GroupId == sortedGroupId)
            {
                if (listedUnits is not null)
                {
                    bool isFirstListed = listedUnits.IndexOfChild(firstTroop) != -1;
                    bool isSecondListed = listedUnits.IndexOfChild(secondTroop) != -1;
                    if (isFirstListed && !isSecondListed)
                    {
                        comparison = 1;
                    }
                    else if (isSecondListed && !isFirstListed)
                    {
                        comparison = -1;
                    }
                }
                if (comparison == 0)
                {
                    comparison = firstTroop.GetStrengthMax(AbilityRules.AllDamageTypes) - secondTroop.GetStrengthMax(AbilityRules.AllDamageTypes);
                }
            }
        }
        return comparison;
    }
}
