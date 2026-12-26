using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;

namespace Aow.Game.Tests;

/// <summary>
/// With no current unit or army the selector holds no mouse capture and the next click
/// behaves as it does before any selection. Each fact drives the real mouse dispatch.
/// </summary>
[Collection("Engine")]
[EngineState]
[Trait("Issue", "592")]
public sealed class SelectionNoCurrentUnitTests
{
    [Fact]
    public void CombatShiftDeselectOnlyUnitThenPlainClickSelectsNextUnit()
    {
        using CombatArena arena = new();
        TacticalBattleUnitHexSprite first = arena.PlaceUnit(x: 8, y: 8);
        TacticalBattleUnitHexSprite second = arena.PlaceUnit(x: 10, y: 8);
        CombatUnitSelectionControl selection = arena.Map.UnitSelection;
        arena.Click(x: 8, y: 8, shift: ShiftStates.None);
        Assert.Same(first, selection.TacticalBattleUnitHexSprite);
        Assert.Same(selection, arena.Map.Mouse.Capture);
        arena.Click(x: 8, y: 8, shift: ShiftStates.Shift);
        Assert.Null(arena.Map.Mouse.Capture);
        Assert.Equal(0, selection.MoveSettingsList.GetCount());
        Assert.Equal(-1, selection.CurrentMove);
        arena.Click(x: 10, y: 8, shift: ShiftStates.None);
        Assert.Same(second, selection.TacticalBattleUnitHexSprite);
        Assert.Same(selection, arena.Map.Mouse.Capture);
    }

    [Fact]
    public void CombatCtrlClickOnlyUnitThenPlainClickSelectsNextUnit()
    {
        using CombatArena arena = new();
        TacticalBattleUnitHexSprite first = arena.PlaceUnit(x: 8, y: 8);
        TacticalBattleUnitHexSprite second = arena.PlaceUnit(x: 10, y: 8);
        CombatUnitSelectionControl selection = arena.Map.UnitSelection;
        arena.Click(x: 8, y: 8, shift: ShiftStates.None);
        Assert.Same(first, selection.TacticalBattleUnitHexSprite);
        arena.Click(x: 8, y: 8, shift: ShiftStates.Ctrl);
        Assert.Equal(1, selection.MoveSettingsList.GetCount());
        Assert.Equal(0, selection.CurrentMove);
        Assert.Same(first, selection.TacticalBattleUnitHexSprite);
        arena.Click(x: 10, y: 8, shift: ShiftStates.None);
        Assert.Same(second, selection.TacticalBattleUnitHexSprite);
    }

    [Fact]
    public void CombatCtrlThenShiftDeselectThenPlainClickSelectsUnit()
    {
        using CombatArena arena = new();
        TacticalBattleUnitHexSprite first = arena.PlaceUnit(x: 8, y: 8);
        CombatUnitSelectionControl selection = arena.Map.UnitSelection;
        arena.Click(x: 8, y: 8, shift: ShiftStates.None);
        Assert.Same(first, selection.TacticalBattleUnitHexSprite);
        arena.Click(x: 8, y: 8, shift: ShiftStates.Ctrl);
        arena.Click(x: 8, y: 8, shift: ShiftStates.Shift);
        Assert.Equal(0, selection.MoveSettingsList.GetCount());
        Assert.Equal(-1, selection.CurrentMove);
        Assert.Null(arena.Map.Mouse.Capture);
        arena.Click(x: 8, y: 8, shift: ShiftStates.None);
        Assert.Same(first, selection.TacticalBattleUnitHexSprite);
        Assert.Same(selection, arena.Map.Mouse.Capture);
    }

    [Fact]
    public void StrategicDestroyOneOfTwoArmiesThenMKeyMovesSurvivor()
    {
        using StrategicArena arena = new();
        ArmyHexSprite survivor = arena.PlaceArmy(x: 8, y: 8);
        ArmyHexSprite destroyed = arena.PlaceArmy(x: 8, y: 10);
        SelectedArmy selection = arena.Map.SelectedArmy;
        arena.Click(x: 8, y: 8, shift: ShiftStates.None);
        arena.Click(x: 8, y: 10, shift: ShiftStates.Shift);
        arena.Click(x: 9, y: 8, shift: ShiftStates.None);
        Assert.Equal(2, selection.MoveSettingsList.Count);
        Assert.Equal(-1, selection.CurrentMove);
        Assert.True(selection.MoveSettingsList.GetMoveSettings(0).Path.Count > 1);
        destroyed.Dispose();
        Assert.Equal(1, selection.MoveSettingsList.Count);
        Assert.Equal(0, selection.CurrentMove);
        Assert.Same(survivor, selection.ArmyHexSprite);
        Assert.Same(selection, arena.Map.Mouse.Capture);
        arena.Map.Keyboard.KeyDown(77, shift: ShiftStates.None);
        Assert.True(selection.MoveSettingsList.GetMoveSettings(0).Path.Count == 0);
    }

