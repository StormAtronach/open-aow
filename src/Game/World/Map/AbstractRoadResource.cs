// Translated from HSEngine.pas.
using Aow.Engine.Nodes;

namespace Aow.Game.World.Map;

public class AbstractRoadResource(CustomNode? owner) : MapObjectResource(owner)
{

    // MAPOBJ.PAS:879
    public override void PlaceOptionsAfterChildren(PlaceOptionsQuery query)
    {
        base.PlaceOptionsAfterChildren(query);
        query.Options = PlaceOptions.Cursor | PlaceOptions.DropWhileDown;
    }

    // MAPOBJ.PAS:874
    public override void RegisterWithControlsAfterChildren()
    {
        base.RegisterWithControlsAfterChildren();
        RoadControl.RegisterResource(this);
    }

    // MAPOBJ.PAS:883
    public override MapObject? PlaceResourceUser(GameMap hexSpriteMap, int hexX, int hexY, int hexLevel)
    {
        // Every road resource has a user class.
        MapObject result = CreateResourceUser()!;
        HexGeometry.HexToPixel(hexX, hexY, out int pixelX, out int pixelY);
        pixelX += 16;
        pixelY += 16;
        if (!hexSpriteMap.Place(result, pixelX, pixelY, L: hexLevel))
        {
            result.Dispose();
            return null;
        }

        return result;
    }

    // MAPOBJ.PAS:869
    public virtual RoadControl RoadControl => Engine.GamePack.RoadControl;

    public override MapObjectResourceTerrainControl TerrainControl => RoadControl;
}
