// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Game.World.Map;

namespace Aow.Game.World.Structures;

public class IncomeSource(CustomNode? owner) : EngineObject(owner)
{

    // Player.PAS:202
    public virtual string Name() => "";

    // Player.PAS:207
    public virtual int Income() => 0;

    // Player.PAS:212
    public virtual MapCoordinate Location => MapCoordinate.None;

    // Player.PAS:219
    public virtual void CenterToLocation()
    {
        MapCoordinate location = Location;
        int x = location.X;
        int y = location.Y;
        int mapLevel = location.MapLevel;
        if (x != -1)
        {
            GetEngine().StrategicMap.CenterViewTo(x, y, mapLevel);
            GetEngine().StrategicMap.PlayCenterAnimation(x, y, L: mapLevel);
        }
    }
}