    [Fact]
    public void StrategicRoadBuildEndsAtShiftAddAndUpdateAfterDestroyDoesNotThrow()
    {
        using StrategicArena arena = new();
        ArmyHexSprite builder = arena.PlaceArmy(x: 8, y: 8, troop: out Troop pioneer);
        ArmyHexSprite second = arena.PlaceArmy(x: 8, y: 10, troop: out _);
        SelectedArmy selection = arena.Map.SelectedArmy;
        selection.SelectBuildRoad(pioneer);
        Assert.Equal(SelectedArmyMode.BuildRoads, ReadMode(selection));
        arena.Click(x: 8, y: 10, shift: ShiftStates.Shift);
        Assert.Equal(2, selection.MoveSettingsList.Count);
        Assert.Equal(SelectedArmyMode.Default, ReadMode(selection));
        second.Dispose();
        Assert.Equal(1, selection.MoveSettingsList.Count);
        Assert.Equal(0, selection.CurrentMove);
        Assert.Same(builder, selection.ArmyHexSprite);
        Assert.Equal(SelectedArmyMode.Default, ReadMode(selection));
        Army builderArmy = builder.Army ?? throw new InvalidOperationException("Army is null.");
        builderArmy.SetDestinationPosition(9, 8, mapLevel: 0);
        Exception? error = Record.Exception(selection.Update);
        Assert.Null(error);
    }

    [Fact]
    public void StrategicRoadBuildEndsWhenNonBuilderArmyBecomesCurrent()
    {
        using StrategicArena arena = new();
        _ = arena.PlaceArmy(x: 8, y: 8, troop: out Troop pioneer);
        ArmyHexSprite nonBuilder = arena.PlaceArmy(x: 8, y: 10, troop: out _);
        SelectedArmy selection = arena.Map.SelectedArmy;
        selection.SelectBuildRoad(pioneer);
        arena.Click(x: 8, y: 10, shift: ShiftStates.Shift);
        Assert.Equal(2, selection.MoveSettingsList.Count);
        arena.Click(x: 8, y: 8, shift: ShiftStates.Shift);
        Assert.Equal(1, selection.MoveSettingsList.Count);
        Assert.Equal(0, selection.CurrentMove);
        Assert.Same(nonBuilder, selection.ArmyHexSprite);
        Assert.Equal(SelectedArmyMode.Default, ReadMode(selection));
    }

    [Fact]
    public void CalculateRangedPathWithNoCurrentUnitClearsPrePlottedPathAndObstacles()
    {
        using CombatArena arena = new();
        CombatUnitSelectionControl selection = new(new EngineObject(null) { Holder = EngineFixture.Engine });
        try
        {
            HexGeometry.HexToPixel(2, 2, out int pixelX, out int pixelY);
            selection.RangedPath.Add(new Point3D { X = pixelX + 12, Y = pixelY + 12 });
            _ = selection.Obstacles.Add(new RangedObstacle { PathIndex = 1, Chance = 50 });
            Exception? error = Record.Exception(() => selection.CalculateRangedPath(x: 3, y: 3));
            Assert.Null(error);
            Assert.True(selection.RangedPath.Count == 0);
            Assert.True(selection.Obstacles.Count == 0);
            Assert.Null(selection.RangedPathHexSprite.Selection);
        }
        finally
        {
            selection.Dispose();
        }
    }

    [Fact]
    public void RangedPathDrawWithNoCurrentUnitDoesNotThrow()
    {
        using CombatArena arena = new();
        CombatUnitSelectionControl selection = new(new EngineObject(null) { Holder = EngineFixture.Engine });
        try
        {
            HexGeometry.HexToPixel(2, 2, out int pixelX, out int pixelY);
            selection.RangedPath.Add(new Point3D { X = pixelX + 12, Y = pixelY + 12 });
            RangedPathHexSprite marker = selection.RangedPathHexSprite;
            marker.Selection = selection;
            marker.Range = 100;
            CustomImageLibrary targets = new(null);
            targets.Add(new QuietLibraryImage(targets));
            CustomImageLibrary marks = new(null);
            for (int i = 0; i < 5; i++)
            {
                marks.Add(new QuietLibraryImage(marks));
            }

            marker.SetImages(targets, miscellaneousImages: marks);
            Exception? error = Record.Exception(() => marker.Show(pixelXSurface: 0, pixelYSurface: 0, lockedSurface: default));
            Assert.Null(error);
        }
        finally
        {
            selection.Dispose();
        }
    }

