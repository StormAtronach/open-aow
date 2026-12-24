// Translated from HSEngine.pas.
using Aow.Engine.Nodes;

using Aow.Game.Draw;

namespace Aow.Game.World.Map;

// the base of the terrain hexagons
public class AbstractHexagon(CustomNode? owner) : MapObject(owner)
{
    public new const int ClassId = 65_904;

    // MAPOBJ.PAS:682
    public override int Level => 0;

    // MAPOBJ.PAS:671
    public override int GetShowPriority()
    {
        int pixelX = (Owner.HexX * 32) + 8;
        int pixelY = ((Owner.HexX & 1) * 16) + (Owner.HexY * 32);
        return pixelX + (pixelY << 13);
    }

    // MAPOBJ.PAS:704. The guard compares original numbers, as MAPOBJ.PAS:709 does: Keep and an empty notice are
    // both -1, so the body stays idle where the original did. A notice with no terrain is not a replacement
    // candidate (issue 548, docs/specs/deviations.md section 56), so a value cell stays as it is.
    public override void ChangeTerrain(in HexSpriteTerrainInfo message)
    {
        if (message.HexNumber == 0 && message.TerrainNumber >= 0 && GetTerrain(0).ToOriginal() != message.TerrainNumber)
        {
            MapObjectResourceTerrainControl? control = Resource.TerrainControl;
            if (control is not null)
            {
                MapObjectResource? replacement = control.GetRandomResource(classId: Resource.EngineClass.ClassId, terrainType: message.TerrainNumber);
                if (replacement is not null)
                {
                    SetResource(replacement);
                    UpdateTransitions();
                    int hexLevel = HexLevel;
                    int hexY = HexY;
                    int hexX = HexX;
                    // A hexagon changes on the map that the engine runs.
                    Resource.Engine.HexSpriteMap!.MapContainer.Map.InvalidateStaticScene(hexX, hexY, hexLevel);
                }
                else
                {
                    int hexLevel = HexLevel;
                    int hexY = HexY;
                    int hexX = HexX;
                    // The test above found the control.
                    _ = Resource.TerrainControl!.Place(Owner.Owner.Owner, hexX, hexY, L: hexLevel, terrainType: message.TerrainNumber);
                }
            }
        }
    }

    // MAPOBJ.PAS:728
    public override void TerrainChanged(in HexSpriteTerrainInfo message) => ChangeTerrain(message);

    public override void ClearTerrain(MapFieldVisit visit) { }

    // MAPOBJ.PAS:698
    public override void Activate()
    {
        base.Activate();
        UpdateTransitions();
    }

    // MAPOBJ.PAS:691
    public override void SetResource(MapObjectResource resource)
    {
        base.SetResource(resource);
        if (Status.Contains(MapObjectStatuses.Activated))
        {
            UpdateTransitions();
        }
    }

    // MAPOBJ.PAS:733
    public override bool CanPlace(MapContainer mapContainer, int hexX, int hexY, int hexLevel)
    {
        if (hexX >= 0 && hexY >= 0 && hexLevel >= 0 && hexX < mapContainer.Width && hexY < mapContainer.Height && hexLevel < mapContainer.LevelCount)
        {
            MapField mapField = mapContainer.GetField(hexX, hexY, hexLevel);
            HexSprite? hexSprite = mapField.GetMaxLevelNoneTransparentHexSprite();
            bool isPlaceable = hexSprite is null;
            if (!isPlaceable)
            {
                // The condition above holds for no sprite.
                bool canReplace = hexSprite!.Level < 10;
                if (!canReplace)
                {
                    canReplace = mapField.CanChangeTerrain(overlay: GetOverlay(0), sender: this, terrain: GetTerrain(0));
                }

                isPlaceable = canReplace && hexSprite is not AbstractBorderHexagon;
            }

            return isPlaceable;
        }
        else
        {
            return false;
        }
    }

    // MAPOBJ.PAS:750
    public override bool PlaceHex(MapContainer mapContainer, int hexX, int hexY, int hexLevel)
    {
        HexSprite? hexSprite = mapContainer.GetField(hexX, hexY, hexLevel).FindOwnedHexSprite(typeof(AbstractHexagon));
        hexSprite?.Dispose();

        bool result = base.PlaceHex(mapContainer, hexX, hexY, hexLevel);
        if (result)
        {
            UpdateTransitions();
        }

        return result;
    }

    // MAPOBJ.PAS:687
    public virtual void UpdateTransitions()
    {
    }
}
