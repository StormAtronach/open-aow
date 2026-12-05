#nullable disable warnings
using Aow.Game.Draw;
using Aow.Game.Host;

namespace Aow.Game.UI.Dialogs;

public sealed partial class VideoDialog
{
    public void ApplyMode()
    {
        if (!ModeChanged || GameHost.MainForm is not { } form)
        {
            return;
        }

        bool full = form.Display.Host.Fullscreen;
        if (_fullScreen == ScreenMode.Windowed || !full)
        {
            ChangeResolution(0, 0);
        }
        else if (_fullScreen == ScreenMode.Title && UI.Engine.Registry.GetAllowResolutionSwitches())
        {
            ChangeResolution(_sceneWidth, _sceneHeight);
        }
        else
        {
            ChangeResolution(DisplayWidth, DisplayHeight);
        }

        ModeChanged = false;
    }

    // AoWVideoDlg.pas:150. A size switches the full screen to it, or switches the window to full
    // screen. No size switches full screen to the window, whose back surfaces follow its size. The
    // port's one controller serves both modes, and the host's full screen flag tells them apart.
    public void ChangeResolution(int width, int height)
    {
        IGameHost? form = GameHost.MainForm;
        if (form is null)
        {
            return;
        }

        Display display = form.Display;
        if (width != 0)
        {
            if (display.Host.Fullscreen)
            {
                if (width != display.BackSurfaceWidth || height != display.BackSurfaceHeight)
                {
                    display.ResizeBackSurfaces(width, height);
                    UI.MapWindow.MapViewer?.ResetStaticSurface();
                    if (Window.Visible)
                    {
                        Window.FreeBackSurface();
                    }
                }
            }
            else
            {
                // The swap handler sizes the full screen (AoWUnit.pas:448, FullscreenSize).
                _ = display.SwapDisplayController();
            }
        }
        else if (display.Host.Fullscreen)
        {
            _ = display.SwapDisplayController();
        }
        else
        {
            (int clientWidth, int clientHeight) = display.Host.ClientSize;
            display.ResizeBackSurfaces(clientWidth, clientHeight);
        }

        UpdateModes();
        UI.General.ResetLayout();
    }

    /// <summary>The size a switch to full screen takes (AoWUnit.pas:448 `DisplaySwapDC`): the scene
    /// size when resolution switches are allowed, else the chosen display size.</summary>
    public (int Width, int Height) FullscreenSize()
        => UI.Engine.Registry.GetAllowResolutionSwitches() && _sceneWidth > 0 && _sceneHeight > 0
            ? (_sceneWidth, _sceneHeight)
            : (DisplayWidth, DisplayHeight);

    public int CurrentMode()
    {
        if (GameHost.MainForm is not { } form || !form.Display.Host.Fullscreen)
        {
            return 0;
        }

        for (int i = 0; i < _displayModes.Count; i++)
        {
            if (_displayModes.Items[i].Width == form.Display.BackSurfaceWidth && _displayModes.Items[i].Height == form.Display.BackSurfaceHeight)
            {
                return i + 1;
            }
        }

        return 0;
    }
}