    [Fact]
    public void CombatSelectedUnitDeathThenPlainClickSelectsNextUnit()
    {
        using CombatArena arena = new();
        TacticalBattleUnitHexSprite first = arena.PlaceUnit(x: 8, y: 8);
        TacticalBattleUnitHexSprite second = arena.PlaceUnit(x: 10, y: 8);
        CombatUnitSelectionControl selection = arena.Map.UnitSelection;
        arena.Click(x: 8, y: 8, shift: ShiftStates.None);
        Assert.Same(first, selection.TacticalBattleUnitHexSprite);
        arena.SetTerrain(x: 8, y: 8, terrain: TerrainType.Water);
        TacticalBattleUnit unit = first.UnitOrNull ?? throw new InvalidOperationException("Unit is null.");
        _ = unit.ExecuteDamage(49);
        Assert.False(unit.GetEnabled());
        Assert.Null(first.Owner);
        Assert.Equal(0, selection.MoveSettingsList.GetCount());
        Assert.Equal(-1, selection.CurrentMove);
        Assert.Null(arena.Map.Mouse.Capture);
        arena.Click(x: 10, y: 8, shift: ShiftStates.None);
        Assert.Same(second, selection.TacticalBattleUnitHexSprite);
    }

    [Fact]
    public void CombatOneOfTwoSelectedUnitsDiesAndSurvivorStaysCurrent()
    {
        using CombatArena arena = new();
        TacticalBattleUnitHexSprite first = arena.PlaceUnit(x: 8, y: 8);
        TacticalBattleUnitHexSprite second = arena.PlaceUnit(x: 10, y: 8);
        CombatUnitSelectionControl selection = arena.Map.UnitSelection;
        arena.Click(x: 8, y: 8, shift: ShiftStates.None);
        arena.Click(x: 10, y: 8, shift: ShiftStates.Shift);
        Assert.Equal(2, selection.MoveSettingsList.GetCount());
        Assert.Equal(-1, selection.CurrentMove);
        arena.SetTerrain(x: 8, y: 8, terrain: TerrainType.Water);
        TacticalBattleUnit unit = first.UnitOrNull ?? throw new InvalidOperationException("Unit is null.");
        _ = unit.ExecuteDamage(49);
        Assert.Equal(1, selection.MoveSettingsList.GetCount());
        Assert.Equal(0, selection.CurrentMove);
        Assert.Same(second, selection.TacticalBattleUnitHexSprite);
        arena.Click(x: 9, y: 8, shift: ShiftStates.None);
        Assert.Same(second, selection.TacticalBattleUnitHexSprite);
    }

    [Fact]
    public void CombatRectangleDragOneUnitThenDestinationClickPlotsPath()
    {
        using CombatArena arena = new();
        TacticalBattleUnitHexSprite unit = arena.PlaceUnit(x: 8, y: 8);
        CombatUnitSelectionControl selection = arena.Map.UnitSelection;
        arena.DragRectangle(startX: 6, startY: 6, endX: 12, endY: 10);
        Assert.Equal(1, selection.MoveSettingsList.GetCount());
        Assert.Equal(0, selection.CurrentMove);
        Assert.Same(unit, selection.TacticalBattleUnitHexSprite);
        Assert.True(selection.Status.Contains(MoveSelectorStatuses.Activated));
        Assert.Same(selection, arena.Map.Mouse.Capture);
        arena.Click(x: 9, y: 8, shift: ShiftStates.None);
        Assert.True(selection.MoveSettingsList.GetMoveSettings(0).Path.Count > 0);
    }

    [Fact]
    public void CombatRectangleDragTwoUnitsThenDestinationClickPlotsPaths()
    {
        using CombatArena arena = new();
        _ = arena.PlaceUnit(x: 8, y: 8);
        _ = arena.PlaceUnit(x: 10, y: 8);
        CombatUnitSelectionControl selection = arena.Map.UnitSelection;
        arena.DragRectangle(startX: 6, startY: 6, endX: 12, endY: 10);
        Assert.Equal(2, selection.MoveSettingsList.GetCount());
        Assert.Equal(-1, selection.CurrentMove);
        Assert.True(selection.Status.Contains(MoveSelectorStatuses.Activated));
        Assert.Same(selection, arena.Map.Mouse.Capture);
        arena.Click(x: 9, y: 8, shift: ShiftStates.None);
        Assert.True(selection.MoveSettingsList.GetMoveSettings(0).Path.Count > 1);
        Assert.True(selection.MoveSettingsList.GetMoveSettings(1).Path.Count > 1);
    }

    [Fact]
    [Trait("Issue", "623")]
    public void CombatPathThatFailsLeavesNoMarkOnTheMap()
    {
        using CombatArena arena = new();
        TacticalBattleUnitHexSprite first = arena.PlaceUnit(x: 8, y: 8);
        _ = arena.PlaceUnit(x: 10, y: 8);
        CombatUnitSelectionControl selection = arena.Map.UnitSelection;
        arena.DragRectangle(startX: 6, startY: 6, endX: 12, endY: 10);
        arena.Click(x: 9, y: 8, shift: ShiftStates.None);
        int index = selection.MoveSettingsList.IndexOfMoveObject(first);
        MovePath otherPath = selection.MoveSettingsList.GetMoveSettings(1 - index).Path;
        Assert.True(otherPath.Count > 1);
        // The marks of the other unit are on the map when the path of a unit without its troop fails.
        first.Unit.SetUnit(null);

        Assert.NotNull(Record.Exception(() => selection.CalculateMovePath(index, 7, 8, mapLevel: 0)));

        Assert.All(new[] { otherPath[0], otherPath[^1] }, step => Assert.Null(arena.Map.MapContainer.GetField(step.Location.X, step.Location.Y, level: 0).FindChild<MovementHexSprite>(MovementHexSprite.ClassId)));
    }

