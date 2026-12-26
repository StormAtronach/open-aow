using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Game;

/// <summary>
/// The game generator that sounds and pictures draw from under
/// <see cref="GateSwitches.EmulateOriginalBugs"/>. The original has one generator for the process, and
/// a picture draws from it without knowing its game. The port's own sound and picture generators
/// belong to the thread and start again with each new engine on it, so this one follows the newest
/// engine of the thread too. Without the switch nothing reads it, and rule code never does.
/// </summary>
internal static class EmulationRandom
{
    [field: ThreadStatic]
    internal static DelphiRandomGenerator Generator
    {
        get => field ?? throw new InvalidOperationException("An emulated sound or picture draw needs an engine that was created on its thread.");
        set;
    }
}
