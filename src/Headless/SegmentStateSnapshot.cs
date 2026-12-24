using System.Globalization;
using Aow.Formats.Json;
using Aow.Game.AI.Groups;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using Aow.Rtl;

namespace Aow.Headless;

/// <summary>
/// Boundary snapshot of the game state a segment recording and a segment resume both read.
/// Each field has one game moment, and both sides read that field at that moment.
/// Groups, structure order, hero order, detached leaders, enchantment order, hero-control
/// slots, unit-control order, attack-player bit counts, seat controls, per-level fog counts,
/// per-player power-source counts, per-player army and group membership, raw troop caches and morale,
/// budget inputs, production controls and army relations are read when
/// <c>NewDay</c> has returned and a load has applied its stored members, and before the day's
/// <c>NewTurn</c>. <c>NewTurn</c> clears group <c>Done</c> and <c>Split</c> and draws from
/// <c>StrategicMap.Random</c>. <c>seatedPlayer</c> and <c>viewRect</c> are read at that same
/// <c>NewDay</c> return. On day 1 the seat is still the map constructor seat and the viewer
/// has no size yet, because seating and <c>PlaceScene</c> run after <c>NewDay</c>. On a later
/// day the seat is the one the previous seating left and the viewer already has its scene.
/// A load does not store the seat. On a later day the resume writes the
/// <c>LocalHumanPlayers</c> seat, the same rule the previous seating used, before this capture
/// and without moving the view. <c>ResumeAfterNewDay</c> then seats that player again and
/// starts the turn. The tables are integer-keyed arrays so capture adds no identity hash on
/// the game thread.
/// </summary>
internal sealed class SegmentStateSnapshot
{
    public required int SeatedPlayer { get; init; }

    public required int[] ViewRect { get; init; }

    public required List<GroupSnapshot> Groups { get; init; }

    public required Dictionary<int, List<int[]>> StructuresBySeat { get; init; }

    public required Dictionary<int, int[]> HeroesBySeat { get; init; }

    public required List<int[]> DetachedLeaders { get; init; }

    public required Dictionary<int, int[]> EnchantmentsBySeat { get; init; }

    public required List<int[]> HeroControlSlots { get; init; }

    public required int[] UnitControlOrder { get; init; }

    public required Dictionary<int, int> AttackPlayersBitCounts { get; init; }

    public required Dictionary<int, SeatControlSnapshot> SeatControls { get; init; }

    public required int[] FogNonZeroByLevel { get; init; }

    public required Dictionary<int, int> PowerSourceCountsBySeat { get; init; }

    public required Dictionary<int, int[]> ArmiesBySeat { get; init; }

    public required Dictionary<int, int[]> AIGroupsBySeat { get; init; }

    public required List<int[]> TroopStates { get; init; }

    public required Dictionary<int, int[]> BudgetInputsBySeat { get; init; }

    public required Dictionary<int, List<int[]>> ProductionStatesBySeat { get; init; }

    public required Dictionary<int, int[]> ArmyRelationsBySeat { get; init; }

