// Translated from IndependentAG.pas.
using Aow.Game.World.Map;

namespace Aow.Game.AI.Groups;

public sealed class IndependentRegistrar
{
    // IndependentAG.pas:136
    public static void MapLoaded(object? sender, GameMapEventArgs e)
    {
        StrategicMap strategicMap = e.Map.GetEngine().StrategicMap;
        if (e.Map == strategicMap)
        {
            strategicMap.AIGroupManager.RegisterAIGroupClasses([AIGroupClass.Of<GuardAIGroup>(), AIGroupClass.Of<GuardAreaAIGroup>(), AIGroupClass.Of<PatrolAIGroup>(), AIGroupClass.Of<RefugeAIGroup>(), AIGroupClass.Of<RaidAIGroup>(), AIGroupClass.Of<ScoutAIGroup>()]);
        }
    }

    internal static void SubscribeMapLoaded(GameEngine engine) => engine.HexSpriteMapLoaded += MapLoaded;
}