    [Fact]
    public void CombatRectangleDragThreeUnitsThenDestinationClickPlotsPaths()
    {
        using CombatArena arena = new();
        _ = arena.PlaceUnit(x: 8, y: 8);
        _ = arena.PlaceUnit(x: 10, y: 8);
        _ = arena.PlaceUnit(x: 9, y: 9);
        CombatUnitSelectionControl selection = arena.Map.UnitSelection;
        arena.DragRectangle(startX: 6, startY: 6, endX: 12, endY: 10);
        Assert.Equal(3, selection.MoveSettingsList.GetCount());
        Assert.Equal(-1, selection.CurrentMove);
        Assert.True(selection.Status.Contains(MoveSelectorStatuses.Activated));
        Assert.Same(selection, arena.Map.Mouse.Capture);
        arena.Click(x: 9, y: 8, shift: ShiftStates.None);
        Assert.True(selection.MoveSettingsList.GetMoveSettings(0).Path.Count > 1);
        Assert.True(selection.MoveSettingsList.GetMoveSettings(1).Path.Count > 1);
        Assert.True(selection.MoveSettingsList.GetMoveSettings(2).Path.Count > 1);
    }

    [Fact]
    public void StrategicRectangleDragOneArmyThenDestinationClickPlotsPath()
    {
        using StrategicArena arena = new();
        ArmyHexSprite army = arena.PlaceArmy(x: 8, y: 8);
        SelectedArmy selection = arena.Map.SelectedArmy;
        arena.DragRectangle(startX: 6, startY: 6, endX: 12, endY: 10);
        Assert.Equal(1, selection.MoveSettingsList.Count);
        Assert.Equal(0, selection.CurrentMove);
        Assert.Same(army, selection.ArmyHexSprite);
        Assert.True(selection.Status.Contains(MoveSelectorStatuses.Activated));
        Assert.Same(selection, arena.Map.Mouse.Capture);
        arena.Click(x: 9, y: 8, shift: ShiftStates.None);
        Assert.True(selection.MoveSettingsList.GetMoveSettings(0).Path.Count > 1);
    }

    [Fact]
    public void StrategicRectangleDragTwoArmiesThenDestinationClickPlotsPaths()
    {
        using StrategicArena arena = new();
        _ = arena.PlaceArmy(x: 8, y: 8);
        _ = arena.PlaceArmy(x: 10, y: 8);
        SelectedArmy selection = arena.Map.SelectedArmy;
        arena.DragRectangle(startX: 6, startY: 6, endX: 12, endY: 10);
        Assert.Equal(2, selection.MoveSettingsList.Count);
        Assert.Equal(-1, selection.CurrentMove);
        Assert.True(selection.Status.Contains(MoveSelectorStatuses.Activated));
        Assert.Same(selection, arena.Map.Mouse.Capture);
        arena.Click(x: 9, y: 8, shift: ShiftStates.None);
        Assert.True(selection.MoveSettingsList.GetMoveSettings(0).Path.Count > 1);
        Assert.True(selection.MoveSettingsList.GetMoveSettings(1).Path.Count > 1);
    }

    [Fact]
    public void StrategicRectangleDragThreeArmiesThenDestinationClickPlotsPaths()
    {
        using StrategicArena arena = new();
        _ = arena.PlaceArmy(x: 8, y: 8);
        _ = arena.PlaceArmy(x: 9, y: 8);
        _ = arena.PlaceArmy(x: 10, y: 8);
        SelectedArmy selection = arena.Map.SelectedArmy;
        arena.DragRectangle(startX: 6, startY: 6, endX: 12, endY: 10);
        Assert.Equal(3, selection.MoveSettingsList.Count);
        Assert.Equal(-1, selection.CurrentMove);
        Assert.True(selection.Status.Contains(MoveSelectorStatuses.Activated));
        Assert.Same(selection, arena.Map.Mouse.Capture);
        arena.Click(x: 9, y: 10, shift: ShiftStates.None);
        Assert.True(selection.MoveSettingsList.GetMoveSettings(0).Path.Count > 1);
        Assert.True(selection.MoveSettingsList.GetMoveSettings(1).Path.Count > 1);
        Assert.True(selection.MoveSettingsList.GetMoveSettings(2).Path.Count > 1);
    }

    [Fact]
    public void CombatPlainClickRaisesTwoSelectedAndNoDeselected()
    {
        using CombatArena arena = new();
        _ = arena.PlaceUnit(x: 8, y: 8);
        List<string> events = [];
        arena.Map.Selection.Selected += (_, _) => events.Add("Select");
        arena.Map.Selection.Deselected += (_, _) => events.Add("Deselect");
        arena.Click(x: 8, y: 8, shift: ShiftStates.None);
        Assert.Equal(["Select", "Select"], events);
    }

