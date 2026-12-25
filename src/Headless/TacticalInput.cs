using Aow.Game.Combat;
using Aow.Game.World.Map;

namespace Aow.Headless;

internal static class TacticalInput
{
    public static void Install(StrategicMap world, HexSpriteMapViewer viewer)
    {
        world.CombatMapCreated += (_, _) =>
        {
            CombatMap combat = world.CombatMap!; // The event comes after the map has its combat map.
            viewer.HexSpriteMap = combat;
            // TTBWindow.TCTurnButtonAnimDone completes the turn banner before CPU input.
            combat.TurnChanged += (_, _) => combat.EndTurnPending = true;
        };
        world.CombatMapDestroyed += (_, _) => viewer.HexSpriteMap = world;
    }
}
