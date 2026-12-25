using Aow.Game.Draw;

namespace Aow.Game.Host;

public interface IDisplayHost
{
    (int Width, int Height) ClientSize { get; }
    (int Width, int Height) DesktopSize => ClientSize;
    /// <summary>The smallest image the toolkit is laid out for in a window, the original's 640 by 480 unless the run lowers or raises it. Full screen keeps 640 by 480.</summary>
    (int Width, int Height) MinimumImage => (640, 480);
    /// <summary>The full screen sizes to offer, or null for the fixed list.</summary>
    IReadOnlyList<(int Width, int Height)>? FullscreenSizes => null;

    void ResizeImage(int width, int height) { }

    bool Fullscreen { get; set; }

    /// <summary>Records that the player chose the display mode. A host with nothing to save does nothing.</summary>
    void NoteDisplayModeChosenByPlayer() { }

    void Present(in LockedSurface backSurface);

    /// <summary>Shows a window that stayed hidden through startup. The first frame is presented after this returns. A host with nothing to show does nothing.</summary>
    void Reveal() { }

    (int X, int Y, bool Inside) PointerPosition();

    /// <summary>False while a finger is the pointer. The game then draws no cursor, and the point still counts.</summary>
    bool CursorShown => true;

    bool HasFocus { get; }

    void PumpEvents(IDisplayEvents sink);

    /// <summary>Runs one input handler. The playable host catches it. Every other host runs it.</summary>
    void CallInputHandler(Action handler) => handler();

    void ShowSystemCursor(bool show);

    /// <summary>True while an on-screen keyboard serves a text field. A host with a real keyboard never shows one.</summary>
    bool TextInputShown => false;

    /// <summary>Opens the on-screen keyboard for a text field between these rows of the image.</summary>
    void ShowTextInput(int top, int bottom) { }

    void HideTextInput() { }
}
