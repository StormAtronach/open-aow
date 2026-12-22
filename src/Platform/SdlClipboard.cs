using Aow.Rtl.Host;

namespace Aow.Platform;

internal sealed unsafe class SdlClipboard : IClipboardService
{
    public string Text
    {
        get
        {
            byte* text = SDL.SDL3.Unsafe_SDL_GetClipboardText();
            try
            {
                return SDL.SDL3.PtrToStringUTF8(text) ?? "";
            }
            finally
            {
                SDL.SDL3.SDL_free((IntPtr)text);
            }
        }
    }
}
