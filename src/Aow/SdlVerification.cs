using Aow.Game.Draw;
using Aow.Game.Host;
using Aow.Platform;
using Aow.Rtl;
using SDL;
using static SDL.SDL3;

namespace Aow;

internal static unsafe class SdlVerification
{
    public static int Run()
    {
        Environment.SetEnvironmentVariable("SDL_VIDEODRIVER", value: "dummy");
        for (int iteration = 0; iteration < 2; iteration++)
        {
            using SdlDisplayHost display = new("OpenAoW verification", hidden: true);
            display.VSync = true;
            display.VSync = false;
            if (display.VSync)
            {
                throw new InvalidOperationException("Vsync stayed on.");
            }

            Sink sink = new();
            display.PumpEvents(sink);
            sink.Reset();
            int count;
            SDL_Window** windows = SDL_GetWindows(&count);
            if (count != 1)
            {
                throw new InvalidOperationException("Expected one SDL window.");
            }

            SDL_WindowID id = SDL_GetWindowID(windows[0]);
            SDL_free(windows);
            LockedSurface surface = new() { Width = 32, Height = 24, Pitch = 68, BitCount = 16, PixelFormatId = PixelFormat.Rgb555, Data = new byte[68 * 24] };
            display.Present(surface);
            surface.Pitch = -68;
            surface.Data = new byte[68 * 24];
            surface.DataIndex = 68 * 23;
            display.Present(surface);
            surface.Width = 640;
            surface.Height = 480;
            surface.Pitch = 1280;
            surface.Data = new byte[1280 * 480];
            surface.DataIndex = 0;
            display.Present(surface);
            // Drain resize events from texture size changes before testing the queue.
            display.PumpEvents(sink);
            sink.Reset();
            Push(new SDL_Event { key = new SDL_KeyboardEvent { type = SDL_EventType.SDL_EVENT_KEY_DOWN, windowID = id, key = (SDL_Keycode)'a', scancode = (SDL_Scancode)4, mod = (SDL_Keymod)3 } });
            Push(new SDL_Event { key = new SDL_KeyboardEvent { type = SDL_EventType.SDL_EVENT_KEY_DOWN, windowID = id, key = (SDL_Keycode)'a', scancode = (SDL_Scancode)4, repeat = true } });
            Push(new SDL_Event { key = new SDL_KeyboardEvent { type = SDL_EventType.SDL_EVENT_KEY_UP, windowID = id, key = (SDL_Keycode)'a', scancode = (SDL_Scancode)4 } });
            Push(new SDL_Event { window = new SDL_WindowEvent { type = SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST, windowID = id } });
            Push(new SDL_Event { window = new SDL_WindowEvent { type = SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED, windowID = id } });
            display.PumpEvents(sink);
            if (sink.Keys != 2 || sink.KeyUps != 1 || sink.FocusChanges != 2)
            {
                throw new InvalidOperationException("SDL event translation failed.");
            }

            Verification.QueueClose();
            display.PumpEvents(sink);
            if (display.IsClosed || sink.CloseQueries != 1)
            {
                throw new InvalidOperationException("Close refusal failed.");
            }

            sink.AllowClose = true;
            Push(new SDL_Event { window = new SDL_WindowEvent { type = SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED, windowID = id } });
            display.PumpEvents(sink);
            if (!display.IsClosed || sink.CloseQueries != 2)
            {
                throw new InvalidOperationException("Close acceptance failed.");
            }

            bool rejected = Task.Run(() =>
            {
                try
                {
                    _ = display.ClientSize;
                    return false;
                }
                catch (InvalidOperationException)
                {
                    return true;
                }
            }).GetAwaiter().GetResult();
            if (!rejected)
            {
                throw new InvalidOperationException("The display accepted a call from another thread.");
            }
        }
        VerifyRgb555Expansion();
        Console.WriteLine("SDL PASS: two window lifecycles, vsync switch, positive and negative pitch, texture resize, key repeat, focus, close refusal and acceptance, thread ownership, 555 expansion equal to SDL_ConvertPixels");
        return 0;
    }

    /// <summary>
    /// The presenter expands 555 pixels itself. The screen keeps the colors SDL gave an XRGB1555
    /// texture only while the expansion equals SDL_ConvertPixels for every pixel value.
    /// </summary>
    private static void VerifyRgb555Expansion()
    {
        // One more than the 32,768 colors, so the row ends in a partial vector and the scalar tail runs.
        const int count = 32_769;
        ushort[] source = new ushort[count];
        for (int i = 0; i < count; i++)
        {
            source[i] = (ushort)(i % 32_768);
        }

        uint[] expanded = new uint[count];
        uint[] converted = new uint[count];
        Rgb555Expansion.ExpandRow(source, destination: expanded);
        fixed (ushort* sourcePixels = source)
        fixed (uint* convertedPixels = converted)
        {
            if (!SDL_ConvertPixels(width: count, height: 1, src_format: SDL_PixelFormat.SDL_PIXELFORMAT_XRGB1555, src: (nint)sourcePixels, src_pitch: count * 2, dst_format: SDL_PixelFormat.SDL_PIXELFORMAT_XRGB8888, dst: (nint)convertedPixels, dst_pitch: count * 4))
            {
                throw new InvalidOperationException(SDL_GetError());
            }
        }

        int matchingCount = expanded.AsSpan().CommonPrefixLength(converted);
        if (matchingCount != count)
        {
            throw new InvalidOperationException($"555 expansion of 0x{source[matchingCount]:X4} gave 0x{expanded[matchingCount]:X8}, SDL gives 0x{converted[matchingCount]:X8}.");
        }
    }

    private static void Push(SDL_Event ev)
    {
        if (!SDL_PushEvent(&ev))
        {
            throw new InvalidOperationException(SDL_GetError());
        }
    }

    private sealed class Sink : IDisplayEvents
    {
        public int Keys { get; private set; }
        public int KeyUps { get; private set; }
        public int FocusChanges { get; private set; }
        public int CloseQueries { get; private set; }
        public bool AllowClose { get; set; }

        public void Reset() => Keys = KeyUps = FocusChanges = CloseQueries = 0;

        public void KeyDown(ushort key, ShiftStates shift)
        {
            if (key != 'A')
            {
                throw new InvalidOperationException("Expected virtual key A.");
            }

            Keys++;
        }

        public void KeyUp(int key, ShiftStates shift) => KeyUps++;
        public void FocusChanged(bool active) => FocusChanges++;

        public bool CloseRequested()
        {
            CloseQueries++;
            return AllowClose;
        }
    }
}