    public static SegmentStateSnapshot Capture(StrategicMap map)
    {
        List<GroupSnapshot> groups = [];
        if (map.AIGroupManager is { } groupManager)
        {
            for (int i = 0; i < groupManager.Groups.Count; i++)
            {
                AIGroup group = groupManager.Groups[i];
                int[] unitIds = new int[group.Units.Count];
                for (int unitIndex = 0; unitIndex < group.Units.Count; unitIndex++)
                {
                    unitIds[unitIndex] = group.Units[unitIndex].UnitId;
                }

                groups.Add(new GroupSnapshot(
                    groupId: group.GroupId,
                    seat: PlayerIdExtensions.ToOriginal(group.Player),
                    className: NameTable.Stored(group.GetType()),
                    status: (int)group.Status,
                    unitIds: unitIds,
                    leaderId: group.LeaderId));
            }
        }

        Dictionary<int, List<int[]>> structuresBySeat = [];
        Dictionary<int, int[]> heroesBySeat = [];
        List<int[]> detachedLeaders = [];
        Dictionary<int, int[]> enchantmentsBySeat = [];
        Dictionary<int, int> attackPlayersBitCounts = [];
        Dictionary<int, SeatControlSnapshot> seatControls = [];
        Dictionary<int, int> powerSourceCountsBySeat = [];
        Dictionary<int, int[]> armiesBySeat = [];
        Dictionary<int, int[]> aiGroupsBySeat = [];
        Dictionary<int, int[]> budgetInputsBySeat = [];
        Dictionary<int, List<int[]>> productionStatesBySeat = [];
        Dictionary<int, int[]> armyRelationsBySeat = [];

        for (int playerIndex = 0; playerIndex < map.Players.Count; playerIndex++)
        {
            Player? player = map.Players.GetPlayers(playerIndex);
            if (player is null)
            {
                continue;
            }

            attackPlayersBitCounts[playerIndex] = player.AIValidAttackPlayersOrNull?.Count ?? 0;
            TokenControl? tokenControl = map.TokenManager?.GetTokenControl(PlayerId.FromOriginal(playerIndex));
            string connectionMode = tokenControl is null
                ? "none"
                : tokenControl.Local()
                    ? "local"
                    : tokenControl.Global()
                        ? "global"
                        : tokenControl.Remote()
                            ? "remote"
                            : "other";
            seatControls[playerIndex] = new SeatControlSnapshot(
                connectionMode: connectionMode,
                hasSavingsBudget: player.AIBudget.DefaultBudgetOrNull is not null);
            powerSourceCountsBySeat[playerIndex] = player.MagicControl.PowerSources.GetCount();
            armiesBySeat[playerIndex] = player.ArmyIds();
            aiGroupsBySeat[playerIndex] = player.GroupIds();
            budgetInputsBySeat[playerIndex] = [
                player.Income,
                player.GetUpkeep(),
                player.AIBudget.ProductionGoldUpkeep,
                player.AIBudget.GetBudgetGoldUpkeep(),
                (int)player.PlayerType,
            ];
            List<int[]> productionStates = [];
            for (int controlIndex = 0; controlIndex < player.ProductionControls.Count; controlIndex++)
            {
                ProductionControl control = player.ProductionControls[controlIndex];
                productionStates.Add([
                    control.Location.X,
                    control.Location.Y,
                    control.Location.MapLevel,
                    (int)control.Status,
                    control.Queue.Count,
                    control.Queue.Count > 0 && control.Queue.GetItem(0)?.Order is ProduceUnit ? 1 : 0,
                    control.Settings.Unit?.UnitId ?? 0,
                    control.Settings.GoldUpkeep,
                ]);
            }

            productionStatesBySeat[playerIndex] = productionStates;
            int[] relations = new int[player.Armies.Count * 2];
            for (int armyIndex = 0; armyIndex < player.Armies.Count; armyIndex++)
            {
                Army army = player.Armies[armyIndex];
                relations[armyIndex * 2] = army.Units.Count > 0 ? army.Units[0].UnitId : 0;
                relations[(armyIndex * 2) + 1] = army.IndependentRelation;
            }

            armyRelationsBySeat[playerIndex] = relations;

            List<int[]> structures = [];
            for (int structureIndex = 0; structureIndex < player.Structures.Count; structureIndex++)
            {
                PlayerStructure structure = player.Structures.GetStructure(structureIndex);
                structures.Add([structure.HexX, structure.HexY, structure.HexLevel, structure.EngineClass.ClassId]);
            }

            structuresBySeat[playerIndex] = structures;

            int[] heroes = new int[player.Heroes.Count];
            for (int heroIndex = 0; heroIndex < player.Heroes.Count; heroIndex++)
            {
                heroes[heroIndex] = player.Heroes[heroIndex].UnitId;
            }

            heroesBySeat[playerIndex] = heroes;

            // Seat 0 keeps the previous detached-leader rule. Structures, heroes and enchantments include it.
            if (playerIndex != 0 && !map.FixedLeaders && map.GameType != GameType.Campaign && player.Leader is { Owner: null } detachedLeader)
            {
                bool leaderInHeroes = false;
                for (int heroIndex = 0; heroIndex < player.Heroes.Count; heroIndex++)
                {
                    if (ReferenceEquals(player.Heroes[heroIndex], detachedLeader))
                    {
                        leaderInHeroes = true;
                        break;
                    }
                }

                detachedLeaders.Add([playerIndex, detachedLeader.UnitId, leaderInHeroes ? 1 : 0, player.Heroes.Count]);
            }

            int[] enchantments = new int[player.MagicControl.Enchantments.Count];
            for (int enchantmentIndex = 0; enchantmentIndex < player.MagicControl.Enchantments.Count; enchantmentIndex++)
            {
                Enchantment enchantment = player.MagicControl.Enchantments[enchantmentIndex];
                enchantments[enchantmentIndex] = enchantment.EnchantmentId;
            }

            enchantmentsBySeat[playerIndex] = enchantments;
        }

        int[] fogNonZeroByLevel = FogNonZeroCounts(map);

        List<int[]> heroControlSlots = [];
        if (map.HeroControl is { } heroControl)
        {
            int heroControlCount = heroControl.GetCount();
            for (int slotIndex = 0; slotIndex < heroControlCount; slotIndex++)
            {
                if (heroControl[slotIndex] is { } hero)
                {
                    heroControlSlots.Add([slotIndex, hero.UnitId]);
                }
            }
        }

        // Registration order. Power-source order stays out of this snapshot.
        int[] unitControlOrder = [];
        List<int[]> troopStates = [];
        if (map.UnitControl is { } unitControl)
        {
            unitControlOrder = new int[unitControl.GetCount()];
            for (int unitIndex = 0; unitIndex < unitControlOrder.Length; unitIndex++)
            {
                Troop troop = unitControl[unitIndex];
                unitControlOrder[unitIndex] = troop.UnitId;
                int[] troopState = new int[20];
                troopState[0] = troop.UnitId;
                troopState[1] = PlayerIdExtensions.ToOriginal(troop.Player);
                troopState[2] = troop.UnitStatus.Contains(UnitStatuses.Activated) ? 1 : 0;
                troopState[3] = troop.MaxOffensiveStrength;
                troopState[4] = troop.DefensiveStrength;
                troopState[19] = troop.MoraleValue;
                Span<byte> offensiveStrength = troop.OffensiveStrengths;
                for (int damageIndex = 0; damageIndex < offensiveStrength.Length; damageIndex++)
                {
                    troopState[5 + damageIndex] = offensiveStrength[damageIndex];
                }

                if (troop is Unit unit)
                {
                    troopState[15] = unit.AbilityAttack;
                    troopState[16] = unit.AbilityDefense;
                    troopState[17] = unit.AbilityResistance;
                    troopState[18] = unit.AbilityDamage;
                }
                else
                {
                    troopState[15] = -1;
                    troopState[16] = -1;
                    troopState[17] = -1;
                    troopState[18] = -1;
                }

                troopStates.Add(troopState);
            }
        }

        return new()
        {
            SeatedPlayer = PlayerIdExtensions.ToOriginal(map.SeatedPlayer),
            ViewRect = [map.ViewHexX, map.ViewHexY, map.ViewWidthHex, map.ViewHeightHex, map.ViewMapLevel],
            Groups = groups,
            StructuresBySeat = structuresBySeat,
            HeroesBySeat = heroesBySeat,
            DetachedLeaders = detachedLeaders,
            EnchantmentsBySeat = enchantmentsBySeat,
            HeroControlSlots = heroControlSlots,
            UnitControlOrder = unitControlOrder,
            AttackPlayersBitCounts = attackPlayersBitCounts,
            SeatControls = seatControls,
            FogNonZeroByLevel = fogNonZeroByLevel,
            PowerSourceCountsBySeat = powerSourceCountsBySeat,
            ArmiesBySeat = armiesBySeat,
            AIGroupsBySeat = aiGroupsBySeat,
            TroopStates = troopStates,
            BudgetInputsBySeat = budgetInputsBySeat,
            ProductionStatesBySeat = productionStatesBySeat,
            ArmyRelationsBySeat = armyRelationsBySeat,
        };
    }

