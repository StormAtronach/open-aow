using Aow.Game.World.Map;
using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Game.Draw;

/// <summary>
/// Runs presentation code whose original path draws or writes rule seeds. The guards keep those
/// writes away from live game state in port mode and preserve the original writes under emulation.
/// </summary>
public static class PresentationSeedGuard
{
    /// <summary>
    /// Runs a picture of a game and restores the game seed and the defenders seed of its map. The
    /// map is null where the picture runs with no map.
    /// </summary>
    public static void ProtectGameSeed(StrategicMap? map, Action picture)
    {
        if (GateSwitches.EmulateOriginalBugs)
        {
            picture();
            return;
        }

        int savedSeed = DelphiRandom.RandSeed;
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

    /// <summary>
    /// Runs a map preview. Port mode restores the game seed and the picture seed afterwards.
    /// Emulation leaves the preview's original seed writes in place.
    /// </summary>
    public static T ProtectPreview<T>(Func<T> preview)
    {
        if (GateSwitches.EmulateOriginalBugs)
        {
            return preview();
        }

        int savedSeed = DelphiRandom.RandSeed;
        int savedPicture = PresentationRandom.GetSeed(emulate: false);
        try
        {
            return preview();
        }
        finally
        {
            DelphiRandom.RandSeed = savedSeed;
            PresentationRandom.SetSeed(savedPicture, emulate: false);
        }
    }

    /// <summary>
    /// Runs recorded combat actions on one private stream. Each entry swaps in the replay seed
    /// and each exit saves it and restores the live seeds. Emulation runs the actions directly.
    /// </summary>
    public static void ProtectCombatReplay(StrategicMap? map, ref int replaySeed, ref bool replayStarted, Action replay)
    {
        if (GateSwitches.EmulateOriginalBugs)
        {
            replay();
            return;
        }

        int savedSeed = DelphiRandom.RandSeed;
        int savedDefenders = map is null ? 0 : map.DefendersSeed;
        bool savedContinuation = map is not null && map.ReplaySeedContinuation;
        try
        {
            if (!replayStarted)
            {
                replaySeed = savedSeed;
                replayStarted = true;
            }

            DelphiRandom.RandSeed = replaySeed;
            if (map is not null)
            {
                map.DefendersSeed = replaySeed;
                map.ReplaySeedContinuation = true;
                map.SynchronizeBegin();
            }

            replay();
        }
        finally
        {
            replaySeed = DelphiRandom.RandSeed;
            if (map is not null)
            {
                map.ReplaySeedContinuation = savedContinuation;
                map.SynchronizeEnd();
            }

            DelphiRandom.RandSeed = savedSeed;
            RestoreDefenders(map, defenders: savedDefenders);
        }
    }

    /// <summary>Runs a replay action that takes one argument without closing over an in parameter.</summary>
    public static void ProtectCombatReplay<T>(StrategicMap? map, ref int replaySeed, ref bool replayStarted, T argument, Action<T> replay)
        => ProtectCombatReplay(map, replaySeed: ref replaySeed, replayStarted: ref replayStarted, replay: () => replay(argument));

    private static void RestoreDefenders(StrategicMap? map, int defenders)
    {
        if (map is null)
        {
            return;
        }

        map.DefendersSeed = defenders;
    }
}
