using System.Diagnostics;
using System.Reflection;
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;

namespace Aow.Game.Tests;

// Issues 518 and 520 (docs/specs/deviations.md sections 24, 25 and 26). A Delphi read past a bound
// returns neighbouring memory and play goes on. These tests pin the sites whose original answer is
// known, so the port stops throwing there. Section 21 covers terrain -1 in ValidTerrain.
[Collection("Engine")]
[EngineState]
public sealed class UncheckedBoundTests
{
    private sealed class WalkingUnit : Unit
    {
        public WalkingUnit() : base(null) => Holder = EngineFixture.Engine;

        public override MoveTypes GetMoveTypes() => MoveTypes.Walking;

        public override int Moves => 4;
    }

    private sealed class NoMoveUnit : Unit
    {
        public NoMoveUnit() : base(null) => Holder = EngineFixture.Engine;

        public override MoveTypes GetMoveTypes() => MoveTypes.None;
    }

    // An army that stands on one field without a hex sprite.
    private sealed class PlacedArmy(MapCoordinate location) : Army(null)
    {
        public override MapCoordinate GetLocation() => location;
    }

    // A flying and walking troop with no abilities, no immunities and no defense. The storm takes
    // the flying bit away, so the move set that reaches the table is walking, mask 1.
    private sealed class FlyingWalkingTroop(CustomNode owner) : Troop(owner)
    {
        // The storm writes the hit points, so the value changes after construction.
        private int _hitPoints = 20;

        public override MoveTypes GetMoveTypes() => MoveTypes.Flying | MoveTypes.Walking;

        public override int GetHitPoints() => _hitPoints;

        public override void SetHitPoints(sbyte value) => _hitPoints = value;

        public override int GetHits() => 20;

        public override bool GetAbilityEnabled(AbilityId abilityId) => false;

        public override DamageTypes GetImmunityTypes() => DamageTypes.None;

        public override DamageTypes GetProtectionTypes() => DamageTypes.None;
    }

    // Any field that reaches the validity test fails the test and names the field.
    private sealed class FieldReadFailsShowers() : HealingShowers(null, holder: EngineFixture.Engine)
    {
        public override bool ValidTargetSelectionMapField(MapField field)
            => throw new InvalidOperationException($"The overlay read field ({field.HexX}, {field.HexY}).");
    }

    [Fact]
    public void BorderRowOfEveryMoveMaskStaysImpassable()
    {
        for (int mask = 0; mask < MovementTables.MovePointTables.Length; mask++)
        {
            for (int overlay = 0; overlay < MovePointTable.OverlayCount; overlay++)
            {
                Assert.Equal(-1, MovementTables.MovePointTables[mask][15][overlay]);
            }
        }
    }

    [Fact]
    public void ClearExecuteEventLogBuffer_OneQueuedLogRunsItsOwnCallback()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        map.LockExecuteEventLog();
        MessageEventLog log = new(null!, holder: EngineFixture.Engine);
        EventLog? seen = null;
        map.TriggerExecuteEventLog(log, immediate: false, done: stored => seen = stored);

        map.ClearExecuteEventLogBuffer();