    private static int[] FogNonZeroCounts(StrategicMap map)
    {
        if (map.MapContainer is not { } container)
        {
            return [];
        }

        int[] counts = new int[container.LevelCount];
        for (int levelIndex = 0; levelIndex < counts.Length; levelIndex++)
        {
            MapLevel level = container.GetMapLevel(levelIndex);
            int nonZero = 0;
            ReadOnlySpan<MapField> fields = level.Fields;
            for (int fieldIndex = 0; fieldIndex < fields.Length; fieldIndex++)
            {
                if (fields[fieldIndex].FogCount != 0)
                {
                    nonZero++;
                }
            }

            counts[levelIndex] = nonZero;
        }

        return counts;
    }

    public JsonObject ToJson()
    {
        JsonArray groupsArray = new();
        for (int i = 0; i < Groups.Count; i++)
        {
            GroupSnapshot group = Groups[i];
            JsonArray unitsArray = new();
            for (int unitIndex = 0; unitIndex < group.UnitIds.Length; unitIndex++)
            {
                _ = unitsArray.Add(new JsonInteger(group.UnitIds[unitIndex]));
            }

            _ = groupsArray.Add(new JsonArray()
                .Add(new JsonInteger(group.GroupId))
                .Add(new JsonInteger(group.Seat))
                .Add(new JsonString(group.ClassName))
                .Add(new JsonInteger(group.Status))
                .Add(unitsArray)
                .Add(new JsonInteger(group.LeaderId)));
        }

        JsonObject structuresObject = new();
        foreach ((int seat, List<int[]> structures) in StructuresBySeat)
        {
            JsonArray list = new();
            for (int i = 0; i < structures.Count; i++)
            {
                _ = list.Add(IntArrayToJson(structures[i]));
            }

            _ = structuresObject.Add(SeatKey(seat), list);
        }

        JsonObject heroesObject = new();
        foreach ((int seat, int[] heroes) in HeroesBySeat)
        {
            _ = heroesObject.Add(SeatKey(seat), IntArrayToJson(heroes));
        }

        JsonArray detachedArray = new();
        for (int i = 0; i < DetachedLeaders.Count; i++)
        {
            _ = detachedArray.Add(IntArrayToJson(DetachedLeaders[i]));
        }

        JsonObject enchantmentsObject = new();
        foreach ((int seat, int[] enchantments) in EnchantmentsBySeat)
        {
            _ = enchantmentsObject.Add(SeatKey(seat), IntArrayToJson(enchantments));
        }

        JsonArray slotsArray = new();
        for (int i = 0; i < HeroControlSlots.Count; i++)
        {
            _ = slotsArray.Add(IntArrayToJson(HeroControlSlots[i]));
        }

        JsonArray unitControlArray = IntArrayToJson(UnitControlOrder);

        JsonObject bitCountsObject = new();
        foreach ((int seat, int count) in AttackPlayersBitCounts)
        {
            _ = bitCountsObject.Add(SeatKey(seat), new JsonInteger(count));
        }

        JsonObject seatControlsObject = new();
        foreach ((int seat, SeatControlSnapshot control) in SeatControls)
        {
            _ = seatControlsObject.Add(
                SeatKey(seat),
                new JsonObject()
                    .Add("connectionMode", new JsonString(control.ConnectionMode))
                    .Add("hasSavingsBudget", new JsonBoolean(control.HasSavingsBudget)));
        }

        JsonObject powerCountsObject = new();
        foreach ((int seat, int count) in PowerSourceCountsBySeat)
        {
            _ = powerCountsObject.Add(SeatKey(seat), new JsonInteger(count));
        }

        JsonObject armiesObject = new();
        foreach ((int seat, int[] armies) in ArmiesBySeat)
        {
            _ = armiesObject.Add(SeatKey(seat), IntArrayToJson(armies));
        }

        JsonObject aiGroupsObject = new();
        foreach ((int seat, int[] groupsForSeat) in AIGroupsBySeat)
        {
            _ = aiGroupsObject.Add(SeatKey(seat), IntArrayToJson(groupsForSeat));
        }

        JsonArray troopStatesArray = new();
        for (int index = 0; index < TroopStates.Count; index++)
        {
            _ = troopStatesArray.Add(IntArrayToJson(TroopStates[index]));
        }

        JsonObject budgetInputsObject = new();
        foreach ((int seat, int[] inputs) in BudgetInputsBySeat)
        {
            _ = budgetInputsObject.Add(SeatKey(seat), IntArrayToJson(inputs));
        }

        JsonObject armyRelationsObject = new();
        foreach ((int seat, int[] relations) in ArmyRelationsBySeat)
        {
            _ = armyRelationsObject.Add(SeatKey(seat), IntArrayToJson(relations));
        }

        JsonObject productionStatesObject = new();
        foreach ((int seat, List<int[]> controls) in ProductionStatesBySeat)
        {
            JsonArray controlArray = new();
            for (int index = 0; index < controls.Count; index++)
            {
                _ = controlArray.Add(IntArrayToJson(controls[index]));
            }

            _ = productionStatesObject.Add(SeatKey(seat), controlArray);
        }

        return new JsonObject()
            .Add("seatedPlayer", new JsonInteger(SeatedPlayer))
            .Add("viewRect", IntArrayToJson(ViewRect))
            .Add("groups", groupsArray)
            .Add("structuresBySeat", structuresObject)
            .Add("heroesBySeat", heroesObject)
            .Add("detachedLeaders", detachedArray)
            .Add("enchantmentsBySeat", enchantmentsObject)
            .Add("heroControlSlots", slotsArray)
            .Add("unitControlOrder", unitControlArray)
            .Add("attackPlayersBitCounts", bitCountsObject)
            .Add("seatControls", seatControlsObject)
            .Add("fogNonZeroByLevel", IntArrayToJson(FogNonZeroByLevel))
            .Add("powerSourceCountsBySeat", powerCountsObject)
            .Add("armiesBySeat", armiesObject)
            .Add("aiGroupsBySeat", aiGroupsObject)
            .Add("troopStates", troopStatesArray)
            .Add("budgetInputsBySeat", budgetInputsObject)
            .Add("productionStatesBySeat", productionStatesObject)
            .Add("armyRelationsBySeat", armyRelationsObject);
    }

