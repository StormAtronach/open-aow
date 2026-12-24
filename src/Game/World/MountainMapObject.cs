// Translated from Mountain.pas.
using Aow.Engine.Nodes;
using Aow.Game.Draw;
using Aow.Game.World.Map;

namespace Aow.Game.World;

public class MountainMapObject(CustomNode? owner) : Hexes.Terrain(owner)
{

    // Mountain.pas:101
    public new const int ClassId = 131_432;

    // Mountain.pas:104
    public override FootprintCell<OverlayType> GetOverlay(int index)
    {
        FootprintCell<OverlayType> result = ((MapObject)this).Resource.TerrainList.Overlay[index];
        return result.Value is not null ? OverlayType.Mountain : result;
    }

    // Mountain.pas:110
    public override bool CanChangeTerrain(in HexSpriteSenderInfo info) => true;

    // Mountain.pas:136
    public override bool CanPlace(MapContainer mapContainer, int hexX, int hexY, int hexLevel)
    {
        int x = default;
        int y = default;
        int hexNumber = 0;
        bool isValid = true;
        TerrainList list = ((MapObject)this).Resource.TerrainList;
        while (isValid && hexNumber < list.Count)
        {
            if (list.Terrain[hexNumber].Value is not null || list.Overlay[hexNumber].Value is not null)
            {
                HexGeometry.CenterHexNumberToHex(hexX, hexY, hexNumber: hexNumber, ref x, ref y);
                if (x >= 0 && y >= 0 && x < mapContainer.Width && y < mapContainer.Height)
                {
                    MapField mapField = mapContainer.GetField(x, y, hexLevel);
                    HexSprite? hexSprite = mapField.GetMaxLevelNoneTransparentHexSprite();
                    isValid = hexSprite is not null && hexSprite.EngineClass.ClassId == ClassId
                        ? ValidMountainOverlap(mapField, overlay: list.Overlay[hexNumber].ToOriginal())
                        : hexSprite is null || hexSprite.Level < 10;
                }
            }

            hexNumber += 1;
        }

        return isValid && mapContainer.Map.CanChangeTerrain(this, hexX, hexY, hexLevel, terrain: ((MapObject)this).Resource.TerrainList);
    }

    // Mountain.pas:113. The original casts each child to TMapObject, then compares the virtual
    // ClassID with the mountain id. A child that is not a map object fails that compare and the
    // loop moves on. The field list also holds animations, so the port skips those with a pattern match.
    public bool ValidMountainOverlap(MapField mapField, int overlay)
    {
        bool isValid = true;
        int index = 0;
        while (index != mapField.Count && isValid)
        {
            if (mapField.GetChild(index) is MapObject hexSprite && hexSprite.EngineClass.ClassId == ClassId)
            {
                int hexNumberOfHexSprite = mapField.GetHexNumberOfHexSprite(hexSprite);
                FootprintCell<OverlayType> otherOverlay = hexSprite.Resource.TerrainList.Overlay[hexNumberOfHexSprite];
                isValid = !((otherOverlay.Value == OverlayType.Mountain && overlay == 0) || (otherOverlay.Value == OverlayType.DenseVegetation && overlay == 1));
            }

            index += 1;
        }

        return isValid;
    }
}
