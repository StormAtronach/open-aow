// Translated from HSEngine.pas.
using Aow.Engine.Nodes;

using Aow.Game.Draw;

namespace Aow.Game.World.Map;

// the base of roads and bridges
public class AbstractRoad(CustomNode? owner) : MapObject(owner)
{
    public new const int ClassId = 65_906;

    // MAPOBJ.PAS:803
    public override int Level => 10;

    // MAPOBJ.PAS:808
    public override int GetShowPriority()
    {
        int pixelX = (Owner.HexX * 32) + 8;
        int pixelY = ((Owner.HexX & 1) * 16) + (Owner.HexY * 32);
        return pixelX + (pixelY << 13) + 671_088_640;
    }

    // MAPOBJ.PAS:848. The guard compares original numbers, as MAPOBJ.PAS:852 does: Keep and an empty notice are
    // both -1, so the body stays idle where the original did. A notice with no terrain is not a replacement
    // candidate (issue 548, docs/specs/deviations.md section 56), so a value cell stays and the road is not removed.
    public override void ChangeTerrain(in HexSpriteTerrainInfo message)
    {
        if (message.HexNumber == 0 && message.TerrainNumber >= 0 && GetTerrain(0).ToOriginal() != message.TerrainNumber)
        {
            int classId = Resource.EngineClass.ClassId;
            // Every road resource has the control of the roads.
            MapObjectResource? replacement = Resource.TerrainControl!.GetRandomResource(terrainType: message.TerrainNumber, classId);
            if (replacement is not null)
            {
                SetResource(replacement);
                UpdateTransitions();
                int hexLevel = HexLevel;
                int hexY = HexY;
                int hexX = HexX;
                // A road changes on the map that the engine runs.
                Resource.Engine.HexSpriteMap!.MapContainer.Map.InvalidateStaticScene(hexX, hexY, hexLevel);
            }
            else
            {
                int hexLevel = HexLevel;
                int hexY = HexY;
                int hexX = HexX;
                if (Resource.TerrainControl.Place(Owner.Owner.Owner, hexX, hexY, L: hexLevel, terrainType: message.TerrainNumber) is null)
                {
                    Dispose();
                }
            }
        }
    }

    // MAPOBJ.PAS:843
    public override void NeighbourTerrainChanged(int hexNumber, in HexSpriteTerrainInfo message) => UpdateTransitions();

    // MAPOBJ.PAS:823
    public override void Activate() => UpdateTransitions();

    // MAPOBJ.PAS:828
    public override bool CanPlace(MapContainer mapContainer, int hexX, int hexY, int hexLevel)
    {
        bool isMatchingTerrain = hexX >= 0 && hexY >= 0 && hexLevel >= 0 && hexX < mapContainer.Width && hexY < mapContainer.Height && hexLevel < mapContainer.LevelCount;
        if (isMatchingTerrain)
        {
            // MAPOBJ.PAS:834 compares the field's number with the stored one, so a field with no terrain (-1)
            // takes a road whose cell stores -1.
            MapField mapField = mapContainer.GetField(hexX, hexY, hexLevel);
            isMatchingTerrain = Resource.TerrainList.GetTerrain(0).ToOriginal() == mapField.TerrainNumber;
        }
        if (isMatchingTerrain)
        {
            HexSprite? hexSprite = mapContainer.GetField(hexX, hexY, hexLevel).GetMaxLevelNoneTransparentHexSprite();
            return hexSprite is null || hexSprite.Level < 10 || hexSprite is AbstractRoad;
        }
        else
        {
            return false;
        }
    }

    // MAPOBJ.PAS:819
    public virtual void UpdateTransitions()
    {
    }
}
