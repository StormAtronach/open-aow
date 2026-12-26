using System.Runtime.CompilerServices;
using static Aow.Rtl.RtlHost;

namespace Aow.Rtl;

/// <summary>
/// Delphi 3's random number generator (<c>Random</c> and <c>RandSeed</c> of the System unit). The
/// original has one for the process. The port has one for each game engine, so two games in one
/// process draw independent streams. The order of the draws inside a game is the original's.
/// </summary>
public sealed class DelphiRandomGenerator
{
    // A draw writes the seed without the events of an assignment, so the field stands outside the property.
    private int _seed;

    /// <summary>Observes each assignment of the seed and each draw. The oracle's trace subscribes here.</summary>
    public Action<RandomTraceEvent>? Trace { get; set; }

    /// <summary>Runs after each assignment of the seed and before <see cref="Trace"/>. Its failure stays out of the game.</summary>
    public Action? SeedAssigned { get; set; }

    /// <summary>The seed that <see cref="Randomize"/> assigns in place of the time, or null.</summary>
    public int? FixedSeed { get; set; }

    /// <summary>True when <see cref="Randomize"/> leaves the seed alone. <see cref="FixedSeed"/> comes first.</summary>
    public bool IsRandomizeSuppressed { get; set; }

    /// <summary>The state of the generator (<c>RandSeed</c>).</summary>
    public int Seed
    {
        get => _seed;
        [MethodImpl(MethodImplOptions.NoInlining)]
        set
        {
            int before = _seed;
            _seed = value;
            if (SeedAssigned is { } seedAssigned)
            {
                try
                {
                    seedAssigned();
                }
                catch (Exception error)
                {
                    HostLog.FallbackAtCallSite(Logger, error: error);
                }
            }

            Trace?.Invoke(new("seed", Argument: null, Result: value, before, After: value));
        }
    }

    /// <summary>A draw from 0 to below <paramref name="range"/> (<c>Random(Range)</c>).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public int Next(int range)
    {
        int before = _seed;
        _seed = unchecked((_seed * 0x0808_8405) + 1);
        int result = (int)(((ulong)(uint)_seed * (uint)range) >> 32);
        Trace?.Invoke(new("random", Argument: range, result, before, After: _seed));
        return result;
    }

    /// <summary>A draw from 0 to below 1 (<c>Random</c> without an argument).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public double NextDouble()
    {
        int before = _seed;
        _seed = unchecked((_seed * 0x0808_8405) + 1);
        double result = (uint)_seed * (1.0 / 4_294_967_296.0);
        Trace?.Invoke(new("random", Argument: null, result, before, After: _seed));
        return result;
    }

    // SYSTEM.PAS:1647 uses GetSystemTime, which returns UTC.
    /// <summary>Assigns the seed from the time of day of the host's clock (<c>Randomize</c>).</summary>
    public void Randomize()
    {
        if (FixedSeed is int fixedSeed)
        {
            Seed = fixedSeed;
        }
        else if (!IsRandomizeSuppressed)
        {
            Seed = (int)Clock.UtcNow.TimeOfDay.TotalMilliseconds;
        }
    }
}