    [Fact]
    public void StrategicPlainClickRaisesOneSelectedWithFullMask()
    {
        using StrategicArena arena = new();
        _ = arena.PlaceArmy(x: 8, y: 8, troop: out _);
        List<(string Kind, int SelectionMask)> events = [];
        arena.Map.Selection.Selected += (_, _) => events.Add(("Select", arena.Map.SelectedArmy.Selection));
        arena.Map.Selection.Deselected += (_, _) => events.Add(("Deselect", arena.Map.SelectedArmy.Selection));
        arena.Click(x: 8, y: 8, shift: ShiftStates.None);
        Assert.Equal([("Select", 255)], events);
    }

    [Fact]
    public void StrategicSelectBuildRoadAfterSelectingBuilderThenTwoClicksGiveRoadOrder()
    {
        using StrategicArena arena = new();
        ArmyHexSprite builderSprite = arena.PlaceArmy(x: 8, y: 8, troop: out Troop pioneer);
        SelectedArmy selection = arena.Map.SelectedArmy;
        Player player = arena.Map.Players.GetPlayers(PlayerId.Player1) ?? throw new InvalidOperationException("Player is null.");
        player.SetGems(100);
        arena.Click(x: 8, y: 8, shift: ShiftStates.None);
        Assert.Same(builderSprite, selection.ArmyHexSprite);
        selection.SelectBuildRoad(pioneer);
        Assert.Equal(1, selection.MoveSettingsList.Count);
        Assert.Equal(0, selection.CurrentMove);
        Assert.Same(builderSprite, selection.ArmyHexSprite);
        Assert.Equal(SelectedArmyMode.BuildRoads, ReadMode(selection));
        Assert.True(selection.Status.Contains(MoveSelectorStatuses.Activated));
        Assert.Same(selection, arena.Map.Mouse.Capture);
        arena.Click(x: 9, y: 8, shift: ShiftStates.None);
        Assert.True(selection.MoveSettingsList.GetMoveSettings(0).Path.Count > 1);
        arena.Click(x: 9, y: 8, shift: ShiftStates.None);
        Assert.Empty(selection.MoveSettingsList.GetMoveSettings(0).Path);
        Assert.False(selection.Status.Contains(MoveSelectorStatuses.Activated));
        Assert.Null(arena.Map.Mouse.Capture);
    }

    [Fact]
    public void StrategicSelectBuildRoadWithTwoArmiesSelectedEndsWithBuilderAloneCurrent()
    {
        using StrategicArena arena = new();
        ArmyHexSprite builderSprite = arena.PlaceArmy(x: 8, y: 8, troop: out Troop pioneer);
        _ = arena.PlaceArmy(x: 8, y: 10, troop: out _);
        SelectedArmy selection = arena.Map.SelectedArmy;
        arena.Click(x: 8, y: 8, shift: ShiftStates.None);
        arena.Click(x: 8, y: 10, shift: ShiftStates.Shift);
        Assert.Equal(2, selection.MoveSettingsList.Count);
        Assert.Equal(-1, selection.CurrentMove);
        selection.SelectBuildRoad(pioneer);
        Assert.Equal(1, selection.MoveSettingsList.Count);
        Assert.Equal(0, selection.CurrentMove);
        Assert.Same(builderSprite, selection.ArmyHexSprite);
        Assert.Equal(SelectedArmyMode.BuildRoads, ReadMode(selection));
        Assert.True(selection.Status.Contains(MoveSelectorStatuses.Activated));
        Assert.Same(selection, arena.Map.Mouse.Capture);
        Exception? error = Record.Exception(() => arena.Click(x: 8, y: 10, shift: ShiftStates.None));
        Assert.Null(error);
    }

    [Fact]
    public void StrategicSelectBuildRoadWithAnotherArmySelectedEndsWithBuilderAloneCurrent()
    {
        using StrategicArena arena = new();
        ArmyHexSprite builderSprite = arena.PlaceArmy(x: 8, y: 8, troop: out Troop pioneer);
        ArmyHexSprite other = arena.PlaceArmy(x: 8, y: 10, troop: out _);
        SelectedArmy selection = arena.Map.SelectedArmy;
        arena.Click(x: 8, y: 10, shift: ShiftStates.None);
        Assert.Same(other, selection.ArmyHexSprite);
        selection.SelectBuildRoad(pioneer);
        Assert.Equal(1, selection.MoveSettingsList.Count);
        Assert.Equal(0, selection.CurrentMove);
        Assert.Same(builderSprite, selection.ArmyHexSprite);
        Assert.Equal(SelectedArmyMode.BuildRoads, ReadMode(selection));
        Assert.True(selection.Status.Contains(MoveSelectorStatuses.Activated));
        Assert.Same(selection, arena.Map.Mouse.Capture);
    }

