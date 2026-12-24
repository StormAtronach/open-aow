using System.Reflection;
using Aow.Engine.Nodes;
using Aow.Game.Session;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

/// <summary>
/// The victory by collected mana of issue 638, and of issue 521 the test for explored land and the edge of a loaded
/// map (deviations.md sections 144, 147 and 148).
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class OriginalRules638Tests
{
    private static MapLevel NewLevel(StrategicMap map, int width, int height, TerrainType edge)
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
                bool isEdge = x == 0 || y == 0 || x == width - 1 || y == height - 1;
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

        magic.NewTurn();

        Assert.Equal(1_000 + income, actual: magic.Mana);
        Assert.Equal(expected, actual: player.GameOverStatus);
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
    [InlineData(5, 4, TerrainType.Border, null)]
    [InlineData(5, 4, TerrainType.Grass, "Level 0: the edge of the map has hexes without border terrain, 14 in all, the first at (0, 0)")]
    [InlineData(1, 1, TerrainType.Water, "Level 0: the edge of the map has hexes without border terrain, 1 in all, the first at (0, 0)")]
    public void AMapReportsAnOpenEdge(int width, int height, TerrainType edge, string? expected)
    {
        using UnitMapScope scope = new();
        MapLevel level = NewLevel(scope.Map, width: width, height: height, edge: edge);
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
        MapLevel level = NewLevel(scope.Map, width: 6, height: 5, edge: TerrainType.Border);
        foreach ((int x, int y) in new[] { (3, 0), (0, 2), (5, 2), (3, 4) })
        {
            level.GetField(x, y).SetTerrain(TerrainType.Water);
            MapValidationReport report = new(new DelphiStringList());

            _ = level.ValidateMapBeforeChildren(report);

            Assert.Contains($"1 in all, the first at ({x}, {y})", report.Messages[0], comparisonType: StringComparison.Ordinal);
            level.GetField(x, y).SetTerrain(TerrainType.Border);
        }
    }
}
