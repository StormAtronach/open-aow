using System.Reflection;
using Aow.Engine.Nodes;
using Aow.Game.Host;
using Aow.Game.Invariants;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

/// <summary>
/// The victory by collected mana of issue 638, and of issue 521 the test for explored land and the edge of a loaded
/// map (deviations.md sections 144, 147 and 148).
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class OriginalRules638Tests
{
    private static MapLevel NewLevel(StrategicMap map, int width, int height, TerrainType edge, int edgeWidth = 1)
    {
        MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = map, Width = width, Height = height, LevelCount = 1 };
        MapLevel level = new(container);
        level.CreateMapFieldList(width, height);
        map.MapContainer = container;
        IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                bool isEdge = x < edgeWidth || y < edgeWidth || x >= width - edgeWidth || y >= height - edgeWidth;
                level.GetField(x, y).SetTerrain(isEdge ? edge : TerrainType.Grass);
            }
        }

        return level;
    }

    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false, 1, GameOverStatus.Won)]
    [InlineData(false, 0, GameOverStatus.Won)]
    [InlineData(false, -1, GameOverStatus.None)]
    [InlineData(true, 1, GameOverStatus.None)]
    public void TheManaIncomeOfATurnCountsForTheVictory(bool emulatesOriginalBugs, int aboveTheBar, GameOverStatus expected)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using InvariantFlowTests.InstalledSession session = new();
        StrategicMap map = session.Map;
        map.SynchronizeBegin();
        Player player = map.Players.GetPlayers(PlayerId.Player1);
        PlayerMagicControl magic = player.MagicControl;
        magic.ResearchPercentage = 0;
        magic.SetMana(1_000);
        int income = magic.GetManaIncome() - magic.GetManaUpkeep() + magic.GetNetPowerToResearch();
        Assert.NotEqual(0, actual: income);
        PropertyInfo condition = typeof(StrategicMap).GetProperty(nameof(StrategicMap.VictoryCondition))!;
        condition.SetValue(map, value: StrategicMapVictoryCondition.AccumulateMana);
        typeof(StrategicMap).GetProperty(nameof(StrategicMap.VictoryMana))!.SetValue(map, value: 1_000 + income - aboveTheBar);

        map.PlayerControl.NewTurn(PlayerId.Player1);

        Assert.Equal(1_000 + income, actual: magic.Mana);
        Assert.Equal(expected, actual: player.GameOverStatus);
    }

    // A victory gives what the losers have to the independents. It comes when the walks of the turn start are over, so
    // every object of the winner had its turn start before.
    [InstalledManifestFact(playedSave: true)]
    public void AVictoryByManaIncomeComesAfterTheWholeTurnStart()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using InvariantFlowTests.InstalledSession session = new();
        StrategicMap map = session.Map;
        map.SynchronizeBegin();
        Player winner = map.Players.GetPlayers(PlayerId.Player1);
        Player loser = map.Players.GetPlayers(PlayerId.Player2);
        Player ally = map.Players.GetPlayers(PlayerId.Player3);
        map.Players.SetDiplomaticRelation(PlayerId.Player1, otherPlayer: PlayerId.Player2, relation: DiplomaticRelation.War);
        map.Players.SetDiplomaticRelation(PlayerId.Player1, otherPlayer: PlayerId.Player3, relation: DiplomaticRelation.Alliance);
        map.AlliedVictory = true;
        HatredEnchantment enchantment = new(null, holder: session.Engine);
        Assert.True(enchantment.Activate(PlayerId.Player2));
        Army[] loserArmies = [.. Enumerable.Range(0, count: loser.Armies.GetCount()).Select(loser.Armies.GetArmy)];
        PlayerStructure[] loserStructures = [.. Enumerable.Range(0, count: loser.Structures.Count).Select(loser.Structures.GetStructure)];
        Assert.NotEmpty(loserArmies);
        Assert.Contains(loserStructures, static structure => structure is City);
        winner.MagicControl.ResearchPercentage = 0;
        winner.MagicControl.SetMana(1_000);
        int income = winner.MagicControl.GetManaIncome() - winner.MagicControl.GetManaUpkeep() + winner.MagicControl.GetNetPowerToResearch();
        typeof(StrategicMap).GetProperty(nameof(StrategicMap.VictoryCondition))!.SetValue(map, value: StrategicMapVictoryCondition.AccumulateMana);
        typeof(StrategicMap).GetProperty(nameof(StrategicMap.VictoryMana))!.SetValue(map, value: 1_000 + income);
        Troop[] winnerTroops = [.. Enumerable.Range(0, count: winner.Armies.GetCount()).SelectMany(index => winner.Armies.GetArmy(index).Units)];
        foreach (Troop troop in winnerTroops)
        {
            troop.SetMovePoints(0);
        }

        // The map tells about the start when the first walk over all objects is over.
        bool isTurnStarted = false;
        map.TurnStarted += (_, _) => isTurnStarted = true;
        List<bool> areStarted = [];
        Action<Player, GameOverStatus>? previousHook = HeadlessHooks.BeforeSetGameOverStatus;
        try
        {
            HeadlessHooks.BeforeSetGameOverStatus = (_, _) => areStarted.Add(isTurnStarted && winnerTroops.All(static troop => troop.GetMovePoints() == troop.Moves));
            map.PlayerControl.NewTurn(PlayerId.Player1);
        }
        finally
        {
            HeadlessHooks.BeforeSetGameOverStatus = previousHook;
        }

        Assert.NotEmpty(areStarted);
        Assert.DoesNotContain(false, collection: areStarted);
        Assert.Equal(GameOverStatus.Won, winner.GameOverStatus);
        Assert.Equal(GameOverStatus.Won, ally.GameOverStatus);
        Assert.Equal(GameOverStatus.Lost, loser.GameOverStatus);
        Assert.All(loserArmies, static army => Assert.Equal(PlayerId.Independent, army.Player));
        Assert.All(loserStructures, static structure => Assert.Equal(PlayerId.Independent, structure.Player));
        Assert.Equal(-1, map.GlobalMagicControl.IndexOfId(enchantment.EnchantmentId));
        Assert.Equal(0, loser.MagicControl.Mana);
        Assert.Empty(session.Reported);
        Assert.Empty(InvariantChecks.Check(InvariantWorld.Of(map)));
    }

    [Theory]
    [InlineData(false, true, false, false)]
    [InlineData(false, true, true, true)]
    [InlineData(false, false, false, true)]
    [InlineData(true, true, false, true)]
    [InlineData(true, false, false, false)]
    [InlineData(true, false, true, true)]
    public void LandIsVisibleWhenItIsExploredOrExplorationIsOff(bool emulatesOriginalBugs, bool explorationEnabled, bool isExplored, bool expected)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using UnitMapScope scope = new();
        MapLevel level = NewLevel(scope.Map, width: 5, height: 5, edge: TerrainType.Border);
        typeof(StrategicMap).GetProperty(nameof(StrategicMap.ExplorationEnabled))!.SetValue(scope.Map, value: explorationEnabled);
        scope.Map.SeatedPlayer = PlayerId.Player1;
        level.GetField(2, 2).SetExplored(PlayerId.Player1, value: isExplored);

        Assert.Equal(expected, actual: scope.Map.TerrainVisible(2, 2, L: 0, radius: 0));
    }

    [Theory]
    [InlineData(14, 13, 6, TerrainType.Border, null)]
    [InlineData(14, 13, 5, TerrainType.Border, "Level 0: the edge of the map has hexes without border terrain, 10 in all, the first at (5, 5)")]
    [InlineData(14, 13, 6, TerrainType.Grass, "Level 0: the edge of the map has hexes without border terrain, 180 in all, the first at (0, 0)")]
    [InlineData(1, 1, 1, TerrainType.Water, "Level 0: the edge of the map has hexes without border terrain, 1 in all, the first at (0, 0)")]
    public void AMapReportsAnOpenEdge(int width, int height, int edgeWidth, TerrainType edge, string? expected)
    {
        using UnitMapScope scope = new();
        MapLevel level = NewLevel(scope.Map, width: width, height: height, edge: edge, edgeWidth: edgeWidth);
        MapValidationReport report = new(new DelphiStringList());

        Assert.Equal(NodeWalk.Continue, actual: level.ValidateMapBeforeChildren(report));

        Assert.Equal(expected is not null, actual: report.HasFailed);
        Assert.Equal(expected is null ? 0 : 1, actual: report.Messages.Count);
        if (expected is not null)
        {
            Assert.Equal(expected, actual: report.Messages[0]);
        }
    }

    [Fact]
    public void AMapReportsOneOpenHexOnEachSide()
    {
        using UnitMapScope scope = new();
        MapLevel level = NewLevel(scope.Map, width: 14, height: 13, edge: TerrainType.Border, edgeWidth: 6);
        foreach ((int x, int y) in new[] { (7, 0), (7, 5), (0, 6), (5, 6), (8, 6), (13, 6), (7, 7), (7, 12) })
        {
            level.GetField(x, y).SetTerrain(TerrainType.Water);
            MapValidationReport report = new(new DelphiStringList());

            _ = level.ValidateMapBeforeChildren(report);

            Assert.Contains($"1 in all, the first at ({x}, {y})", report.Messages[0], comparisonType: StringComparison.Ordinal);
            level.GetField(x, y).SetTerrain(TerrainType.Border);
        }
    }
}
