// Translated from AoWVideoDlg.pas.
using System.Globalization;
using Aow.Game.Draw;
using Aow.Game.Host;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Rtl;
using static Aow.Rtl.DelphiTextCompare;
using static Aow.Rtl.IntegerObjects;

namespace Aow.Game.UI.Dialogs;

// full screen, change flag, display size
public sealed partial class VideoDialog(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Window Window { get; private set; } = null!;
    public ListBox DisplayModesList { get; private set; } = null!;
    public CheckBox ResolutionCheckBox { get; private set; } = null!;

    // VideoDialogCreate sets it.
    private DisplayModeList _displayModes = null!;
    private ScreenMode _fullScreen;
    private ScreenMode _lastFullscreenMode;

    public bool ModeChanged { get; set; }

    private int _sceneWidth;
    private int _sceneHeight;

    // True when the scene is the title. The size is computed at the read, from the desktop then.
    private bool _isTitleScene;

    public int DisplayWidth { get; private set; }
    public int DisplayHeight { get; private set; }

    // AoWVideoDlg.pas:366. An explicit size clears the title mark. The pyre, the splash and the
    // start of play store a size. The title stores the mark instead, through SetTitleScene.
    public void SetSceneSize(int W, int H)
    {
        _isTitleScene = false;
        _sceneWidth = W;
        _sceneHeight = H;
        if (_fullScreen == ScreenMode.Title)
        {
            ModeChanged = true;
        }
    }

    // The scene is the title. FullscreenSize and ApplyMode compute the size when they read it.
    public void SetTitleScene()
    {
        _isTitleScene = true;
        if (_fullScreen == ScreenMode.Title)
        {
            ModeChanged = true;
        }
    }

    // AoWVideoDlg.pas:416. The list is rebuilt from the desktop now, so an entry the desktop no
    // longer offers is not shown.
    public void ShowModes()
    {
        RebuildDisplayModes();
        Window.Visible = true;
        UpdateModes();
    }

    // The desktop, or the display under the window, changed. An open list is rebuilt here. Full
    // screen marks the mode only when the size ApplyMode applies differs from the current back
    // surface, so a desktop event that leaves the size unchanged does not run ResetLayout and
    // close open windows.
    public void DesktopChanged()
    {
        if (Window is { Visible: true })
        {
            RebuildDisplayModes();
            UpdateModes();
        }

        if (GameHost.MainFormOrNull is { } form && form.Display.Host.Fullscreen && _fullScreen != ScreenMode.Windowed)
        {
            (int width, int height) = FullscreenApplySize();
            if (width != form.Display.BackSurfaceWidth || height != form.Display.BackSurfaceHeight)
            {
                ModeChanged = true;
            }
        }
    }

    // Restores the full screen mode after a swap back from a window, so a later DesktopChanged
    // keeps full screen instead of seeing ScreenMode.Windowed in ApplyMode.
    internal void RestoreFullscreenMode()
    {
        if (_fullScreen == ScreenMode.Windowed)
        {
            _fullScreen = _lastFullscreenMode != ScreenMode.Windowed
                ? _lastFullscreenMode
                : _isTitleScene ? ScreenMode.Title : ScreenMode.Game;
        }
    }

    private void RebuildDisplayModes()
    {
        _displayModes?.Dispose();
        _displayModes = new DisplayModeList();
        ListDisplayModes(_displayModes, 0, 0, pixelFormatId: 16);
    }

    // AoWVideoDlg.pas:172
    public void UpdateModes()
    {
        DisplayModesList.Items.Clear();
        string desktopWindow = UI.Engine.TranslateResourceString(s_desktopWindowText);
        _ = DisplayModesList.Items.AddObject(desktopWindow, item: IntToObject(-1));
        for (int i = 0, last = _displayModes.Count - 1; i <= last; i++)
        {
            DisplayModeItem mode = _displayModes.Items[i];
            if (mode.Width >= 640 && mode.Height >= 480)
            {
                string fullScreen = UI.Engine.TranslateResourceString(s_fullScreenText);
                _ = DisplayModesList.Items.AddObject($"{fullScreen}:{mode.Width.ToString(CultureInfo.InvariantCulture)}x{mode.Height.ToString(CultureInfo.InvariantCulture)}", item: IntToObject(i));
            }
        }

        int currentMode = CurrentMode();
        DisplayModesList.Selected = currentMode;
        if (DisplayModesList.Selected != -1)
        {
            string s = DisplayModesList.Items[DisplayModesList.Selected];
            s = $"{s} ({LowerCase(UI.Engine.TranslateResourceString(s_currentText))})";
            DisplayModesList.Items[DisplayModesList.Selected] = s;
        }
    }

    // AoWVideoDlg.pas:195. ShowModes builds the list again from the desktop at the open.
    public void VideoDialogCreate() => RebuildDisplayModes();

    // AoWVideoDlg.pas:201
    public void VideoDialogDestroy() => _displayModes?.Dispose();

    // AoWVideoDlg.pas:206
    public void CloseButClick()
    {
        UI.General.PlayButtonSound(0);
        Window.Visible = false;
    }

    // AoWVideoDlg.pas:212. A click or a double click chooses the selected entry, the live mode included.
    public void ApplyBtnClick()
    {
        if (DisplayModesList.Selected != -1 && GameHost.MainFormOrNull is { } form)
        {
            form.Display.Host.NoteDisplayModeChosenByPlayer();
        }

        ApplySelectedMode();
    }

    // Applies the selected list entry. The static TitleWindow.ShowSplash calls this, and nothing
    // calls that method. ApplyBtnClick is the player choice.
    internal void ApplySelectedMode()
    {
        UI.General.PlayButtonSound(0);
        if (DisplayModesList.Selected != -1)
        {
            int i = ObjectToInt(DisplayModesList.Items.Objects[DisplayModesList.Selected]);
            if (i != -1)
            {
                DisplayWidth = _displayModes.Items[i].Width;
                DisplayHeight = _displayModes.Items[i].Height;
                // The chosen entry is the play scene. The original keeps the scene from the start
                // of the game, and the swap then takes that stored size (AoWUnit.pas:448).
                SetSceneSize(DisplayWidth, H: DisplayHeight);
                (int width, int height) = FitToDesktop(DisplayWidth, DisplayHeight);
                ChangeResolution(width, height);
                _fullScreen = ScreenMode.Game;
                _lastFullscreenMode = ScreenMode.Game;
            }
            else
            {
                _fullScreen = ScreenMode.Windowed;
                ChangeResolution(0, 0);
            }
        }
    }

    // AoWVideoDlg.pas:233
    public void ResCBChange(CheckBox sender)
    {
        if (sender.Checked)
        {
            UI.General.PlayButtonSound(1);
        }
        else
        {
            UI.General.PlayButtonSound(2);
        }

        UI.Engine.Registry.SetAllowResolutionSwitches(ResolutionCheckBox.Checked);
    }

    // AoWVideoDlg.pas:239
    public void DlgKeyDown(in int key, ShiftStates shift)
    {
        UI.General.Manager.Aligned = false;
        if (key == 27)
        {
            Window.Visible = false;
        }
    }

    // AoWVideoDlg.pas:245
    public void DlgShow()
    {
        bool allowResolutionSwitches = UI.Engine.Registry.GetAllowResolutionSwitches();
        UI.VideoDialog.ResolutionCheckBox.Checked = allowResolutionSwitches;
    }

    private static readonly string s_currentText = "Current";

    private static readonly string s_desktopWindowText = "Desktop Window";

    private static readonly string s_fullScreenText = "Full Screen";

    internal static Func<(int Width, int Height)> DesktopSize { get; set; } = () => (1_280, 1_024);

    internal static Func<IReadOnlyList<(int Width, int Height)>?> FullscreenSizes { get; set; } = () => null;

    private static readonly (int Width, int Height)[] s_fixedSizes = [(640, 480), (800, 600), (1_024, 768), (1_280, 1_024)];

    private static void ListDisplayModes(DisplayModeList list, int width, int height, int pixelFormatId)
    {
        (int desktopWidth, int desktopHeight) = DesktopSize();
        IReadOnlyList<(int Width, int Height)> sizes = FullscreenSizes() ?? [.. s_fixedSizes.Where(size => size.Width <= desktopWidth && size.Height <= desktopHeight)];
        foreach ((int sizeWidth, int sizeHeight) in sizes)
        {
            if ((width == 0 || width == sizeWidth) && (height == 0 || height == sizeHeight) &&
                (pixelFormatId is 0 or 16 or (int)PixelFormat.Rgb555))
            {
                list.Add(sizeWidth, sizeHeight, pixelFormatId: PixelFormat.Rgb555);
            }
        }
    }

    internal static void SetVideoSize(VideoDialog dialog, int width, int height)
    {
        dialog.DisplayWidth = width;
        dialog.DisplayHeight = height;
        if (dialog._fullScreen == ScreenMode.Game)
        {
            dialog.ModeChanged = true;
        }
    }

    internal readonly record struct SceneState(
        ScreenMode FullScreen,
        ScreenMode LastFullscreen,
        int SceneWidth,
        int SceneHeight,
        bool IsTitleScene,
        bool ModeChanged,
        int DisplayWidth,
        int DisplayHeight,
        (int Width, int Height) BackSurface);

    internal SceneState CaptureScene()
        => new(
            _fullScreen,
            LastFullscreen: _lastFullscreenMode,
            SceneWidth: _sceneWidth,
            SceneHeight: _sceneHeight,
            IsTitleScene: _isTitleScene,
            ModeChanged: ModeChanged,
            DisplayWidth: DisplayWidth,
            DisplayHeight: DisplayHeight,
            BackSurface: BackSurfaceSize());

    internal void RestoreScene(SceneState scene)
    {
        _fullScreen = scene.FullScreen;
        _lastFullscreenMode = scene.LastFullscreen;
        _sceneWidth = scene.SceneWidth;
        _sceneHeight = scene.SceneHeight;
        _isTitleScene = scene.IsTitleScene;
        DisplayWidth = scene.DisplayWidth;
        DisplayHeight = scene.DisplayHeight;

        // A mode that was already applied left its size on the screen. The next frame applies the old mode again.
        ModeChanged = scene.ModeChanged || BackSurfaceSize() != scene.BackSurface;
    }

    private static (int Width, int Height) BackSurfaceSize()
        => GameHost.MainFormOrNull is { } form ? (form.Display.BackSurfaceWidth, form.Display.BackSurfaceHeight) : default;

    internal static void SetVideoMode(VideoDialog dialog, ScreenMode fullScreen)
    {
        if (fullScreen != ScreenMode.Windowed)
        {
            dialog._lastFullscreenMode = fullScreen;
        }

        if (fullScreen != dialog._fullScreen)
        {
            dialog._fullScreen = fullScreen;
            dialog.ModeChanged = true;
        }
    }

    public enum ScreenMode : byte
    {
        Windowed = 0, Game = 1, Title = 2
    }
}
