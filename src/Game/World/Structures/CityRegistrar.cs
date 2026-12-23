
using Aow.Game.AI;

using Aow.Game.World.Map;

namespace Aow.Game.World.Structures;

public sealed class CityRegistrar
{
    // City.pas:3306
    public static void MapLoaded(object? sender, GameMapEventArgs e)
    {
        StrategicMap? strategicMap = e.Map.FindEngine()?.StrategicMapOrNull;
        if (strategicMap is not null && e.Map == strategicMap)
        {
            strategicMap.AIPlayerActionManager.RegisterClasses([AIPlayerActionClass.Of<CityAIPlayerAction>()]);
        }
    }

    internal static void SubscribeMapLoaded(GameEngine engine) => engine.HexSpriteMapLoaded += MapLoaded;
}
