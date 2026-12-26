using Aow.Rtl.Host;

namespace Aow.Game.Draw;

/// <summary>
/// The generator a picture draws with (issue 457, deviations.md section 15). Delphi's algorithm
/// on a seed of its own. <see cref="GameEngine.Create"/> sets that seed to 0 on its thread, and
/// only picture draws advance it. Under <see cref="GateSwitches.EmulateOriginalBugs"/> a draw and
/// a seed write use the game's generator (<see cref="EmulationRandom"/>), as in the original. Draw is
/// the verb for a picture and Pick stays the verb for a sound.
/// </summary>
public static class PresentationRandom
{
    // The .NET naming guide gives a thread-static field the t_ prefix. SoundRandom uses the same prefix.
    [ThreadStatic]
    private static int t_seed;

    /// <summary>Sets the calling thread's seed to 0, as a new game engine does.</summary>
    public static void Restart() => t_seed = 0;

    /// <summary>The presentation seed, or the game seed under the emulation switch.</summary>
    public static int Seed
    {
        get => GetSeed(emulate: GateSwitches.EmulateOriginalBugs);
        set => SetSeed(value, emulate: GateSwitches.EmulateOriginalBugs);
    }

    /// <summary>An index below <paramref name="count"/>.</summary>
    public static int Draw(int count) => Draw(count, emulate: GateSwitches.EmulateOriginalBugs);

    // The seed on either side of the switch, which the tests set without the process-wide switch.
    internal static int GetSeed(bool emulate) => emulate ? EmulationRandom.Generator.Seed : t_seed;

    // One write. Under emulation this is the traced seed setter of the game's generator, once.
    internal static void SetSeed(int seed, bool emulate)
    {
        if (emulate)
        {
            EmulationRandom.Generator.Seed = seed;
        }
        else
        {
            t_seed = seed;
        }
    }

    // The draw on either side of the switch.
    internal static int Draw(int count, bool emulate) => emulate ? EmulationRandom.Generator.Next(count) : Next(count);

    // Delphi's Random(range) on this generator's seed.
    private static int Next(int range)
    {
        t_seed = unchecked((t_seed * 0x08_08_84_05) + 1);
        return (int)(((ulong)(uint)t_seed * (uint)range) >> 32);
    }
}
