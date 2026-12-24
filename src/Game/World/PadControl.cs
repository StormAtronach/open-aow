// Translated from AoWE.pas.
using Aow.Engine.Collections;
using Aow.Engine.Nodes;

using Aow.Game.World.Terrain;

namespace Aow.Game.World;

// { Interface declaration run owned by P5. }
// pad resources, terrain types
public sealed class PadControl : ControlStyleObject
{
    public List<MapObjectResource?> PadResources { get; }
    public BitList TerrainTypes { get; }

    // MoveT.PAS:3622
    public override void Dispose()
    {
        PadResources.Clear();
        base.Dispose();
    }

    // MoveT.PAS:3614
    public PadControl(CustomNode? owner) : base(owner)
    {
        TerrainTypes = [];
        PadResources = [];
        SetControlStyle(ControlStyles.FixedChild);
    }

    // MoveT.PAS:3629
    public MapObjectResource? GetPadResource(int padSize) => padSize < PadResources.Count ? PadResources[padSize] : null;

    // MoveT.PAS:3635
    public void SetPadResource(int padSize, MapObjectResource? resource)
    {
        while (PadResources.Count <= padSize)
        {
            PadResources.Add(null);
        }

        PadResources[padSize] = resource;
    }

    // MoveT.PAS:3641
    public void RegisterPadResource(MapObjectResource resource, int padSize)
    {
        if (GetPadResource(padSize) is null)
        {
            SetPadResource(padSize, resource);
        }
    }

    // MoveT.PAS:3646
    public void UnregisterPadResource(MapObjectResource resource, int padSize)
    {
        if (resource == GetPadResource(padSize))
        {
            SetPadResource(padSize, resource: null);
        }
    }

    // MoveT.PAS:3651
    public bool CanPlacePad(int x, int y, int mapLevel, int padSize)
    {
        MapObjectResource? resource = GetPadResource(padSize);
        bool result;
        if (resource is not null)
        {
            ImageLibraryTerrainMapObject pad = resource.CreateResourceUser<ImageLibraryTerrainMapObject>();
            result = pad.CanPlace(GetEngine().StrategicMap.MapContainer, x, y, mapLevel);
            pad.Dispose();
        }
        else
        {
            return false;
        }

        return result;
    }

    // MoveT.PAS:3666
    public ImageLibraryTerrainMapObject? PlacePad(int x, int y, int mapLevel, int padSize)
    {
        MapObjectResource? resource = GetPadResource(padSize);
        return resource?.PlaceResourceUser<ImageLibraryTerrainMapObject>(GetEngine().StrategicMap, x, y, mapLevel);
    }
}