    [Fact]
    public void StrategicRoadModeEndsWhenBuilderTroopLeavesArmyThatLivesOn()
    {
        using StrategicArena arena = new();
        ArmyHexSprite builderSprite = arena.PlaceArmy(x: 8, y: 8, troop: out Troop pioneer);
        Army army = builderSprite.Army ?? throw new InvalidOperationException("Army is null.");
        WalkingTroop escort = new(null) { Holder = EngineFixture.Engine };
        Assert.True(army.AddUnit(escort));
        SelectedArmy selection = arena.Map.SelectedArmy;
        arena.Click(x: 8, y: 8, shift: ShiftStates.None);
        selection.SelectBuildRoad(pioneer);
        Assert.Equal(SelectedArmyMode.BuildRoads, ReadMode(selection));
        using (army.BeginUpdate())
        {
            pioneer.Killed();
            pioneer.SetOwner(null);
        }

        _ = Assert.Single(army.Units);
        Assert.Equal(-1, army.Units.IndexOfId(pioneer.UnitId));
        arena.Click(x: 9, y: 8, shift: ShiftStates.None);
        Assert.Equal(SelectedArmyMode.Default, ReadMode(selection));
        Assert.True(selection.MoveSettingsList.GetMoveSettings(0).Path.Count > 1);
        arena.Click(x: 9, y: 8, shift: ShiftStates.None);
        Assert.Empty(selection.MoveSettingsList.GetMoveSettings(0).Path);
        Assert.Equal(SelectedArmyMode.Default, ReadMode(selection));
    }

    [Fact]
    public void CombatSelectionEventSequenceMatchesMain()
    {
        List<string> events = [];
        using (CombatArena arena = new())
        {
            _ = arena.PlaceUnit(x: 8, y: 8);
            _ = arena.PlaceUnit(x: 8, y: 10);
            arena.Map.Selection.Selected += (_, _) => events.Add("S");
            arena.Map.Selection.Deselected += (_, _) => events.Add("D");
            arena.Click(x: 8, y: 8, shift: ShiftStates.None);
            arena.Click(x: 8, y: 10, shift: ShiftStates.Shift);
            arena.Click(x: 8, y: 8, shift: ShiftStates.Ctrl);
            arena.Click(x: 8, y: 8, shift: ShiftStates.Shift);
        }

        using (CombatArena arena = new())
        {
            _ = arena.PlaceUnit(x: 8, y: 8);
            _ = arena.PlaceUnit(x: 10, y: 8);
            arena.Map.Selection.Selected += (_, _) => events.Add("S");
            arena.Map.Selection.Deselected += (_, _) => events.Add("D");
            arena.DragRectangle(startX: 6, startY: 6, endX: 12, endY: 10);
        }

        Assert.Equal(["S", "S", "S", "D", "S", "D", "D", "S", "S", "S", "D"], events);
    }

    [Fact]
    public void StrategicSelectionEventSequenceMatchesMain()
    {
        List<string> events = [];
        using (StrategicArena arena = new())
        {
            _ = arena.PlaceArmy(x: 8, y: 8);
            _ = arena.PlaceArmy(x: 8, y: 10);
            arena.Map.Selection.Selected += (_, _) => events.Add($"S{arena.Map.SelectedArmy.Selection}");
            arena.Map.Selection.Deselected += (_, _) => events.Add($"D{arena.Map.SelectedArmy.Selection}");
            arena.Click(x: 8, y: 8, shift: ShiftStates.None);
            arena.Click(x: 8, y: 10, shift: ShiftStates.Shift);
            arena.Click(x: 8, y: 8, shift: ShiftStates.Ctrl);
            arena.Click(x: 8, y: 8, shift: ShiftStates.Shift);
        }

        using (StrategicArena arena = new())
        {
            _ = arena.PlaceArmy(x: 8, y: 8);
            _ = arena.PlaceArmy(x: 10, y: 8);
            arena.Map.Selection.Selected += (_, _) => events.Add($"S{arena.Map.SelectedArmy.Selection}");
            arena.Map.Selection.Deselected += (_, _) => events.Add($"D{arena.Map.SelectedArmy.Selection}");
            arena.DragRectangle(startX: 6, startY: 6, endX: 12, endY: 10);
        }

        Assert.Equal(["S255", "S255", "D255", "S255", "D255", "D255", "S255", "D255", "S255", "S255", "S255", "D255"], events);
    }

    private static SelectedArmyMode ReadMode(SelectedArmy selection)
        => (SelectedArmyMode)MemberNames.Field(typeof(SelectedArmy), name: "_mode")!.GetValue(selection)!;

    private sealed class QuietLibraryImage(CustomImageLibrary? owner) : LibraryImage(owner)
    {
        public override void Show(int x, int y, in LockedSurface lockedSurface)
        {
            _ = x;
            _ = y;
            _ = lockedSurface;
        }
    }

    private sealed class WalkingTroop(CustomNode? owner) : Troop(owner)
    {
        public override int Moves => 40;

        public override int GetMovePoints() => 40;

        private int _hitPoints = 10;

        public override int GetHitPoints() => _hitPoints;

        public override void SetHitPoints(sbyte value) => _hitPoints = value;

