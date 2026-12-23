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

        // Cleared before the work, so a throw leaves the flag clear and the next frame does not apply again
        // (deviations.md section 130).
        ModeChanged = false;
        bool full = form.Display.Host.Fullscreen;
        if (_fullScreen == ScreenMode.Windowed || !full)
        {
            ChangeResolution(0, 0);
        }
        else
        {
            (int width, int height) = FullscreenApplySize();
            ChangeResolution(width, height);
        }
    }

    private (int Width, int Height) FullscreenApplySize()
        => _fullScreen == ScreenMode.Title && UI.Engine.Registry.GetAllowResolutionSwitches()
            ? _isTitleScene
                ? FullscreenTitleSize()
                : FitToDesktop(_sceneWidth, _sceneHeight)
            : FitToDesktop(DisplayWidth, DisplayHeight);

    /// <summary>The full screen title scene's back surface, computed from the desktop at the call.
    /// With resolution switches it is W by 480 (issue 579, a port addition): s is the largest whole
    /// number with 480 times s no larger than the desktop height and 640 times s no larger than the
    /// desktop width, at least 1, and W is the desktop width divided by s, rounded down. With the
    /// option clear it is the chosen display size fitted to the desktop. A window's back surface
    /// follows the client instead, and this method is not that size.</summary>
    public (int Width, int Height) FullscreenTitleSize()
    {
        if (GameHost.MainForm is not { } form)
        {
            return (640, 480);
        }

        if (!UI.Engine.Registry.GetAllowResolutionSwitches())
        {
            return FitToDesktop(DisplayWidth, DisplayHeight);
        }

        (int desktopWidth, int desktopHeight) = form.Display.Host.DesktopSize;
        return TitleRuleSize(desktopWidth, desktopHeight);
    }

    private static (int Width, int Height) TitleRuleSize(int desktopWidth, int desktopHeight)
    {
        int scale = Math.Max(1, Math.Min(desktopWidth / 640, desktopHeight / 480));
        return (Math.Max(1, desktopWidth / scale), 480);
    }

    // Fits a stored full screen size to the current desktop without changing the stored setting.
    // A size that fits is kept as is, otherwise the largest full screen size that fits is used,
    // otherwise the title rule size.
    private static (int Width, int Height) FitToDesktop(int width, int height)
    {
        if (GameHost.MainForm is not { } form)
        {
            return (width, height);
        }

        IDisplayHost host = form.Display.Host;
        (int desktopWidth, int desktopHeight) = host.DesktopSize;
        if (width > 0 && height > 0 && width <= desktopWidth && height <= desktopHeight)
        {
            return (width, height);
        }

        IReadOnlyList<(int Width, int Height)> sizes = host.FullscreenSizes ?? s_fixedSizes;
        (int Width, int Height)? best = null;
        long bestArea = -1;
        foreach ((int candidateWidth, int candidateHeight) in sizes)
        {
            if (candidateWidth > 0 && candidateHeight > 0 && candidateWidth <= desktopWidth && candidateHeight <= desktopHeight)
            {
                long area = (long)candidateWidth * candidateHeight;
                if (area >= bestArea)
                {
                    bestArea = area;
                    best = (candidateWidth, candidateHeight);
                }
            }
        }

        return best ?? TitleRuleSize(desktopWidth, desktopHeight);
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

    /// <summary>The size a switch to full screen takes (AoWUnit.pas:448 `DisplaySwapDC`). With
    /// resolution switches, a title scene computes <see cref="FullscreenTitleSize"/> from the
    /// desktop now, and any other scene uses its stored size fitted to the desktop. With the option
    /// clear, or with no positive stored size, the result is the chosen display size fitted to the
    /// desktop.</summary>
    public (int Width, int Height) FullscreenSize()
        => !UI.Engine.Registry.GetAllowResolutionSwitches()
            ? FitToDesktop(DisplayWidth, DisplayHeight)
            : _isTitleScene
                ? FullscreenTitleSize()
                : _sceneWidth > 0 && _sceneHeight > 0
                    ? FitToDesktop(_sceneWidth, _sceneHeight)
                    : FitToDesktop(DisplayWidth, DisplayHeight);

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