        Assert.Same(log, seen);
        Assert.False(map.HasPendingEventLogs);
    }

    [Fact]
    public void ClearExecuteEventLogBuffer_TwoLogsOfOneClassEachSeeTheirOwnLog()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        map.LockExecuteEventLog();
        MessageEventLog first = new(null!, holder: EngineFixture.Engine);
        MessageEventLog second = new(null!, holder: EngineFixture.Engine);
        EventLog? seenFirst = null;
        EventLog? seenSecond = null;
        map.TriggerExecuteEventLog(first, immediate: false, done: stored => seenFirst = stored);
        map.TriggerExecuteEventLog(second, immediate: false, done: stored => seenSecond = stored);

        map.ClearExecuteEventLogBuffer();

        Assert.Same(first, seenFirst);
        Assert.Same(second, seenSecond);
        Assert.False(map.HasPendingEventLogs);
    }

    [Fact]
    public void ClearExecuteEventLogBuffer_TypedLogsOfTwoClassesBothRun()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        map.LockExecuteEventLog();
        MessageEventLog message = new(null!, holder: EngineFixture.Engine);
        PasswordEventLog password = new(null!, holder: EngineFixture.Engine);
        MessageEventLog? seenMessage = null;
        PasswordEventLog? seenPassword = null;
        map.TriggerTypedExecuteEventLog(message, immediate: false, done: stored => seenMessage = stored);
        map.TriggerTypedExecuteEventLog(password, immediate: false, done: stored => seenPassword = stored);

        map.ClearExecuteEventLogBuffer();

        Assert.Same(message, seenMessage);
        Assert.Same(password, seenPassword);
        Assert.False(map.HasPendingEventLogs);
    }

    [Fact]
    public void ShowTargetSelection_SkipsHexesPastTheMap()
    {
        const int width = 8;
        const int height = 8;
        const int cursorX = 1;
        const int cursorY = height - 2;
        (StrategicMap map, _, _) = CreateMap(width, height);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        HealingShowers spell = new(null, holder: EngineFixture.Engine);
        TargetSelectionControl selection = new(EngineFixture.Engine);
        FieldInfo targetField = MemberNames.Field(typeof(TargetSelectionControl), name: "Target")
            ?? throw new InvalidOperationException("Target has no backing field.");
        targetField.SetValue(selection, value: new MapCoordinate(cursorX, Y: cursorY, MapLevel: 0));

        // The hex numbers below RadiusToHexNumber(3) cover radius 2 around the cursor. From the last
        // playable row that disk reaches y == Height, and the inclusive test then reads past the field array.
        int hexCount = HexGeometry.RadiusToHexNumber(3);
        List<int> pastArray = [];
        for (int hexNumber = 0; hexNumber < hexCount; hexNumber++)
        {
            int x = 0;
            int y = 0;
            HexGeometry.CenterHexNumberToHex(cursorX, cursorY, hexNumber, ref x, ref y);
            bool acceptedByInclusiveTest = x >= 0 && y >= 0 && x <= width && y <= height;
            long index = ((long)y * width) + x;
            bool pastTheArray = index is < 0 or >= (long)width * height;
            if (acceptedByInclusiveTest && pastTheArray)
            {
                pastArray.Add(hexNumber);
            }
        }

        Assert.NotEmpty(pastArray);
        LockedSurface surface = default;
        foreach (int hexNumber in pastArray)
        {
            spell.ShowTargetSelection(selection, hexNumber: hexNumber, xs: 0, ys: 0, lockedSurface: surface);
        }
    }

    [Fact]
    public void ShowTargetSelection_SkipsTheColumnAtWidthOnAnEarlierRow()
    {
        const int width = 8;
        const int height = 8;
        const int cursorX = width - 1;
        const int cursorY = 3;
        (StrategicMap map, _, _) = CreateMap(width, height);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        FieldReadFailsShowers spell = new();
        TargetSelectionControl selection = new(EngineFixture.Engine);
        FieldInfo targetField = MemberNames.Field(typeof(TargetSelectionControl), name: "Target")
            ?? throw new InvalidOperationException("Target has no backing field.");
        targetField.SetValue(selection, value: new MapCoordinate(cursorX, Y: cursorY, MapLevel: 0));

        // x == Width on a row above the last is inside the field array. The inclusive test read the
        // first field of the next row there and went on to test and draw it.
        int hexCount = HexGeometry.RadiusToHexNumber(2);
        List<int> atWidth = [];
        for (int hexNumber = 0; hexNumber < hexCount; hexNumber++)
        {
            int x = 0;
            int y = 0;
            HexGeometry.CenterHexNumberToHex(cursorX, cursorY, hexNumber, ref x, ref y);
            if (x == width && y >= 0 && y < height - 1)
            {
                atWidth.Add(hexNumber);
            }
        }

        Assert.NotEmpty(atWidth);
        LockedSurface surface = default;
        foreach (int hexNumber in atWidth)
        {
            spell.ShowTargetSelection(selection, hexNumber: hexNumber, xs: 0, ys: 0, lockedSurface: surface);
        }
    }

    [Fact]
    public void Flood_LastRowWaterDoesNotReadPastTheMap()
    {
        const int width = 6;
        const int height = 4;
        (StrategicMap map, _, MapLevel level) = CreateMap(width, height);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                level.GetField(x, y).SetTerrain(TerrainType.Border);
            }
        }

        level.GetField(1, height - 1).SetTerrain(TerrainType.Water);
        MapField grass = level.GetField(2, height - 1);
        grass.SetTerrain(TerrainType.Grass);
        sbyte grassNumber = grass.TerrainNumber;
        sbyte grassOverlay = grass.OverlayType.ToOriginal();
        FloodControl flood = new(null) { Holder = EngineFixture.Engine };
        flood.Setup();

        flood.Flood();

        // The in-level grass neighbour is the one flooded field. The walk records its terrain and
        // overlay, and no border field gets a record.
        int grassIndex = ((width * (height - 1)) + 2) * 2;
        for (int index = 0; index < flood.OriginalTerrain.Length; index += 2)
        {
            (sbyte expectedTerrain, sbyte expectedOverlay) = index == grassIndex ? (grassNumber, grassOverlay) : ((sbyte)0, (sbyte)0);
            Assert.Equal(expectedTerrain, flood.OriginalTerrain[index]);
            Assert.Equal(expectedOverlay, flood.OriginalTerrain[index + 1]);
        }

        Assert.Equal(TerrainType.Water, level.GetField(1, height - 1).Terrain);
        Assert.Equal(TerrainType.Border, level.GetField(3, height - 1).Terrain);
    }

    [Fact]
    public void ValidTerrain_NoMoveTypesAndTerrainMinusOne_ReturnsFalse()
    {
        NoMoveUnit unit = new();

        Assert.False(unit.ValidTerrain(-1, overlayType: -1));
    }

    [Fact]
    public void MovePointCost_TerrainMinusOne_StillThrows()
    {
        (StrategicMap map, _, _) = CreateMap(width: 4, height: 4);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        WalkingUnit unit = new();

        _ = Assert.Throws<IndexOutOfRangeException>(() => unit.MovePointCost(-1, overlayType: -1));
    }

    [Fact]
    public void ExecuteStormDamage_FlyingWalkingUnitOnAFieldWithoutTerrain_TakesSingleDamage()
    {
        (StrategicMap map, MapContainer container, _) = CreateMap(width: 4, height: 4);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        Assert.False(container.GetField(1, 1, level: 0).TryGetTerrain(out _));
        PlacedArmy army = new(new MapCoordinate(1, Y: 1, MapLevel: 0)) { Holder = EngineFixture.Engine };
        FlyingWalkingTroop troop = new(army) { Holder = EngineFixture.Engine };

        // A damage roll of 18 or more gives the full storm damage. Ice is 5 single and 10 double.
        int seed = 0;
        DelphiRandom.RandSeed = seed;
        while (DelphiRandom.Random(20) < 18)
        {
            seed++;
            DelphiRandom.RandSeed = seed;
        }

        DelphiRandom.RandSeed = seed;
        int damage = troop.ExecuteStormDamage(StormType.Ice, distance: 0);

        // Terrain -1 of mask 1 is terrain 15 of mask 0, which is -1 and not 0, so the damage is not doubled.
        Assert.Equal(5, damage);
        Assert.Equal(15, troop.GetHitPoints());
    }

    [Fact]
    public void GetField_NegativeColumn_FailsTheDebugAssertAndThrowsTheIndex()
    {
        (_, _, MapLevel level) = CreateMap(width: 4, height: 4);
        List<string> failures = [];
        TraceListener[] saved = new TraceListener[Trace.Listeners.Count];
        Trace.Listeners.CopyTo(saved, index: 0);
        RecordingTraceListener.Install(record: failures.Add);
        try
        {
            _ = Assert.Throws<IndexOutOfRangeException>(() => level.GetField(-1, 0));
        }
        finally
        {
            Trace.Listeners.Clear();
            Trace.Listeners.AddRange(saved);
        }

#if DEBUG
        Assert.Equal(["MapLevel.GetField coordinates are outside the level."], failures);
#else
        Assert.Empty(failures);
#endif
    }

    [Fact]
    public void CanPlace_FieldWithoutTerrain_IsImpassable()
    {
        (StrategicMap map, MapContainer container, _) = CreateMap(width: 4, height: 4);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        WalkingUnit unit = new();

        bool placed = unit.CanPlace(1, 1, L: 0, player: null, mode: UnitPlaceModes.NeglectEmptyPlayerLocation);

        Assert.False(placed);
        Assert.False(container.GetField(1, 1, level: 0).TryGetTerrain(out _));
    }

    private static (StrategicMap Map, MapContainer Container, MapLevel Level) CreateMap(int width, int height)
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = map };
        MapLevel level = new(container);
        level.CreateMapFieldList(width, height);
        container.Width = width;
        container.Height = height;
        container.LevelCount = 1;
        map.MapContainer = container;
        return (map, container, level);
    }
}