    public object ToDiagnosticsObject()
    {
        object[][] groups = new object[Groups.Count][];
        for (int i = 0; i < Groups.Count; i++)
        {
            GroupSnapshot group = Groups[i];
            groups[i] = [group.GroupId, group.Seat, group.ClassName, group.Status, group.UnitIds, group.LeaderId];
        }

        Dictionary<int, object> seatControls = [];
        foreach ((int seat, SeatControlSnapshot control) in SeatControls)
        {
            seatControls[seat] = new
            {
                connectionMode = control.ConnectionMode,
                hasSavingsBudget = control.HasSavingsBudget,
            };
        }

        return new
        {
            seatedPlayer = SeatedPlayer,
            viewRect = ViewRect,
            groups,
            structuresBySeat = StructuresBySeat,
            heroesBySeat = HeroesBySeat,
            detachedLeaders = DetachedLeaders,
            enchantmentsBySeat = EnchantmentsBySeat,
            heroControlSlots = HeroControlSlots,
            unitControlOrder = UnitControlOrder,
            attackPlayersBitCounts = AttackPlayersBitCounts,
            seatControls,
            fogNonZeroByLevel = FogNonZeroByLevel,
            powerSourceCountsBySeat = PowerSourceCountsBySeat,
            armiesBySeat = ArmiesBySeat,
            aiGroupsBySeat = AIGroupsBySeat,
            troopStates = TroopStates,
            budgetInputsBySeat = BudgetInputsBySeat,
            productionStatesBySeat = ProductionStatesBySeat,
            armyRelationsBySeat = ArmyRelationsBySeat,
        };
    }

    private static string SeatKey(int seat) => seat.ToString(CultureInfo.InvariantCulture);

    private static JsonArray IntArrayToJson(int[] values)
    {
        JsonArray result = new();
        for (int i = 0; i < values.Length; i++)
        {
            _ = result.Add(new JsonInteger(values[i]));
        }

        return result;
    }

    internal sealed class GroupSnapshot(int groupId, int seat, string className, int status, int[] unitIds, int leaderId)
    {
        public int GroupId { get; } = groupId;

        public int Seat { get; } = seat;

        public string ClassName { get; } = className;

        public int Status { get; } = status;

        public int[] UnitIds { get; } = unitIds;

        public int LeaderId { get; } = leaderId;
    }

    internal sealed class SeatControlSnapshot(string connectionMode, bool hasSavingsBudget)
    {
        public string ConnectionMode { get; } = connectionMode;

        public bool HasSavingsBudget { get; } = hasSavingsBudget;
    }
}
