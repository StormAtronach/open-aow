// Translated from MainAG.pas.

using Aow.Game.World.Map;

namespace Aow.Game.AI.Groups;

// no fields. map-load registration callback
public sealed class MainRegistrar
{
    // MainAG.pas:115
    public static void MapLoaded(object? sender, GameMapEventArgs e)
    {
        StrategicMap strategicMap = e.Map.GetEngine().StrategicMap;
        if (e.Map == strategicMap)
        {
            strategicMap.AIGroupManager.RegisterAIGroupClasses([AIGroupClass.Of<PassiveAIGroup>(), AIGroupClass.Of<SuicidalAIGroup>(), AIGroupClass.Of<FortifyAIGroup>(), AIGroupClass.Of<TransportAIGroup>()]);
        }
    }

    internal static void SubscribeMapLoaded(GameEngine engine) => engine.HexSpriteMapLoaded += MapLoaded;
}
