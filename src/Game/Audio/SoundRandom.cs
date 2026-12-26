using Aow.Rtl.Host;

namespace Aow.Game.Audio;

/// <summary>
/// The generator a sound effect picks its sample with, and a battle its song (issue 417,
/// deviations.md section 10). The original picked from the global RandSeed, which the AI reads, and
/// a move sound plays only on the frames its animation and the view select, state no save holds. So a resumed game drew a
/// different number of times than continuous play, and the AI's next draw changed. The port picks
/// from a generator of its own: Delphi's algorithm on a seed of its own, which a new game engine
/// sets to 0 on its thread and which only sound picks advance. Under
/// <see cref="GateSwitches.EmulateOriginalBugs"/> the pick draws from the game's
/// generator (<see cref="EmulationRandom"/>), as in the original.
/// </summary>
public static class SoundRandom
{
    [ThreadStatic]
    private static int t_seed;

    /// <summary>Sets the calling thread's seed to 0, as a new game engine does.</summary>
    public static void Restart() => t_seed = 0;

    /// <summary>A sample index below <paramref name="count"/>.</summary>
    public static int Pick(int count) => Pick(count, emulate: GateSwitches.EmulateOriginalBugs);

    // The pick on either side of the switch, which the tests set without the process-wide switch.
    internal static int Pick(int count, bool emulate) => emulate ? EmulationRandom.Generator.Next(count) : Next(count);

    // Delphi's Random(range) on this generator's seed.
    private static int Next(int range)
    {
        t_seed = unchecked((t_seed * 0x08_08_84_05) + 1);
        return (int)(((ulong)(uint)t_seed * (uint)range) >> 32);
    }
}
