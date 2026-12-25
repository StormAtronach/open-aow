// Port addition (issue 624, docs/specs/deviations.md section 213).
using Aow.Rtl;

namespace Aow.Game.World.Map;

public sealed partial class StrategicMap
{
    /// <summary>
    /// Takes a battle that failed off the map, so the next one can start. It runs while the failure is on its way
    /// to the player, so a failure of the end itself is only logged.
    /// </summary>
    internal void EndFailedCombat()
    {
        try
        {
            DestroyCombat();
        }
        catch (Exception error)
        {
            HostLog.Fallback(RtlHost.Logger, error: error, location: nameof(EndFailedCombat));
        }

        try
        {
            // The end of a tactical battle releases its map. A battle that failed at its start does not get there.
            ReleaseCombatMap();
        }
        catch (Exception error)
        {
            HostLog.Fallback(RtlHost.Logger, error: error, location: nameof(EndFailedCombat));
        }
    }
}
