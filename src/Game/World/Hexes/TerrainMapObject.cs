// Translated from Terrain.pas.
using Aow.Engine.Nodes;

using Aow.Game.Magic;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;
using static Aow.Rtl.DelphiRandom;

namespace Aow.Game.World.Hexes;

public partial class TerrainMapObject(CustomNode? owner) : MultiHexMapObject(owner)
{

    // Terrain.pas:65
    public new const int ClassId = 131_430;

    public override TerrainMapObjectResource Resource => GetResource<TerrainMapObjectResource>();

    // Terrain.pas:179
    public override bool CanChangeTerrain(in HexSpriteSenderInfo info) => this == info.Sender || Resource.TerrainList.GetTerrain(info.HexNumber).Value is null || (GetMostFrequentMapFieldTerrainType(defaultValue: Resource.TerrainList.GetTerrain(info.HexNumber).ToOriginal(), mapLevel: Owner.Owner, hexX: StoredHexX, hexY: StoredHexY) == info.MapField.TerrainNumber && CanChangeOwnTerrain(info.HexNumber));

    // Terrain.pas:195
    public override void ChangeTerrain(in HexSpriteTerrainInfo info)
    {
        int terrainType = Resource.TerrainList.GetTerrain(info.HexNumber).ToOriginal();
        if (terrainType >= 0 && terrainType != info.TerrainNumber)
        {
            int newTerrainType = GetMostFrequentMapFieldTerrainType(defaultValue: Resource.TerrainList.GetTerrain(info.HexNumber).ToOriginal(), mapLevel: Owner.Owner, hexX: StoredHexX, hexY: StoredHexY);
            if (newTerrainType != terrainType)
            {
                TerrainMapObjectResource? replacement = FindTerrainResource(newTerrainType.TruncateToByte());
                if (replacement is not null)
                {
                    MapField oldOwner = Owner;
                    RemoveFromMap();
                    SetResource(replacement);
                    Owner = oldOwner;
                    _ = PlaceOnMap();
                    if (Resource.Level <= 15)
                    {
                        // The terrain changes on the map that the engine runs.
                        Resource.Engine.HexSpriteMap!.StaticSceneInvalid = true;
                    }

                    OverrideTerrain();
                }
                else
                {
                    Dispose();
                }
            }
        }
    }

    public override void ClearTerrain(MapFieldVisit visit)
    {
        if (Resource.TerrainList.GetTerrain(visit.HexNumber).Value is not null)
        {
            ClearTerrain(visit.Field, hexNumber: visit.HexNumber);
        }
        else
        {
            if (visit.HexNumber == 0)
            {
                Dispose();
            }
        }
    }

    public virtual sbyte? GetDecorationType(MapFieldVisit visit)
    {
        if (Resource.TerrainList.GetTerrain(visit.HexNumber).Value is not null)
        {
            sbyte decorationType = (sbyte)Resource.DecorationType;
            return decorationType == -1 ? null : decorationType;
        }

        return null;
    }

    // Terrain.pas:291
    public override bool PlaceHex(MapContainer mapContainer, int hexX, int hexY, int hexLevel)
    {
        bool result = base.PlaceHex(mapContainer, hexX, hexY, hexLevel);
        if (result && !EditMode)
        {
            OverrideTerrain();
        }

        return result;
    }

    // Terrain.pas:226
    public virtual void ClearTerrain(MapField? mapField, int hexNumber)
    {
        if (Resource.TerrainList.UsedTerrain() > 1)
        {
            TerrainMapObjectResource? replacement = null;
            MapObjectResourceList resources = GetResourceList(Resource.Engine);
            foreach (CatalogSlot<MapObjectResource> resourceRow in CatalogSequence.Reverse<MapObjectResource>(resources))
            {
                if (resourceRow.Entry is TerrainMapObjectResource terrainResource
                    && terrainResource.EngineClass.ClassId == Resource.EngineClass.ClassId
                    && terrainResource.DecorationType == Resource.DecorationType
                    && terrainResource.TerrainType == Resource.TerrainType
                    && terrainResource.TerrainList.UsedTerrain() == 1
                    && terrainResource.TerrainList.GetTerrain(0).Value is not null
                    && GetOverlay(0) == terrainResource.TerrainList.GetOverlay(0))
                {
                    replacement = terrainResource;
                    break;
                }
            }

            if (replacement is not null)
            {
                int hexX = HexX;
                int hexY = HexY;
                int hexLevel = HexLevel;
                GameMap map = Owner.Owner.Map;
                TerrainList terrainList = Resource.TerrainList;
                Dispose();
                int last = terrainList.Count - 1;
                int x = default;
                int y = default;
                for (int keptHexNumber = 0; keptHexNumber <= last; keptHexNumber += 1)
                {
                    if (terrainList.GetTerrain(keptHexNumber).Value is not null && keptHexNumber != hexNumber)
                    {
                        HexGeometry.CenterHexNumberToHex(hexX, hexY, hexNumber: keptHexNumber, ref x, ref y);
                        _ = replacement.PlaceResourceUser(map, x.TruncateToSByte(), y.TruncateToSByte(), hexLevel.TruncateToSByte());
                    }
                }
            }
            else
            {
                Dispose();
            }
        }
        else
        {
            Dispose();
        }
    }

    // Terrain.pas:70
    public virtual TerrainMapObjectResource? FindDecorationResource(int decorationType)
    {
        DelphiList<TerrainMapObjectResource> candidates = [];
        MapObjectResourceList resources = GetResourceList(Resource.Engine);
        foreach (CatalogSlot<MapObjectResource> resourceRow in CatalogSequence.Forward<MapObjectResource>(resources))
        {
            if (resourceRow.Entry is TerrainMapObjectResource terrainResource)
            {
                TerrainMapObjectResource resource = terrainResource;
                if (resource.EngineClass.ClassId == Resource.EngineClass.ClassId && resource.TerrainType == Resource.TerrainType && resource.DecorationType == decorationType && resource != Resource && resource.TerrainList.CompareTerrain(Resource.TerrainList, mode: TerrainCompareModes.SameOverlayType))
                {
                    _ = candidates.Add(resource);
                }
            }
        }

        TerrainMapObjectResource? result;
        if (candidates.Count != 0)
        {
            int random = Random(candidates.Count);
            result = candidates.List[random];
        }
        else
        {
            result = null;
        }
        return result;
    }

    // Terrain.pas:160
    public bool CanChangeOwnTerrain(int hexNumber)
    {
        bool result = true;
        MapLevel level = Owner.Owner;
        int count = TerrainCount;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, StoredHexX, StoredHexY, radius: 0);
        while (walk.HexNumber < count && result)
        {
            if (walk.HexNumber != hexNumber && GetTerrain(walk.HexNumber).Value is not null && walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
            {
                result = level.GetField(walk.X, walk.Y).CanChangeTerrain(this);
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        return result;
    }
}
