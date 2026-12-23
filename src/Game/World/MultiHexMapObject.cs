// Translated from HSEngine.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;
namespace Aow.Game.World;

// a map object that covers the hexagons of its terrain list around its main hexagon. FXhx, FYhx
// (the main hexagon, ids 3 and 4)
public class MultiHexMapObject(CustomNode? owner) : MapObject(owner)
{
    protected internal int StoredHexX { get; protected set; }
    protected internal int StoredHexY { get; protected set; }

    // MAPOBJ.PAS:923
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        StoredHexX = persister.UnsignedByte(name: "HexX", value: StoredHexX.TruncateToSByte());
        StoredHexY = persister.UnsignedByte(name: "HexY", value: StoredHexY.TruncateToSByte());
    }

    // MAPOBJ.PAS:900
    public override sbyte HexX => (sbyte)StoredHexX;

    // MAPOBJ.PAS:905
    public override sbyte HexY => (sbyte)StoredHexY;

    // MAPOBJ.PAS:910
    public override MapCoordinate MapCoordinate => new((sbyte)StoredHexX, (sbyte)StoredHexY, HexLevel);

    // MAPOBJ.PAS:915
    public override int GetShowPriority()
    {
        HexGeometry.HexToPixel(StoredHexX, StoredHexY, out int pixelX, out int pixelY);
        return Resource.ShowPriorityOffset + (pixelY << 13) + pixelX;
    }

    // MAPOBJ.PAS:944
    // { Connect adds the object to the fields of its terrain list around the main hexagon }
    public override void Connect()
    {
        if (!Status.Contains(MapObjectStatuses.PlacedOnMap))
        {
            Status |= MapObjectStatuses.PlacedOnMap;
            int count = TerrainCount;
            MapLevel mapLevel = Owner.Owner;
            HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, StoredHexX, StoredHexY, radius: 0);
            while (walk.HexNumber < count)
            {
                if (Covers(walk.HexNumber) && walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
                {
                    MapField mapField = mapLevel.GetField(walk.X, walk.Y);
                    if (mapField == Owner)
                    {
                        _ = mapField.RemoveHexSprite(this);
                    }

                    _ = mapField.AddHexSprite(this, walk.HexNumber);
                }

                HexNumberWalkData.WalkToNextHexNumber(ref walk);
            }
        }
    }

    // MAPOBJ.PAS:972
    public override void Disconnect()
    {
        if (Status.Contains(MapObjectStatuses.PlacedOnMap))
        {
            int count = TerrainCount;
            MapLevel mapLevel = Owner.Owner;
            Status &= ~MapObjectStatuses.PlacedOnMap;
            HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, StoredHexX, StoredHexY, radius: 0);
            while (walk.HexNumber < count)
            {
                if (Covers(walk.HexNumber) && walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
                {
                    _ = mapLevel.GetField(walk.X, walk.Y).RemoveHexSprite(this);
                }

                HexNumberWalkData.WalkToNextHexNumber(ref walk);
            }

            Owner = null;
        }
    }

    // MAPOBJ.PAS:930
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        HexGeometry.HexToPixel(StoredHexX, StoredHexY, out int pixelX, out int pixelY);
        if (Resource.ImageSequenceList is null)
        {
            // The offsets live on the multi-hex resource. Another resource throws, as the old cast did.
            MultiHexMapObjectResource placed = GetResource<MultiHexMapObjectResource>();
            ImageDraw.Required(Resource.ImageLibrary, index: 0).Show(pixelX - pixelXSurface + placed.ImageOffsetX, pixelY - pixelYSurface + placed.ImageOffsetY, lockedSurface);
        }
        else
        {
            Resource.ShowComplexImage(pixelX - pixelXSurface, pixelY - pixelYSurface, lockedSurface, index: 0, offset: (uint)(pixelX + pixelY));
        }
    }

    // MAPOBJ.PAS:995
    public override bool PlaceOnMap()
    {
        if (!Status.Contains(MapObjectStatuses.PlacedOnMap))
        {
            Connect();
            int count = TerrainCount;
            MapLevel mapLevel = Owner.Owner;
            if (Level <= 15)
            {
                HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, StoredHexX, StoredHexY, radius: 0);
                while (walk.HexNumber < count)
                {
                    if (Covers(walk.HexNumber) && walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
                    {
                        mapLevel.Map.InvalidateStaticScene(walk.X, walk.Y, Owner.HexLevel);
                    }

                    HexNumberWalkData.WalkToNextHexNumber(ref walk);
                }
            }

            if (!EditMode)
            {
                int hexNumberToRadius = HexGeometry.HexNumberToRadius(count);
                mapLevel.Map.TerrainChangedRadius(StoredHexX, StoredHexY, L: mapLevel.HexLevel.TruncateToSByte(), radius: hexNumberToRadius);
            }
        }

        return true;
    }

    // MAPOBJ.PAS:1023
    public override void RemoveFromMap()
    {
        if (Status.Contains(MapObjectStatuses.PlacedOnMap))
        {
            MapLevel mapLevel = Owner.Owner;
            Disconnect();
            if (!mapLevel.Map.Status.Contains(HexSpriteMapStatuses.Destroying))
            {
                int count = TerrainCount;
                HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, StoredHexX, StoredHexY, radius: 0);
                while (walk.HexNumber < count)
                {
                    FootprintCell<TerrainType> terrainType = GetTerrain(walk.HexNumber);
                    FootprintCell<OverlayType> overlayType = GetOverlay(walk.HexNumber);
                    if ((terrainType.IsCovered || overlayType.IsCovered) && walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
                    {
                        MapField mapField = mapLevel.GetField(walk.X, walk.Y);
                        if (terrainType.Value is not null || overlayType.Value is not null)
                        {
                            mapField.UpdateTerrain();
                        }

                        if (Level <= 15)
                        {
                            mapLevel.Map.InvalidateStaticScene(walk.X, walk.Y, mapLevel.HexLevel);
                        }
                    }

                    HexNumberWalkData.WalkToNextHexNumber(ref walk);
                }

                int hexNumberToRadius = HexGeometry.HexNumberToRadius(count);
                mapLevel.Map.TerrainChangedRadius(StoredHexX, StoredHexY, L: mapLevel.HexLevel.TruncateToSByte(), radius: hexNumberToRadius);
            }
        }
    }

    // MAPOBJ.PAS:1122
    public override bool CanSelect(int pixelX, int pixelY)
    {
        // A sprite is picked on the map that the engine runs.
        if (Resource.Engine.HexSpriteMap!.Status.Contains(HexSpriteMapStatuses.Editting))
        {
            HexGeometry.PixelToHex(pixelX, vertical: pixelY, out int hexX, out int hexY);
            int hexNumber = HexGeometry.DeltaHexToHexNumber(Owner.HexX, Owner.HexY, hexX, hexY);
            return hexNumber < Resource.TerrainList.Count && (Resource.TerrainList.GetTerrain(hexNumber).Value is not null || Resource.TerrainList.GetOverlay(hexNumber).Value is not null);
        }
        else
        {
            return false;
        }
    }

    // MAPOBJ.PAS:1096
    public override bool CanPlace(MapContainer mapContainer, int hexX, int hexY, int hexLevel)
    {
        bool result = true;
        int count = Resource.TerrainList.Count;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, hexX, hexY, radius: 0);
        while (result && walk.HexNumber < count)
        {
            FootprintCell<TerrainType> terrainType = GetTerrain(walk.HexNumber);
            FootprintCell<OverlayType> overlayType = GetOverlay(walk.HexNumber);
            if ((terrainType.Value is not null || overlayType.Value is not null) && walk.X >= 0 && walk.Y >= 0 && walk.X < mapContainer.Width && walk.Y < mapContainer.Height)
            {
                HexSprite? hexSprite = mapContainer.GetField(walk.X, walk.Y, hexLevel).GetMaxLevelNoneTransparentHexSprite();
                result = hexSprite is null || CanPlaceOnHexSprite(hexSprite);
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        return result && mapContainer.Map.CanChangeTerrain(this, hexX, hexY, hexLevel, terrain: Resource.TerrainList);
    }

    // MAPOBJ.PAS:1138
    public override bool PlaceHex(MapContainer mapContainer, int hexX, int hexY, int hexLevel)
    {
        StoredHexX = hexX;
        StoredHexY = hexY;
        return base.PlaceHex(mapContainer, hexX, hexY, hexLevel);
    }

    // MAPOBJ.PAS:1214
    public virtual void SortMapFields()
    {
        MapLevel mapLevel = Owner.Owner;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, StoredHexX, StoredHexY, radius: 0);
        while (true)
        {
            int terrainCount = TerrainCount;
            if (!(walk.HexNumber < terrainCount))
            {
                break;
            }

            if ((GetTerrain(walk.HexNumber).Value is not null || GetOverlay(walk.HexNumber).Value is not null) && walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                // The original skips the bounds for a hex with terrain (deviations.md section 129).
                mapLevel.GetField(walk.X, walk.Y).Sort();
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }
    }

    // MAPOBJ.PAS:1091
    public virtual bool CanPlaceOnHexSprite(HexSprite hexSprite) => hexSprite.Level < 10;

    // MAPOBJ.PAS:1146
    // { The terrain type that most of the fields under the object have (the counts of Default win ties) }
    public virtual int GetMostFrequentMapFieldTerrainType(MapLevel mapLevel, int hexX, int hexY, int defaultValue)
    {
        Span<byte> counts = stackalloc byte[128];
        int result = defaultValue;
        TerrainList terrainList = Resource.TerrainList;
        if (result < 0)
        {
            result = 0;
        }

        counts.Clear();
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, hexX, hexY, radius: 0);
        while (walk.HexNumber < terrainList.Count)
        {
            if ((terrainList.GetTerrain(walk.HexNumber).Value is not null || GetOverlay(walk.HexNumber).Value is not null) && walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                // A field without a terrain yet does not count (MAPOBJ.PAS:1146 skips the -1).
                if (mapLevel.GetField(walk.X, walk.Y).TryGetTerrain(out TerrainType fieldTerrain))
                {
                    int terrainType = fieldTerrain.ToOriginal();
                    counts[terrainType] = (byte)(counts[terrainType] + 1);
                    if (counts[terrainType] > counts[result])
                    {
                        result = terrainType;
                    }
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        return defaultValue >= 0 && counts[result] == counts[defaultValue] ? defaultValue : result;
    }

    // MAPOBJ.PAS:1059
    public void UpdateTerrain(MapLevel mapLevel, int hexX, int hexY)
    {
        int count = Resource.TerrainList.Count;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, hexX, hexY, radius: 0);
        while (walk.HexNumber != count)
        {
            if ((GetTerrain(walk.HexNumber).Value is not null || GetOverlay(walk.HexNumber).Value is not null) && walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                mapLevel.GetField(walk.X, walk.Y).UpdateTerrain();
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }
    }

    // MAPOBJ.PAS:1075
    public void UpdateMapFields(MapLevel mapLevel, int hexX, int hexY)
    {
        int count = Resource.TerrainList.Count;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, hexX, hexY, radius: 0);
        while (walk.HexNumber != count)
        {
            if ((GetTerrain(walk.HexNumber).Value is not null || GetOverlay(walk.HexNumber).Value is not null) && walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                mapLevel.GetField(walk.X, walk.Y).UpdateMapField();
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }
    }

    // MAPOBJ.PAS:1178
    public void OverrideTerrain()
    {
        Span<sbyte> terrainAndOverlay = stackalloc sbyte[2];
        MapLevel mapLevel = Owner.Owner;
        int count = TerrainCount;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, StoredHexX, StoredHexY, radius: 0);
        while (walk.HexNumber < count)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                int terrain = GetTerrain(walk.HexNumber).ToOriginal();
                terrainAndOverlay[0] = (sbyte)terrain;
                int overlay = GetOverlay(walk.HexNumber).ToOriginal();
                terrainAndOverlay[1] = (sbyte)overlay;
                MapField mapField = mapLevel.GetField(walk.X, walk.Y);
                if (terrainAndOverlay[0] >= 0)
                {
                    mapField.SetTerrain(TerrainType.FromOriginal(terrainAndOverlay[0]));
                }

                if (terrainAndOverlay[1] >= 0)
                {
                    mapField.OverlayType = OverlayType.FromOriginal(terrainAndOverlay[1]);
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        HexNumberWalkData.InitializeHexNumberWalk(out walk, StoredHexX, StoredHexY, radius: 0);
        while (walk.HexNumber < count)
        {
            if ((GetTerrain(walk.HexNumber).Value is not null || GetOverlay(walk.HexNumber).Value is not null) && walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                // The original skips the bounds for a hex with terrain (deviations.md section 129).
                mapLevel.GetField(walk.X, walk.Y).TerrainChanged();
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }
    }
}
