
using Aow.Rtl;

namespace Aow.Game.Host;

public interface IDisplayEvents
{
    void MouseDown(MouseButton button, ShiftStates shift, int x, int y) { }

    void MouseUp(MouseButton button, ShiftStates shift, int x, int y) { }

    void MouseMove(ShiftStates shift, int x, int y) { }

    // Positive steps are a roll away from the user. A port addition the original does not have.
    void MouseWheel(int steps, ShiftStates shift, int x, int y) { }

    // The fingers moved the map by this many pixels of the image. A port addition the original does not have.
    void Pan(int x, int y) { }

    // What one finger moves when it starts to move at this point. A port addition the original does not have.
    FingerDrag DragAt(int x, int y) => default;

    void DoubleClick() { }

    void KeyDown(ushort key, ShiftStates shift) { }

    void KeyUp(int key, ShiftStates shift) { }

    void KeyPress(byte character) { }

    void Resize(int width, int height) { }

    /// <summary>The desktop changed, or the window moved onto another display. Full screen sizes
    /// and the video dialog's full screen list are read from the desktop again.</summary>
    void DesktopChanged() { }

    void FocusChanged(bool active) { }

    bool CloseRequested() => true;
}