        public override int GetHits() => _hitPoints;

        public override int UnitGraphicsResourceIndex => 0;

        public override MoveTypes GetMoveTypes() => MoveTypes.Walking;

        public override int GetAbilityLevel(AbilityId abilityId) => 0;

        public override int GetUnitMoraleValue(PlayerId? player, int independentRelation) => 0;
    }

    private sealed class CombatArena : IDisposable
    {
        private readonly IDisposable _packScope;
        private readonly IDisposable _combatScope;
        private readonly IDisposable _strategicScope;
        private readonly GamePack _pack;
        private readonly MapContainer _container;
        private readonly TacticalBattle _combat;

        public CombatArena()
        {
            _pack = GamePack.Create(null, holder: EngineFixture.Engine);
            _packScope = EngineFixture.UsePack(_pack);
            _ = new UnitGraphicsResource(_pack.UnitGraphicsResources) { Holder = EngineFixture.Engine };
            Map = new CombatMap(null, holder: EngineFixture.Engine);
            _combatScope = EngineFixture.UseCombatMap(Map);
            StrategicMap strategicMap = new(null, holder: EngineFixture.Engine);
            _strategicScope = EngineFixture.UseMap(strategicMap);
            _ = new Player(strategicMap.Players) { PlayerIndex = PlayerId.Player1, PlayerType = PlayerType.Human };
            LocalPlayerCommunicationControl communication = new(EngineFixture.Engine);
            communication.Setup(strategicMap.Players.Count);
            for (int i = 0; i < strategicMap.Players.Count; i++)
            {
                Player player = strategicMap.Players.GetPlayers(i) ?? throw new InvalidOperationException("Player is null.");
                communication.SetConnectionMode(mode: player.PlayerType == PlayerType.Human ? ConnectionMode.Local : ConnectionMode.Global, index: PlayerId.FromInt32(i));
            }

            _ = strategicMap.PlayerCommunicator.ActivatePlayerCommunicationControl(communication);
            communication.Release();
            strategicMap.TokenManager?.Initialize(strategicMap.PlayerCommunicator);
            _container = new MapContainer(null) { Holder = EngineFixture.Engine };
            MapLevel level = new(_container);
            level.CreateMapFieldList(24, 24);
            _container.Map = Map;
            Map.MapContainer = _container;
            _container.Width = 24;
            _container.Height = 24;
            _container.LevelCount = 1;
            _ = level.AttachToEngineBeforeChildren(EngineFixture.Engine);
            for (int x = 0; x < 24; x++)
            {
                for (int y = 0; y < 24; y++)
                {
                    MapField field = level.Field[x, y];
                    field.SetTerrain(TerrainType.FromOriginal((sbyte)TerrainType.Grass));
                    field.OverlayType = null;
                }
            }

            _combat = new TacticalBattle(null) { Holder = EngineFixture.Engine };
            TacticalBattlePlayer attacker = new(null) { Holder = EngineFixture.Engine, SideIndex = 0 };
            TacticalBattlePlayer defender = new(null) { Holder = EngineFixture.Engine, SideIndex = 1 };
            attacker.SetOwner(_combat.CombatData.Players);
            defender.SetOwner(_combat.CombatData.Players);
            _ = Map.SetViewPort(0, pixelY: 0, mapLevel: 0, width: 640, height: 480);
            Map.SetCombat(_combat);
            Map.SetSeatedCombatPlayer(0);
            Map.Mouse.Reset();
        }

        public CombatMap Map { get; }

        public TacticalBattleUnitHexSprite PlaceUnit(int x, int y)
        {
            WalkingTroop troop = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
            TacticalBattleUnit unit = new(null) { Holder = EngineFixture.Engine, Combat = _combat };
            unit.SetUnit(troop);
            unit.SetHitPoints(10);
            unit.SetCombatPlayer(0);
            unit.MovePoints = unit.Moves;
            TacticalBattleUnitHexSprite sprite = new(null) { Holder = EngineFixture.Engine };
            sprite.Initialize(unit);
            MapField field = _container.MapLevels[0].Field[x, y];
            sprite.SetOwnerWithoutNotify(field);
            _ = field.AddHexSprite(sprite, hexNumber: 0);
            sprite.Activate();
            return sprite;
        }

        public void SetTerrain(int x, int y, TerrainType terrain) => _container.MapLevels[0].Field[x, y].SetTerrain(terrain);

        public void DragRectangle(int startX, int startY, int endX, int endY)
        {
            HexGeometry.HexToPixel(startX, startY, out int pixelX1, out int pixelY1);
            HexGeometry.HexToPixel(endX, endY, out int pixelX2, out int pixelY2);
            Map.Mouse.Down(MouseButton.Left, shift: ShiftStates.None, viewX: pixelX1, viewY: pixelY1);
            Map.Mouse.Move(ShiftStates.None, viewX: pixelX2, viewY: pixelY2);
            Map.Mouse.Up(MouseButton.Left, shift: ShiftStates.None, viewX: pixelX2, viewY: pixelY2);
        }

