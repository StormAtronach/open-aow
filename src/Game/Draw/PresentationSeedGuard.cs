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
    /// Runs a picture and restores the game seed and the defenders seed of the engine's world map. A
    /// picture without an engine has no seed to protect.
    /// </summary>
    public static void ProtectGameSeed(GameEngine? engine, Action picture)
    {
        if (GateSwitches.EmulateOriginalBugs || engine is null)
        {
            picture();
            return;
        }

        DelphiRandomGenerator generator = engine.Random;
        int savedSeed = generator.Seed;
        StrategicMap? map = engine.StrategicMapOrNull;
        int savedDefenders = map is null ? 0 : map.DefendersSeed;
        try
        {
            picture();
        }
        finally
        {
            generator.Seed = savedSeed;
            RestoreDefenders(map, defenders: savedDefenders);
        }
    }

    /// <summary>
    /// Runs a map preview. Port mode restores the game seed and the picture seed afterwards.
    /// Emulation leaves the preview's original seed writes in place.
    /// </summary>
    public static T ProtectPreview<T>(GameEngine engine, Func<T> preview)
    {
        if (GateSwitches.EmulateOriginalBugs)
        {
            return preview();
        }

        DelphiRandomGenerator generator = engine.Random;
        int savedSeed = generator.Seed;
        int savedPicture = PresentationRandom.GetSeed(emulate: false);
        try
        {
            return preview();
        }
        finally
        {
            generator.Seed = savedSeed;
            PresentationRandom.SetSeed(savedPicture, emulate: false);
        }
    }

    /// <summary>
    /// Runs recorded combat actions on one private stream. Each entry swaps in the replay seed
    /// and each exit saves it and restores the live seeds. Emulation runs the actions directly.
    /// </summary>
    public static void ProtectCombatReplay(GameEngine? engine, ref int replaySeed, ref bool replayStarted, Action replay)
    {
        if (GateSwitches.EmulateOriginalBugs || engine is null)
        {
            replay();
            return;
        }

        DelphiRandomGenerator generator = engine.Random;
        int savedSeed = generator.Seed;
        StrategicMap? map = engine.StrategicMapOrNull;
        int savedDefenders = map is null ? 0 : map.DefendersSeed;
        bool savedContinuation = map is not null && map.ReplaySeedContinuation;
        try
        {
            if (!replayStarted)
            {
                replaySeed = savedSeed;
                replayStarted = true;
            }

            generator.Seed = replaySeed;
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
            replaySeed = generator.Seed;
            if (map is not null)
            {
                map.ReplaySeedContinuation = savedContinuation;
                map.SynchronizeEnd();
            }

            generator.Seed = savedSeed;
            RestoreDefenders(map, defenders: savedDefenders);
        }
    }

    /// <summary>Runs a replay action that takes one argument without closing over an in parameter.</summary>
    public static void ProtectCombatReplay<T>(GameEngine? engine, ref int replaySeed, ref bool replayStarted, T argument, Action<T> replay)
        => ProtectCombatReplay(engine, replaySeed: ref replaySeed, replayStarted: ref replayStarted, replay: () => replay(argument));

    private static void RestoreDefenders(StrategicMap? map, int defenders)
    {
        if (map is null)
        {
            return;
        }

        map.DefendersSeed = defenders;
    }
}
