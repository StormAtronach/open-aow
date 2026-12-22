#nullable disable warnings
using Aow.Game.Magic;
using Aow.Game.World.Map;

using Aow.Rtl;

namespace Aow.Game.World.Hexes;

public partial class TerrainMapObject
{
    public virtual TerrainMapObjectResource? FindTerrainResource(int terrainType)
    {
        DelphiList<TerrainMapObjectResource> candidates = [];
        MapObjectResourceList resources = GetResourceList(Resource.Engine);
        foreach (CatalogSlot<MapObjectResource> resourceRow in CatalogSequence.Forward<MapObjectResource>(resources))
        {
            MapObjectResource child = resourceRow.Entry;
            if (child is not TerrainMapObjectResource resource || resource.EngineClass.ClassId != Resource.EngineClass.ClassId)
            {
                continue;
            }

            if (resource.DecorationType == Resource.DecorationType &&
                resource.TerrainType == terrainType && resource != Resource &&
                resource.TerrainList.CompareTerrain(Resource.TerrainList,
                    mode: TerrainCompareModes.SameOverlayType))
            {
                _ = candidates.Add(resource);
            }
        }
        TerrainMapObjectResource? result = candidates.Count == 0 ? null : candidates[TerrainResourcePick(candidates.Count)];
        return result;
    }

    public TerrainMapObjectResource? FindCompatibleResource(int terrainType, int overlayType, int decorationType)
    {
        DelphiList<TerrainMapObjectResource> candidates = [];
        MapObjectResourceList resources = GetResourceList(Resource.Engine);
        foreach (CatalogSlot<MapObjectResource> resourceRow in CatalogSequence.Forward<MapObjectResource>(resources))
        {
            MapObjectResource child = resourceRow.Entry;
            if (child is not TerrainMapObjectResource resource || resource.EngineClass.ClassId != Resource.EngineClass.ClassId)
            {
                continue;
            }

            if (decorationType != -1 && resource.DecorationType != decorationType)
            {
                continue;
            }

            if (resource.TerrainType != terrainType || resource == Resource ||
                !resource.TerrainList.CompareTerrain(Resource.TerrainList, mode: default))
            {
                continue;
            }

            bool compatible = true;
            int j = resource.TerrainList.Count;
            while (compatible && j != 0)
            {
                j--;
                int overlay = resource.TerrainList.GetOverlay(j).ToOriginal();
                compatible = overlay < 0 || overlay == overlayType;
            }
            if (compatible)
            {
                _ = candidates.Add(resource);
            }
        }
        TerrainMapObjectResource? result = candidates.Count == 0 ? null : candidates[TerrainResourcePick(candidates.Count)];
        return result;
    }

    // A caller with no engine or no map draws the direct game seed. A caller outside a
    // synchronized step draws the direct game seed as the original does, because a picture
    // such as the city preview builds terrain outside play. Play inside a synchronized step
    // draws through the map.
    private int TerrainResourcePick(int count)
    {
        StrategicMap map = Resource.Engine?.StrategicMap;
        return map is null || !map.Synchronized ? DelphiRandom.Random(count) : map.PortRandom(count);
    }
}
