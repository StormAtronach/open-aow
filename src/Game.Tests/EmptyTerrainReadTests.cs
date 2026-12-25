using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Hexes;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Graphics;

namespace Aow.Game.Tests;

/// <summary>
/// A field with no terrain stores -1. Each fact reaches one comparison shape that used to read
/// <see cref="MapField.Terrain"/> and throw. The original keeps going with that number.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class EmptyTerrainReadTests
{
    // AoWTC.pas:4997. Terrain -1 is not the border, so the editor places the position sprite.
    // The getter throws before the conversion.
    [Fact]
    public void EditDropOnABlankFieldPlacesThePositionSprite()
    {
        IDisposable restoreCombat = EngineFixture.UseCombatMap(EngineFixture.Engine.CombatMapOrNull);
        CombatMap combat = new(null, holder: EngineFixture.Engine);
        try
        {
            MapContainer container = AttachContainer(combat, width: 1, height: 1);
            combat.Status |= HexSpriteMapStatuses.Editting;
            EditorDrop drop = new(container, brushRadius: 0, isOverwriting: false, pixelX: 8, pixelY: 0, level: 0);
            combat.UnitPositions.EditDropAfterChildren(drop);
            UnitPositionHexSprite? placed = container.GetField(0, 0, level: 0).FindOwnedChild<UnitPositionHexSprite>(UnitPositionHexSprite.ClassId);
            Assert.NotNull(placed);
        }
        finally
        {
            combat.SetOwner(null);
            combat.Dispose();
            restoreCombat.Dispose();
        }
    }

    // CombatRoad.pas:62. Terrain -1 is not the border and the field has no road, so placement is allowed.
    // The getter throws before the conversion.
    [Fact]
    public void CombatRoadCanPlaceOnABlankField()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable restoreMap = EngineFixture.UseMap(map);
        try
        {
            MapContainer container = AttachContainer(map, width: 1, height: 1);
            CombatRoad road = new(null);
            Assert.True(road.CanPlace(container, hexX: 0, hexY: 0, hexLevel: 0));
        }
        finally
        {
            map.Dispose();
        }
    }

    // AoWHSMap.PAS:659. Terrain -1 is not the border, so the grid flag is drawn. A border field draws nothing.
    // The fixture host has no Flags.ILB, so flag 7 is null there. The fact lends that slot a recording image for the draw and restores the library.
    // The getter throws before the conversion.
    [Fact]
    public void DrawGridDrawsTheFlagOnABlankField()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable restoreMap = EngineFixture.UseMap(map);
        GameEngine? engine = map.GetEngine();
        Assert.NotNull(engine);
        FlagControl flagControl = engine.GamePack.FlagControl;
        CustomImageLibrary? previousLibrary = flagControl.Flags;
        LibraryImage? existingFlag = previousLibrary?.GetSafe(7);
        CustomImageLibrary? lentLibrary = null;
        RecordingFlag? flag = null;
        if (existingFlag is null)
        {
            lentLibrary = previousLibrary ?? new CustomImageLibrary(null);
            flag = new RecordingFlag(lentLibrary);
            lentLibrary.SetImage(7, image: flag);
            flagControl.Flags = lentLibrary;
        }

        try
        {
            MapField field = AttachContainer(map, width: 1, height: 1).GetField(0, 0, level: 0);
            Assert.True(map.SetViewPort(0, pixelY: 0, mapLevel: 0, width: 64, height: 64));
            using Dib16Surface blank = new(128, height: 128, pixelFormatId: PixelFormat.Rgb555);
            Assert.Equal(GraphicsResult.Ok, blank.Clear(Color.Black));
            DrawGrid(map, surface: blank);
            if (flag is not null)
            {
                Assert.Equal(1, flag.Shows);
            }
            else
            {
                Assert.True(AnyPixelSet(blank));
            }

            field.SetTerrain(TerrainType.Border);
            using Dib16Surface border = new(128, height: 128, pixelFormatId: PixelFormat.Rgb555);
            Assert.Equal(GraphicsResult.Ok, border.Clear(Color.Black));
            DrawGrid(map, surface: border);
            if (flag is not null)
            {
                Assert.Equal(1, flag.Shows);
            }
            else
            {
                Assert.False(AnyPixelSet(border));
            }
        }
        finally
        {
            if (flag is not null)
            {
                flagControl.Flags = previousLibrary;
                if (previousLibrary is null)
                {
                    lentLibrary!.Dispose();
                }
                else
                {
                    previousLibrary.SetImage(7, image: null);
                }
            }

            map.Dispose();
        }
    }

    // GlobalTargetSpells.pas freeze-water target. Terrain -1 is not water, so the field is not a target.
    // The getter throws before the conversion.
    [Fact]
    public void FreezeWaterRejectsABlankField()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable restoreMap = EngineFixture.UseMap(map);
        try
        {
            MapField field = AttachContainer(map, width: 1, height: 1).GetField(0, 0, level: 0);
            // The fixture engine unregisters the global target spells, so the fact builds its own.
            FreezeWater spell = new(null, holder: EngineFixture.Engine);
            try
            {
                Assert.False(spell.ValidTargetMapField(field));
                Assert.False(spell.ValidTargetSelectionMapField(field));
            }
            finally
            {
                spell.Dispose();
            }
        }
        finally
        {
            map.Dispose();
        }
    }

    // GlobalTargetSpells.pas:892. Terrain -1 is outside the rejected set, so the field stays a target.
    // The getter throws before the conversion.
    [Fact]
    public void FireBarrierAcceptsABlankField()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable restoreMap = EngineFixture.UseMap(map);
        try
        {
            MapField field = AttachContainer(map, width: 1, height: 1).GetField(0, 0, level: 0);
            FireBarrier spell = new(null, holder: EngineFixture.Engine);
            try
            {
                Assert.True(spell.ValidTargetMapField(field));
            }
            finally
            {
                spell.Dispose();
            }
        }
        finally
        {
            map.Dispose();
        }
    }

    // AoWAb.PAS:5488. Terrain -1 is outside grass to wasteland, so a road cannot be built.
    // The getter throws before the conversion.
    [Fact]
    public void CanConstructRoadRejectsABlankField()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable restoreMap = EngineFixture.UseMap(map);
        try
        {
            MapField field = AttachContainer(map, width: 1, height: 1).GetField(0, 0, level: 0);
            Assert.False(AbilityRules.CanConstructRoad(player: null, field));
        }
        finally
        {
            map.Dispose();
        }
    }

    // Structur.PAS:3186. Terrain -1 is outside the buildable set, so the site is rejected.
    // The getter throws before the conversion.
    [Fact]
    public void StructureSiteRejectsABlankField()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable restoreMap = EngineFixture.UseMap(map);
        StructureResource resource = new(null) { Holder = EngineFixture.Engine };
        OneHexBuilder builder = new(resource) { Holder = EngineFixture.Engine };
        Army army = new(null) { Holder = EngineFixture.Engine, Status = ArmyStatuses.Activated };
        WalkingTroop troop = new(null) { Holder = EngineFixture.Engine };
        try
        {
            _ = AttachContainer(map, width: 1, height: 1);
            resource.TerrainList.SetTerrain(0, value: 1);
            army.SetMapCoordinate(0, y: 0, level: 0);
            Assert.True(army.AddUnit(troop));
            string reason = "";
            Assert.False(builder.ValidateLocation(troop, ref reason));
        }
        finally
        {
            builder.Dispose();
            resource.Dispose();
            army.Dispose();
            map.Dispose();
        }
    }

    // GlobalTargetSpells.pas:960. After the clear, terrain -1 is not earth, so the field does not become dirt.
    // The getter throws before the conversion.
    [Fact]
    public void LevelTerrainLeavesABlankFieldEmpty()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable restoreMap = EngineFixture.UseMap(map);
        LevelTerrainTokenEvent token = new(null) { Holder = EngineFixture.Engine };
        LevelTerrain spell = new(null, holder: EngineFixture.Engine);
        EngineFixture.GamePack.SpellControl.RegisterSpell(spell);
        try
        {
            MapField field = AttachContainer(map, width: 1, height: 1).GetField(0, 0, level: 0);
            token.SetLocation(0, y: 0, layer: 0);
            token.LevelTerrain();
            Assert.False(field.TryGetTerrain(out _));
        }
        finally
        {
            EngineFixture.GamePack.SpellControl.UnregisterSpell(spell);
            token.Dispose();
            map.Dispose();
        }
    }

    // GlobalEnchantmentSpells.pas:1119. A neighbour with terrain -1 is not water, ice or border, so the flood records -1.
    // The getter throws before the conversion.
    [Fact]
    public void FloodRecordsABlankNeighbourAsMinusOne()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable restoreMap = EngineFixture.UseMap(map);
        FloodControl flood = new(null) { Holder = EngineFixture.Engine };
        try
        {
            MapContainer container = AttachContainer(map, width: 5, height: 5);
            container.GetField(2, 2, level: 0).SetTerrain(TerrainType.Water);
            flood.Setup();
            flood.Flood();
            Assert.Equal(-1, flood.OriginalTerrain[((5 * 1) + 2) * 2]);
        }
        finally
        {
            flood.Dispose();
            map.Dispose();
        }
    }

    // Structur.PAS:4496. Terrain -1 is neither ice nor underground ice, so the sprite is destroyed.
    // The getter throws before the conversion.
    [Fact]
    public void MeltIceDisposesOnABlankField()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable restoreMap = EngineFixture.UseMap(map);
        FrozenWaterHexSprite ice = new(null) { Holder = EngineFixture.Engine };
        try
        {
            MapField field = AttachContainer(map, width: 1, height: 1).GetField(0, 0, level: 0);
            ice.SetOwnerWithoutNotify(field);
            _ = field.AddHexSprite(ice, hexNumber: 0);
            ice.MeltIce();
            Assert.Null(ice.Owner);
        }
        finally
        {
            if (ice.Owner is not null)
            {
                ice.Dispose();
            }

            map.Dispose();
        }
    }

    private static MapContainer AttachContainer(GameMap map, int width, int height)
    {
        MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = map };
        MapLevel level = new(container);
        level.CreateMapFieldList(width, height: height);
        container.Width = width;
        container.Height = height;
        container.LevelCount = 1;
        map.MapContainer = container;
        IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);
        return container;
    }

    private static void DrawGrid(GameMap map, Dib16Surface surface)
    {
        LockedSurface locked = default;
        Assert.Equal(GraphicsResult.Ok, surface.Lock(ref locked));
        try
        {
            map.DrawGrid(locked);
        }
        finally
        {
            _ = surface.Unlock();
        }
    }

    private static bool AnyPixelSet(Dib16Surface surface)
    {
        for (int y = 0; y < surface.Height; y++)
        {
            for (int x = 0; x < surface.Width; x++)
            {
                if (surface.GetPixelInfo(x, y) != 0)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Records each Show. The fixture has no Flags.ILB pixels, and the grid still calls Show on flag 7.
    private sealed class RecordingFlag(CustomImageLibrary owner) : LibraryImage(owner)
    {
        public int Shows { get; private set; }

        [SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "LibraryImage.Show requires the coordinates and the surface, and this override only counts the call.")]
        public override void Show(int x, int y, in LockedSurface lockedSurface) => Shows += 1;

        // LibraryImage.Dispose looks the image class up in the catalog. This stand-in is not registered.
        public override void Dispose()
        {
        }
    }

    private sealed class OneHexBuilder(StructureResource resource) : StructureConstructionControl(null!)
    {
        public override StructureResource StructureResource(Troop troop) => resource;
    }

    // A walking troop. The location comes from the army that owns it.
    private sealed class WalkingTroop(CustomNode? owner) : Troop(owner)
    {
        private int _hitPoints = 10;

        public override int Moves => 40;

        public override int GetMovePoints() => 40;

        public override int GetHitPoints() => _hitPoints;

        public override void SetHitPoints(sbyte value) => _hitPoints = value;

        public override int GetHits() => 10;

        public override int UnitGraphicsResourceIndex => 0;

        public override MoveTypes GetMoveTypes() => MoveTypes.Walking;

        public override int GetAbilityLevel(AbilityId abilityId) => 0;

        public override int GetUnitMoraleValue(PlayerId? player, int independentRelation) => 0;
    }
}
