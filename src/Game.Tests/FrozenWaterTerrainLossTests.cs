using Aow.Engine.Nodes;
using Aow.Game.Draw;
using Aow.Game.World;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

/// <summary>
/// Freeze Water leaves a field as ice, from a terrain-giving map object, with a frozen-water sprite on it.
/// GameMap.Remove of that object re-reads the field and sends a terrain notice with no terrain.
/// The sprite disposes and the field keeps no ice.
/// The cast sweep still clears disk sprites through ClearDiskSprites from PrepareOpenDisk,
/// from the Raise Terrain branch, from PrepareRejuvenate and from EnsureSwimmer.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class FrozenWaterTerrainLossTests
{
    [Fact(DisplayName = "Removing the terrain object from a frozen field leaves no ice. Cast sweep disk clears: PrepareOpenDisk, Raise Terrain, PrepareRejuvenate, EnsureSwimmer.")]
    public void RemovingTheTerrainObjectFromAFrozenFieldLeavesNoIce()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        try
        {
            MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = map };
            MapLevel level = new(container);
            level.CreateMapFieldList(3, height: 3);
            container.Width = 3;
            container.Height = 3;
            container.LevelCount = 1;
            map.MapContainer = container;
            IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);

            MapObjectResource resource = new(null) { Holder = EngineFixture.Engine };
            resource.TerrainList.SetTerrain(0, value: (int)TerrainType.Water);
            IEngineAttachment.WalkAttachToEngine(resource, engine: EngineFixture.Engine);
            MapObject terrain = new(null) { Holder = EngineFixture.Engine };
            terrain.SetResource(resource);

            Assert.True(map.PlaceHex(terrain, hexX: 1, hexY: 1, L: 0));
            MapField field = container.GetField(1, 1, level: 0);
            Assert.Equal(TerrainType.Water, field.Terrain);

            // The freeze rewrite: the terrain object now answers ice, and the field follows it.
            terrain.SetTerrain(0, terrainNumber: (int)TerrainType.Ice);
            field.UpdateTerrain();
            Assert.Equal(TerrainType.Ice, field.Terrain);

            FrozenWaterHexSprite ice = new(null) { Holder = EngineFixture.Engine };
            Assert.True(map.PlaceHex(ice, hexX: 1, hexY: 1, L: 0));
            Assert.NotNull(field.FindOwnedHexSprite(typeof(FrozenWaterHexSprite)));

            GameMap gameMap = map;
            gameMap.Remove(terrain);

            Assert.Null(field.FindOwnedHexSprite(typeof(FrozenWaterHexSprite)));
            Assert.False(field.TryGetTerrain(out _));
        }
        finally
        {
            map.Dispose();
        }
    }
}
