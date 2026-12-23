using Aow.Game.Draw;

namespace Aow.Game.World.Map;

public sealed partial class HexSpriteSelection
{
    public bool CanSelectLocation(int pixelX, int pixelY, int mapLevel)
    {
        HexGeometry.PixelToHex(pixelX, vertical: pixelY, out int hexX, out int hexY);
        bool result;
        if (hexX >= 0 && Owner.MapContainer.Width > hexX && Owner.MapContainer.Height > hexY && hexY >= 0)
        {
            MapField mapField = Owner.MapContainer.GetField(hexX, hexY, mapLevel);
            int index = mapField.Count;
            result = false;
            while (!result && index != 0)
            {
                index -= 1;
                result = mapField.HexSpriteList[index].CanSelect(pixelX, pixelY);
            }
        }
        else
        {
            return false;
        }

        return result;
    }

    public void SelectLocation(int pixelX, int pixelY, int mapLevel)
    {
        HexGeometry.PixelToHex(pixelX, vertical: pixelY, out int hexX, out int hexY);
        // Off-map coordinates return before GetField (docs/specs/deviations.md section 80).
        if (hexX < 0 || hexY < 0 || hexX >= Owner.MapContainer.Width || hexY >= Owner.MapContainer.Height)
        {
            return;
        }

        MapField mapField = Owner.MapContainer.GetField(hexX, hexY, mapLevel);
        int index = FindLocationHexSpriteIndex(mapField) - 1;
        HexSprite? hexSprite = null;
        if (index < 0)
        {
            index = mapField.Count - 1;
        }

        int remainingCount = mapField.Count;
        while (remainingCount != 0 && hexSprite is null)
        {
            hexSprite = mapField.HexSpriteList[index];
            if (!hexSprite.CanSelect(pixelX, pixelY))
            {
                hexSprite = null;
            }

            remainingCount -= 1;
            index -= 1;
            if (index < 0)
            {
                index = mapField.Count - 1;
            }
        }

        if (hexSprite is not null)
        {
            if (LocationHexSprite.IndexOf(hexSprite) == -1)
            {
                UnselectLocation();
                SelectLocationHexSprite(hexSprite);
            }
        }
    }

    public int FindLocationHexSpriteIndex(MapField mapField)
    {
        int result = -1;
        if (LocationHexSprite.Count != 0)
        {
            int index = 0;
            HexGeometry.HexToPixel(mapField.HexX, mapField.HexY, out int pixelX, out int pixelY);
            while (result == -1 && index != mapField.Count)
            {
                HexSprite? hexSprite = mapField.HexSpriteList[index];
                if (hexSprite.CanSelect(pixelX, pixelY))
                {
                    if (LocationHexSprite.IndexOf(hexSprite) != -1)
                    {
                        result = index;
                    }
                }

                index += 1;
            }
        }

        return result;
    }
}
