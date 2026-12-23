// Translated from IsoHex.pas.
using Aow.Engine.Nodes;

using Aow.Game.World.Map;

namespace Aow.Game.World.Hexes;

// DynamicLevel (26)
public class IsometricHexResource(CustomNode? owner) : AbstractHexagonResource(owner)
{
    // IsoHex.pas:305
    public override void PlaceOptionsAfterChildren(PlaceOptionsQuery query)
    {
        base.PlaceOptionsAfterChildren(query);
        query.Options = PlaceOptions.Brush | PlaceOptions.DropWhileDown;
    }

    // IsoHex.pas:268
    public new const int ClassId = 131_438;

    protected internal int DynamicLevel { get; protected init; } = 26;

    // IsoHex.pas:273
    public override MapObject? PlaceResourceUser(GameMap map, int hexX, int hexY, int hexLevel)
    {
        MapField mapField = map.MapContainer.GetField(hexX, hexY, hexLevel);
        // The lookup finds only IsometricHex, including a hex that derives from it.
        IsometricHex? found = mapField.FindOwnedHexSprite<IsometricHex>();
        MapObject? result = found;
        if (found is not null)
        {
            if (found.GetTerrain(0) != TerrainList.GetTerrain(0))
            {
                found.SetResource(this);
                mapField.UpdateTerrainType();
                found.UpdateTransitions();
            }
            else
            {
                found.SetResource(this);
            }

            map.InvalidateStaticScene(hexX, hexY, hexLevel);
        }
        else
        {
            // Every hexagon resource has a user class.
            result = CreateResourceUser()!;
            if (!map.PlaceHex(result, hexX, hexY, L: hexLevel))
            {
                result.Dispose();
                return null;
            }
        }

        return result;
    }
}
