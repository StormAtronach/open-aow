using Aow.Game.World.Map;
using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Game.Draw;

/// <summary>
/// Runs a picture that a rule generator builds. In port mode the game seed and
/// <see cref="StrategicMap.DefendersSeed"/> are put back afterwards. Under the emulation switch
/// the call runs as it does today and both seeds stay unrestored. The forward walk stops here.
/// </summary>
public static class PresentationSeedGuard
{
    public static void ProtectGameSeed(Action picture)
    {
        if (GateSwitches.EmulateOriginalBugs)
        {
            picture();
            return;
        }

        int savedSeed = DelphiRandom.RandSeed;
        StrategicMap? map = StrategicMap.Current;
        int savedDefenders = map is null ? 0 : map.DefendersSeed;
        try
        {
            picture();
        }
        finally
        {
            DelphiRandom.RandSeed = savedSeed;
            RestoreDefenders(map, defenders: savedDefenders);
        }
    }

    private static void RestoreDefenders(StrategicMap? map, int defenders)
    {
        if (map is null)
        {
            return;
        }

        map.DefendersSeed = defenders;
    }
}
