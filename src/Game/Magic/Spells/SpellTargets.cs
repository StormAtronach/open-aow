#nullable disable warnings

using Aow.Game.Session;

namespace Aow.Game.Magic.Spells;

internal static class SpellTargets
{

    internal static void NotifySpellSphere(PlayerId? player, MagicSphere sphere, GameEngine engine)
        => IMasteryWatcher.WalkNotifyMasterySpellCastBelow(engine.StrategicMap, caster: player, sphere: sphere);
}
