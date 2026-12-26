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

            bool isCompatible = true;
            int hexNumber = resource.TerrainList.Count;
            while (isCompatible && hexNumber != 0)
            {
                hexNumber--;
                int overlay = resource.TerrainList.GetOverlay(hexNumber).ToOriginal();
                isCompatible = overlay < 0 || overlay == overlayType;
            }
            if (isCompatible)
            {
                _ = candidates.Add(resource);
            }
        }
        TerrainMapObjectResource? result = candidates.Count == 0 ? null : candidates[TerrainResourcePick(candidates.Count)];
        return result;
    }

    // A caller with no map draws the direct game seed. The resource reached its engine before this
    // pick, because its candidates come from the lists of that engine's pack. A caller outside a
    // synchronized step draws the direct game seed as the original does, because a picture
    // such as the city preview builds terrain outside play. Play inside a synchronized step
    // draws through the map.
    private int TerrainResourcePick(int count)
    {
        StrategicMap? map = Resource.EngineOrNull?.StrategicMapOrNull;
        return map is null || !map.Synchronized ? Resource.GetEngine().Random.Next(count) : map.PortRandom(count);
    }
}
