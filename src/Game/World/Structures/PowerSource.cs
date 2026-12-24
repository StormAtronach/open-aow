// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Game.World.Map;

namespace Aow.Game.World.Structures;

public class PowerSource(CustomNode? owner) : EngineObject(owner)
{

    // Spells.PAS:1782
    public virtual string Name() => "";

    // Spells.PAS:1786
    public virtual int Power() => 0;

    // Spells.PAS:1790
    public virtual MapCoordinate GetLocation() => MapCoordinate.None;

    // Spells.PAS:1796
    public virtual void CenterToLocation()
    {
        MapCoordinate location = GetLocation();
        int x = location.X;
        int y = location.Y;
        int mapLevel = location.MapLevel;
        if (x != -1)
        {
            GetEngine().StrategicMap.CenterViewTo(x, y, mapLevel);
            GetEngine().StrategicMap.PlayCenterAnimation(x, y, L: mapLevel);
        }
    }

    // Spells.PAS:1826
    // AoW.exe
    public virtual void Select()
    {
    }
}
