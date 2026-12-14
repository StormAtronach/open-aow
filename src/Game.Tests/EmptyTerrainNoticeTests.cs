using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Animations;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Hexes;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;

namespace Aow.Game.Tests;

/// <summary>
/// A terrain notice with no terrain reaches the terrain hexagons and roads when their own answer at hex 0 is
/// Keep and no other sprite of the field gives a terrain. Keep comes from edit mode (MAPOBJ.PAS:138) or from a
/// resource cell stored as -1. The original reads the empty notice as -1. <c>TAoWHexagon.TerrainChanged</c>
/// (AoWHex.pas:141) and <c>TCombatHexagon.TerrainChanged</c> (CombatHex.pas:176) test <c>in [0, 6, 14]</c>,
/// which -1 falls outside. <c>TAbstractHexagon.ChangeTerrain</c> (MAPOBJ.PAS:709),
/// <c>TAoWHexagon.ChangeTerrain</c> (AoWHex.pas:123) and <c>TAbstractRoad.ChangeTerrain</c> (MAPOBJ.PAS:852)
/// compare -1 with -1 and do nothing, so the sprite stays and the field keeps no terrain. When the own cell
/// holds a terrain, those methods call GetRndResource and TList.Get raises at HSEngine.pas:4546
/// (docs/specs/deviations.md section 56). The port does not raise. The sprite stays and a road stays. The two senders are the editor's clear-terrain brush (<c>GameMap.ChangeTerrain</c> with -1) and
/// the removal of the object that gave the field its terrain. An army on that field answers
/// <c>CanChangeTerrain</c> from the stored number (Army.PAS:3063). A proc change over a cleared field hands
/// the stored number to the callback (HSMAP.PAS:384). A value answer against an empty notice does not
/// retarget the sprite. The notice is not a terrain, so the resource stays and the lookup is not read. A water notice at a hex
/// number other than 0 places that water, and <c>ChangeTerrain</c> at that hex number stays idle.
/// A proc change over a cleared field runs the product's terrain-changed callback, including the
/// Ice Storm form after a gate failure restores -1. A walking unit is invalid on terrain -1, so an army
/// with one refuses the clear-terrain brush and marks the unit on an empty notice.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class EmptyTerrainNoticeTests
{
    public enum SpriteKind
    {
        Hex,
        CombatHex,
        Road,
    }

    public enum KeepSource
    {
        EditMode,
        StoredKeep,
    }

    [Theory(DisplayName = "The clear-terrain brush leaves a terrain sprite whose own answer is Keep as it was")]
    [InlineData(SpriteKind.Hex, KeepSource.EditMode)]
    [InlineData(SpriteKind.Hex, KeepSource.StoredKeep)]
    [InlineData(SpriteKind.CombatHex, KeepSource.EditMode)]
    [InlineData(SpriteKind.CombatHex, KeepSource.StoredKeep)]
    [InlineData(SpriteKind.Road, KeepSource.EditMode)]
    [InlineData(SpriteKind.Road, KeepSource.StoredKeep)]
    public void TheClearTerrainBrushLeavesTheSpriteAsItWas(SpriteKind kind, KeepSource source)
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        try
        {
            MapContainer container = CreateOneFieldContainer(map);
            MapObjectResource resource = CreateResource(source == KeepSource.EditMode ? (int)TerrainType.Grass : -1);
            MapObject sprite = CreateSprite(kind, resource: resource, isEditMode: source == KeepSource.EditMode);
            Assert.True(sprite.GetTerrain(0) is { IsCovered: true, Value: null });

            GameMap gameMap = map;
            Assert.True(gameMap.PlaceHex(sprite, hexX: 0, hexY: 0, L: 0));
            MapField field = container.GetField(0, 0, level: 0);

            // The brush stores no terrain and sends the notice. Both phases carry no terrain.
            Assert.Equal(1, gameMap.ChangeTerrain(mapObject: null, X: 0, Y: 0, L: 0, radius: 0, terrainType: -1));

            Assert.False(field.TryGetTerrain(out _));
            Assert.Same(sprite, field.FindOwnedHexSprite(sprite.GetType()));
            Assert.Same(resource, sprite.Resource);
        }
        finally
        {
            map.Dispose();
        }
    }

    [Theory(DisplayName = "Removing the terrain object under an edit-mode terrain sprite leaves the sprite as it was")]
    [InlineData(SpriteKind.Hex)]
    [InlineData(SpriteKind.CombatHex)]
    [InlineData(SpriteKind.Road)]
    public void RemovingTheTerrainObjectLeavesAnEditModeSpriteAsItWas(SpriteKind kind)
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        try
        {
            MapContainer container = CreateOneFieldContainer(map);
            GameMap gameMap = map;
            MapObject terrain = new(null) { Holder = EngineFixture.Engine };
            terrain.SetResource(CreateResource((int)TerrainType.Grass));
            Assert.True(gameMap.PlaceHex(terrain, hexX: 0, hexY: 0, L: 0));
            MapField field = container.GetField(0, 0, level: 0);
            Assert.Equal(TerrainType.Grass, field.Terrain);

            MapObjectResource resource = CreateResource((int)TerrainType.Grass);
            MapObject sprite = CreateSprite(kind, resource: resource, isEditMode: true);
            Assert.True(gameMap.PlaceHex(sprite, hexX: 0, hexY: 0, L: 0));
            Assert.Equal(TerrainType.Grass, field.Terrain);

            // The re-read skips the sprite's Keep, so both phases of the notice carry no terrain.
            gameMap.Remove(terrain);

            Assert.False(field.TryGetTerrain(out _));
            Assert.Same(sprite, field.FindOwnedHexSprite(sprite.GetType()));
            Assert.Same(resource, sprite.Resource);
        }
        finally
        {
            map.Dispose();
        }
    }

    [Fact(DisplayName = "The clear-terrain brush with an army on the field clears the field")]
    public void TheClearTerrainBrushWithAnArmyOnTheFieldClearsIt()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        try
        {
            MapContainer container = CreateOneFieldContainer(map);
            MapObjectResource resource = CreateResource((int)TerrainType.Grass);
            MapObject sprite = CreateSprite(SpriteKind.Hex, resource: resource, isEditMode: true);
            GameMap gameMap = map;
            Assert.True(gameMap.PlaceHex(sprite, hexX: 0, hexY: 0, L: 0));

            // An empty army stays only while the map is in edit mode (Army.PAS:3030). No seated player and
            // no army player, so activation does not touch the player list. The army has no units, so
            // ValidTerrain(-1) is true (Army.PAS:1512) and the brush applies the clear. The notice then
            // ends an army update, and an empty army destroys itself (Army.PAS:2757).
            map.Status |= HexSpriteMapStatuses.Editting;
            map.SeatedPlayer = null;
            ArmyHexSprite army = new(null!) { Holder = EngineFixture.Engine };
            army.Army!.Player = null;
            Assert.True(gameMap.PlaceHex(army, hexX: 0, hexY: 0, L: 0));
            MapField field = container.GetField(0, 0, level: 0);
            Assert.Same(army, field.GetArmyHexSprite());

            Assert.Equal(1, gameMap.ChangeTerrain(mapObject: null, X: 0, Y: 0, L: 0, radius: 0, terrainType: -1));

            Assert.False(field.TryGetTerrain(out _));
            Assert.Null(field.GetArmyHexSprite());
            Assert.Same(sprite, field.FindOwnedHexSprite(sprite.GetType()));
            Assert.Same(resource, sprite.Resource);
        }
        finally
        {
            map.Dispose();
        }
    }

    [Fact(DisplayName = "The clear-terrain brush with a land unit on the field keeps the field and the unit")]
    public void TheClearTerrainBrushWithALandUnitOnTheFieldKeepsTheFieldAndTheUnit() => RunOnLandArmyMap((map, field) =>
    {
        // The field holds grass with no terrain-giving sprite, so a brush that applies leaves it empty, and
        // only a refusing gate restores grass.
        field.SetTerrain(TerrainType.Grass);
        (ArmyHexSprite army, LandUnit unit) = CreateLandArmy();
        Assert.True(map.PlaceHex(army, hexX: 0, hexY: 0, L: 0));
        Assert.True(army.Army!.Status.Contains(ArmyStatuses.Activated));

        // The brush stores -1. The army gate fails the water test and asks ValidTerrain (Army.PAS:3063 to
        // 3065). A walking unit has a non-empty move set, and the original reads cost -1 for terrain -1
        // there (Unit.PAS:1000), so the gate refuses. The brush restores grass and counts nothing
        // (HSMAP.PAS:316 to 319, 324).
        Assert.Equal(0, map.ChangeTerrain(mapObject: null, X: 0, Y: 0, L: 0, radius: 0, terrainType: -1));

        Assert.Equal(TerrainType.Grass, field.Terrain);
        Assert.Same(army, field.GetArmyHexSprite());
        Assert.Same(unit, army.Army.Units[0]);
    });

    [Fact(DisplayName = "A removal notice in the editor with a land unit on the field keeps the unit")]
    public void ARemovalNoticeInTheEditorWithALandUnitOnTheFieldKeepsTheUnit() => RunOnLandArmyMap((map, field) =>
    {
        MapObject terrain = new(null) { Holder = EngineFixture.Engine };
        terrain.SetResource(CreateResource((int)TerrainType.Grass));
        Assert.True(map.PlaceHex(terrain, hexX: 0, hexY: 0, L: 0));
        (ArmyHexSprite army, LandUnit unit) = CreateLandArmy();
        Assert.True(map.PlaceHex(army, hexX: 0, hexY: 0, L: 0));
        Assert.Equal(TerrainType.Grass, field.Terrain);
        Assert.True(army.Army!.Status.Contains(ArmyStatuses.Activated));

        // The removal leaves no terrain and the notice carries -1 to the activated army (Army.PAS:3072,
        // 3075). The walking unit reads cost -1 there, as every non-empty move set does in the original
        // (Unit.PAS:1000), so ValidateTerrainEx marks it (Army.PAS:730 to 731). The editor skips the
        // crush (Army.PAS:737), and Validate finds no unit at 0 hit points (Army.PAS:781, 798).
        map.Remove(terrain);

        Assert.False(field.TryGetTerrain(out _));
        Assert.Same(army, field.GetArmyHexSprite());
        Assert.Same(unit, army.Army.Units[0]);
        Assert.Equal(10, unit.GetHitPoints());
        Assert.False(unit.UnitStatus.Contains(UnitStatuses.Killed));
    });

    [Fact(DisplayName = "A proc terrain change over a cleared field hands -1 to the callback")]
    public void AProcChangeOverAClearedFieldHandsMinusOneToTheCallback()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        try
        {
            MapContainer container = CreateOneFieldContainer(map);
            GameMap gameMap = map;
            MapField field = container.GetField(0, 0, level: 0);
            Assert.False(field.TryGetTerrain(out _));
            sbyte seenTerrain = 0;
            sbyte seenOverlay = 0;

            int changed = gameMap.ChangeTerrain(
                mapObject: null,
                X: 0,
                Y: 0,
                L: 0,
                radius: 0,
                changeTerrainProc: (changedField, ref terrainType, in overlayType) =>
                {
                    Assert.Same(field, changedField);
                    seenTerrain = terrainType;
                    seenOverlay = overlayType;
                },
                terrainChangedProc: null);

            Assert.Equal((sbyte)-1, seenTerrain);
            Assert.Equal((sbyte)-1, seenOverlay);
            Assert.Equal(1, changed);
            Assert.False(field.TryGetTerrain(out _));
        }
        finally
        {
            map.Dispose();
        }
    }

    [Fact(DisplayName = "A value answer against an empty notice leaves the resource")]
    public void AValueAnswerAgainstAnEmptyNoticeLeavesTheResource()
    {
        AbstractHexagonResource resource = new(null!) { Holder = EngineFixture.Engine };
        resource.TerrainList.SetTerrain(0, value: (int)TerrainType.Grass);
        IEngineAttachment.WalkAttachToEngine(resource, engine: EngineFixture.Engine);
        AbstractHexagon hexagon = new(null!) { Holder = EngineFixture.Engine };
        hexagon.SetResource(resource);
        AbstractRoadResource roadResource = new(null!) { Holder = EngineFixture.Engine };
        roadResource.TerrainList.SetTerrain(0, value: (int)TerrainType.Grass);
        IEngineAttachment.WalkAttachToEngine(roadResource, engine: EngineFixture.Engine);
        AbstractRoad road = new(null!) { Holder = EngineFixture.Engine };
        road.SetResource(roadResource);
        try
        {
            // Grass against an empty notice differs (MAPOBJ.PAS:709). Terrain -1 is not a replacement
            // candidate, so neither sprite is retargeted and a road is not removed.
            HexSpriteTerrainInfo info = new() { HexNumber = 0 };
            hexagon.ChangeTerrain(info);
            road.ChangeTerrain(info);
            Assert.Same(resource, hexagon.Resource);
            Assert.Same(roadResource, road.Resource);
            Assert.Equal((int)TerrainType.Grass, resource.TerrainList.GetTerrain(0).ToOriginal());
            Assert.Equal((int)TerrainType.Grass, roadResource.TerrainList.GetTerrain(0).ToOriginal());

            info.HexNumber = 1;
            hexagon.ChangeTerrain(info);
            road.ChangeTerrain(info);
            Assert.Same(resource, hexagon.Resource);
            Assert.Same(roadResource, road.Resource);
        }
        finally
        {
            road.Dispose();
            hexagon.Dispose();
        }
    }

    [Fact(DisplayName = "A water notice at a hex number other than 0 places that water")]
    public void AWaterNoticeAtAHexNumberOtherThanZeroPlacesThatWater()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        HexControl control = EngineFixture.Engine.GamePack.HexControl;
        bool addedList = false;
        if (control.Resources!.Count == 0)
        {
            control.Resources.Add([]);
            addedList = true;
        }

        MapObjectResource waterResource = CreateResource((int)TerrainType.Water);
        control.RegisterResource(waterResource);
        try
        {
            MapContainer container = CreateOneFieldContainer(map);
            MapObjectResource grassResource = CreateResource((int)TerrainType.Grass);
            MapObject sprite = CreateSprite(SpriteKind.Hex, resource: grassResource, isEditMode: false);
            GameMap gameMap = map;
            Assert.True(gameMap.PlaceHex(sprite, hexX: 0, hexY: 0, L: 0));
            MapField field = container.GetField(0, 0, level: 0);
            Assert.Equal(TerrainType.Grass, field.Terrain);

            // AoWHex.pas:141 acts on water at every hex number and places that terrain (AoWHex.pas:147).
            HexSpriteTerrainInfo info = new()
            {
                MapField = field,
                HexNumber = 1,
                TerrainType = TerrainType.Water,
            };
            sprite.TerrainChanged(info);

            Assert.Equal(TerrainType.Water, field.Terrain);
            Assert.Same(waterResource, sprite.Resource);
            Assert.Same(sprite, field.FindOwnedHexSprite(sprite.GetType()));

            // The ChangeTerrain guard requires hex 0 (AoWHex.pas:123), so an empty notice at hex 1 stays idle.
            sprite.ChangeTerrain(new HexSpriteTerrainInfo { MapField = field, HexNumber = 1 });

            Assert.Equal(TerrainType.Water, field.Terrain);
            Assert.Same(waterResource, sprite.Resource);
        }
        finally
        {
            _ = control.Resources[0].Remove(waterResource);
            if (addedList)
            {
                control.Resources[0].Dispose();
                control.Resources.RemoveAt(0);
            }

            map.Dispose();
        }
    }

    [Fact(DisplayName = "A proc terrain change over a cleared field runs a product terrain-changed callback")]
    public void AProcChangeOverAClearedFieldRunsAProductTerrainChangedCallback()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        try
        {
            MapContainer container = CreateOneFieldContainer(map);
            GameMap gameMap = map;
            MapField field = container.GetField(0, 0, level: 0);
            Assert.False(field.TryGetTerrain(out _));
            FreezeWaterTokenEvent tokenEvent = new(null) { Holder = EngineFixture.Engine };

            // The change leaves -1. Freeze Water's callback tests the stored number
            // (GlobalTargetSpells.pas:661), and -1 falls outside the ice terrains, so the callback ends.
            int changed = gameMap.ChangeTerrain(
                mapObject: null,
                X: 0,
                Y: 0,
                L: 0,
                radius: 0,
                changeTerrainProc: static (changedField, ref terrainType, in overlayType) =>
                {
                    _ = changedField;
                    _ = terrainType;
                    _ = overlayType;
                },
                terrainChangedProc: tokenEvent.TerrainChanged);

            Assert.Equal(1, changed);
            Assert.False(field.TryGetTerrain(out _));
            Assert.Null(field.FindOwnedHexSprite<FrozenWaterHexSprite>());
        }
        finally
        {
            map.Dispose();
        }
    }

    [Fact(DisplayName = "An Ice Storm gate failure over a cleared field ends the terrain-changed callback")]
    public void AnIceStormGateFailureOverAClearedFieldEndsTheTerrainChangedCallback()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        try
        {
            MapContainer container = CreateOneFieldContainer(map);
            GameMap gameMap = map;
            MapObject border = new BorderHex(null!) { Holder = EngineFixture.Engine };
            border.SetResource(CreateResource(-1));
            border.EditMode = true;
            Assert.True(gameMap.PlaceHex(border, hexX: 0, hexY: 0, L: 0));
            MapField field = container.GetField(0, 0, level: 0);
            Assert.False(field.TryGetTerrain(out _));
            IceStorm storm = new(null) { Holder = EngineFixture.Engine };

            // The change answers snow. The border refuses at hex 0 (BorderHx.pas:95), the field returns
            // to -1, and the callback tests the stored number (Storms.pas:373).
            int changed = gameMap.ChangeTerrain(
                mapObject: null,
                X: 0,
                Y: 0,
                L: 0,
                radius: 0,
                changeTerrainProc: storm.ChangeStormTerrain,
                terrainChangedProc: storm.StormTerrainChanged);

            Assert.Equal(0, changed);
            Assert.False(field.TryGetTerrain(out _));
            Assert.Null(field.FindOwnedHexSprite<FrozenWaterHexSprite>());
            Assert.Same(border, field.FindOwnedHexSprite<BorderHex>());
        }
        finally
        {
            map.Dispose();
        }
    }

    // A walking troop. The walking bit makes a non-zero move set. A troop activates with no unit resource.
    private sealed class LandUnit(CustomNode? owner) : Troop(owner)
    {
        // A crush writes the hit points, so the value changes after construction.
        private int _hitPoints = 10;

        public override int Moves => 40;

        public override int GetMovePoints() => 40;

        public override int GetHitPoints() => _hitPoints;

        public override void SetHitPoints(sbyte value) => _hitPoints = value;

        public override int GetHits() => 10;

        // The test pack holds one graphics resource, at index 0.
        public override int UnitGraphicsResourceIndex => 0;

        public override MoveTypes GetMoveTypes() => MoveTypes.Walking;

        public override int GetAbilityLevel(AbilityId abilityId) => 0;

        public override int GetUnitMoraleValue(PlayerId? player, int independentRelation) => 0;
    }

    private static (ArmyHexSprite Army, LandUnit Unit) CreateLandArmy()
    {
        ArmyHexSprite army = new(null!) { Holder = EngineFixture.Engine };
        army.Army!.SetPlayer(null);
        LandUnit unit = new(null) { Holder = EngineFixture.Engine };
        Assert.True(army.Army.AddUnit(unit));
        return (army, unit);
    }

    // An editor map of one field, with a pack that holds one unit graphics resource, because the army sprite
    // asserts one on activation (Army.PAS:3027).
    private static void RunOnLandArmyMap(Action<GameMap, MapField> body)
    {
        using GamePack pack = GamePack.Create(null, holder: EngineFixture.Engine);
        using IDisposable packScope = EngineFixture.UsePack(pack);
        _ = new UnitGraphicsResource(pack.UnitGraphicsResources) { Holder = EngineFixture.Engine };
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        try
        {
            MapContainer container = CreateOneFieldContainer(map);
            map.Status |= HexSpriteMapStatuses.Editting;
            map.SeatedPlayer = null;
            body(map, container.GetField(0, 0, level: 0));
        }
        finally
        {
            map.Dispose();
        }
    }

    // One field, so no neighbour transition reads an image library.
    private static MapContainer CreateOneFieldContainer(StrategicMap map)
    {
        MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = map };
        MapLevel level = new(container);
        level.CreateMapFieldList(1, height: 1);
        container.Width = 1;
        container.Height = 1;
        container.LevelCount = 1;
        map.MapContainer = container;
        IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);
        return container;
    }

    private static MapObjectResource CreateResource(int terrainNumber)
    {
        MapObjectResource resource = new(null) { Holder = EngineFixture.Engine };
        resource.TerrainList.SetTerrain(0, value: terrainNumber);
        IEngineAttachment.WalkAttachToEngine(resource, engine: EngineFixture.Engine);
        return resource;
    }

    // The editor switches edit mode on before it places, so the placement skips CanPlace (MAPOBJ.PAS:346).
    private static MapObject CreateSprite(SpriteKind kind, MapObjectResource resource, bool isEditMode)
    {
        MapObject sprite = kind switch
        {
            SpriteKind.Hex => new Hex(null!) { Holder = EngineFixture.Engine },
            SpriteKind.CombatHex => new CombatHex(null!) { Holder = EngineFixture.Engine },
            SpriteKind.Road => new Road(null!) { Holder = EngineFixture.Engine },
            _ => throw new ArgumentOutOfRangeException(paramName: nameof(kind), actualValue: kind, message: null),
        };
        sprite.SetResource(resource);
        if (isEditMode)
        {
            sprite.EditMode = true;
        }

        return sprite;
    }
}