        public void Click(int x, int y, ShiftStates shift)
        {
            HexGeometry.HexToPixel(x, y, out int pixelX, out int pixelY);
            Map.Mouse.Down(MouseButton.Left, shift: shift, viewX: pixelX, viewY: pixelY);
        }

        public void Dispose()
        {
            _strategicScope.Dispose();
            _combatScope.Dispose();
            _packScope.Dispose();
            _pack.Dispose();
        }
    }

    private sealed class StrategicArena : IDisposable
    {
        private readonly IDisposable _packScope;
        private readonly IDisposable _mapScope;

        public StrategicArena()
        {
            GamePack pack = EngineFixture.CreateGamePack(new ImageLibraryManager(null));
            _ = new UnitGraphicsResource(pack.UnitGraphicsResources) { Holder = EngineFixture.Engine };
            pack.RoadControl.AttachToEngineAfterChildren(EngineFixture.Engine);
            pack.HexControl.AttachToEngineAfterChildren(EngineFixture.Engine);
            _packScope = EngineFixture.UsePack(pack);
            Map = new StrategicMap(null, holder: EngineFixture.Engine);
            MapContainer container = CreateGrid(Map, 24, 24);
            Map.SetExplorationEnabled(false);
            Map.SetFogEnabled(false);
            _mapScope = EngineFixture.UseMap(Map);
            _ = new Player(Map.Players) { PlayerIndex = PlayerId.Player1, PlayerType = PlayerType.Human };
            Map.SetupPlayerControl(PlayMode.Turn, connection: Map.ConnectionType);
            Map.SetSeatedPlayer(PlayerId.Player1);
            Map.CurrentPlayer = PlayerId.Player1;
            _ = Map.SetViewPort(0, pixelY: 0, mapLevel: 0, width: 640, height: 480);
            Map.Mouse.Reset();
            LocalPlayerCommunicationControl communication = new(EngineFixture.Engine);
            communication.Setup(Map.Players.Count);
            for (int i = 0; i < Map.Players.Count; i++)
            {
                Player player = Map.Players.GetPlayers(i) ?? throw new InvalidOperationException("Player is null.");
                communication.SetConnectionMode(mode: player.PlayerType == PlayerType.Human ? ConnectionMode.Local : ConnectionMode.Global, index: PlayerId.FromInt32(i));
            }

            _ = Map.PlayerCommunicator.ActivatePlayerCommunicationControl(communication);
            communication.Release();
            TokenManager tokenManager = Map.TokenManager ?? throw new InvalidOperationException("TokenManager is null.");
            tokenManager.Initialize(Map.PlayerCommunicator);
            _ = container;
        }

        public StrategicMap Map { get; }

        public ArmyHexSprite PlaceArmy(int x, int y)
            => PlaceArmy(x, y, troop: out _);

        public ArmyHexSprite PlaceArmy(int x, int y, out Troop troop)
        {
            ArmyHexSprite sprite = new(null) { Holder = EngineFixture.Engine };
            Army army = sprite.Army ?? throw new InvalidOperationException("Army is null.");
            army.SetPlayer(PlayerId.Player1);
            WalkingTroop walkingTroop = new(null) { Holder = EngineFixture.Engine };
            troop = walkingTroop;
            Assert.True(army.AddUnit(walkingTroop));
            Assert.True(Map.PlaceHex(sprite, x, y, L: 0));
            return sprite;
        }

        public void Click(int x, int y, ShiftStates shift)
        {
            HexGeometry.HexToPixel(x, y, out int pixelX, out int pixelY);
            Map.Mouse.Down(MouseButton.Left, shift: shift, viewX: pixelX, viewY: pixelY);
        }

        public void DragRectangle(int startX, int startY, int endX, int endY)
        {
            HexGeometry.HexToPixel(startX, startY, out int pixelX1, out int pixelY1);
            HexGeometry.HexToPixel(endX, endY, out int pixelX2, out int pixelY2);
            Map.Mouse.Down(MouseButton.Left, shift: ShiftStates.None, viewX: pixelX1, viewY: pixelY1);
            Map.Mouse.Move(ShiftStates.None, viewX: pixelX2, viewY: pixelY2);
            Map.Mouse.Up(MouseButton.Left, shift: ShiftStates.None, viewX: pixelX2, viewY: pixelY2);
        }

        public void Dispose()
        {
            _mapScope.Dispose();
            _packScope.Dispose();
        }

        private static MapContainer CreateGrid(GameMap map, int width, int height)
        {
            MapContainer container = new(map) { Holder = EngineFixture.Engine, Map = map };
            MapLevel level = new(container);
            level.CreateMapFieldList(width, height);
            map.MapContainer = container;
            container.Width = width;
            container.Height = height;
            container.LevelCount = 1;
            IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);
            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    MapField field = container.GetField(x, y, level: 0);
                    field.SetTerrain(TerrainType.FromOriginal((sbyte)TerrainType.Grass));
                    field.OverlayType = null;
                }
            }

            return container;
        }
    }
}
