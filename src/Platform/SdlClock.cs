using Aow.Rtl.Host;
using static SDL.SDL3;

namespace Aow.Platform;

public sealed class SdlClock : IClock
{
    public DateTime Now => DateTime.Now;
    public DateTime UtcNow => DateTime.UtcNow;
    public uint TickCount => unchecked((uint)(SDL_GetTicksNS() / 1_000_000));
    public double ElapsedMilliseconds => SDL_GetTicksNS() / 1_000_000.0;

    // Pan experiment: AOW_PAN_WAIT=sdl sleeps the whole wait with SDL_DelayPrecise, =timer waits once
    // on a high-resolution waitable timer. Neither spins.
    private static readonly string? s_waitMode = Environment.GetEnvironmentVariable("AOW_PAN_WAIT");

    [ThreadStatic]
    private static nint s_timer;

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint CreateWaitableTimerExW(nint attributes, nint name, uint flags, uint access);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetWaitableTimer(nint timer, ref long dueTime, int period, nint completion, nint argument, bool resume);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(nint handle, uint milliseconds);

    public void WaitUntil(double deadline)
    {
        if (s_waitMode == "sdl")
        {
            double left = deadline - ElapsedMilliseconds;
            if (left > 0)
            {
                SDL_DelayPrecise((ulong)(left * 1_000_000));
            }

            return;
        }

        if (s_waitMode == "timer")
        {
            double left = deadline - ElapsedMilliseconds;
            if (left > 0)
            {
                if (s_timer == 0)
                {
                    // CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS
                    s_timer = CreateWaitableTimerExW(0, name: 0, flags: 0x2, access: 0x1F_0003);
                }

                long due = -(long)(left * 10_000);
                if (SetWaitableTimer(s_timer, dueTime: ref due, period: 0, completion: 0, argument: 0, resume: false))
                {
                    _ = WaitForSingleObject(s_timer, milliseconds: 0xFFFF_FFFF);
                }
            }

            return;
        }

        double remaining = deadline - ElapsedMilliseconds;
        if (remaining > 2)
        {
            SDL_DelayPrecise((ulong)((remaining - 2) * 1_000_000));
        }

        while (ElapsedMilliseconds < deadline)
        {
            Thread.SpinWait(16);
        }
    }

    public void WaitMilliseconds(int milliseconds)
    {
        if (milliseconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(milliseconds));
        }

        if (milliseconds == 0)
        {
            _ = Thread.Yield();
            return;
        }
        ulong end = SDL_GetTicksNS() + ((ulong)milliseconds * 1_000_000);
        if (milliseconds == 1)
        {
            SDL_DelayPrecise(1_000_000);
            return;
        }
        if (milliseconds > 2)
        {
            SDL_DelayPrecise((ulong)(milliseconds - 2) * 1_000_000);
        }

        while (SDL_GetTicksNS() < end)
        {
            Thread.SpinWait(16);
        }
    }
}

/// <summary>The deadline starts at the last completed frame. Slow frames never accumulate debt.</summary>
public sealed class FramePacer(IClock clock, int frameRate = 30)
{
    private readonly int _frameTime = frameRate > 0 ? 1000 / frameRate : throw new ArgumentOutOfRangeException(nameof(frameRate));
    private double _last = clock.ElapsedMilliseconds;

    public void Wait()
    {
        clock.WaitUntil(_last + _frameTime);
        _last = clock.ElapsedMilliseconds;
    }
}
