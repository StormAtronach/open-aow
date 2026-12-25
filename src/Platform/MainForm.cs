using Aow.Formats;
using Aow.Game;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Host;
using Aow.Game.Layout;
using Aow.Game.Session;
using Aow.Game.UI.Dialogs;
using Aow.Game.World.Map;
using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Platform;

/// <summary>The host window and frame procedure from AoWUnit.pas.</summary>
public sealed class MainForm : IGameHost, IDisplayEvents, IDisposable
{
    public Display Display { get; }
    public SdlDisplayController WinDisplayController { get; }
    public SdlDisplayController DisplayController => WinDisplayController;
    public int FCursor { get; set; }
    public LibraryImage? FCursorImage { get; set; }
    public Rect FLastCursorRectangle { get; private set; }
    public bool FCursorChanged { get; private set; }
    public bool IsClosed { get; private set; }
    public LayoutSession Layouts { get; }
    public UIContext UI { get; }

    private readonly IDisplayHost _host;
    private readonly bool _playsIntro;
    private bool _disposed;
    private bool _created;
    private WindowState _windowState;

    private MainForm(IDisplayHost host, LayoutSession layouts, UIContext ui, bool playsIntro)
    {
        _host = host;
        _playsIntro = playsIntro;
        Layouts = layouts;
        UI = ui;
        GameHost.MainForm = this;
        Display = new Display(null)
        {
            Host = host,
            EventSink = this,
            Terminated = () => IsClosed
        };
        WinDisplayController = new SdlDisplayController(host);
    }

    /// <summary>Starts the game on a host.</summary>
    /// <param name="playIntro">True for the played game. A test or a fixture leaves the film out and starts
    /// on the title scene, whatever the settings say.</param>
    public static MainForm Create(IDisplayHost host, string argument = "", bool mute = true, bool audioOutput = false, bool playIntro = false, Action<GameEngine>? engineCreated = null)
    {
        VideoDialog.DesktopSize = () => host.DesktopSize;
        VideoDialog.FullscreenSizes = () => host.FullscreenSizes;
        Startup.InitializeAll();
        // The engine takes the input before the context exists, and the input reads the context at each choice.
        UIContext? ui = null;
        GameEngine engine = Startup.CreateEngine(new Game.UI.LocalPlayerInput(() => ui));
        engineCreated?.Invoke(engine);
        SdlSoundSystem.Install(mute, audioOutput);
        LayoutSession layouts = new();
        ui = new(engine);
        try
        {
            GameLayouts.Initialize(layouts, ui: ui);
            if (layouts.Modules.Count != 77)
            {
                throw new InvalidDataException("The startup requires 77 data modules.");
            }
        }
        catch
        {
            ui.Dispose();
            throw;
        }
        MainForm form = new(host, layouts: layouts, ui: ui, playsIntro: playIntro);
        try
        {
            form.Initialize(argument);
            return form;
        }
        catch
        {
            form.Dispose();
            throw;
        }
    }

    private void Initialize(string argument)
    {
        // The playable host only. A test that builds this form leaves the flag false and stays fail-fast.
        if (_host is SdlDisplayHost display && display.ReportInputExceptions)
        {
            InputFault.WritePostmortem = () => PostmortemSave.Write(UI.Engine);
            InputFault.ShowMessage = LegacyApplication.ShowMessage;
            DrawFault.Reporting = true;
            DrawFault.ShowMessage = LegacyApplication.ShowMessage;
        }
        Display.SetUpdateFrameHandler(DisplayUpdateFrame);
        Display.SetResizeBackSurfaceHandler((_, w, h) => DisplayResizeBackSurface(w, h));
        Display.SetSurfaceDataLostHandler((_, _) => UI.General.Manager.Aligned = false);
        Display.SetSwapDisplayControllerHandler(_ => DisplaySwapDisplayController());
        Display.PrimaryDisplayController = WinDisplayController;
        Display.SecondaryDisplayController = WinDisplayController;
        FormCreate();
        _created = true;
        _ = Display.ActivateDisplayController(WinDisplayController);
        // The game reads its command line as a path on its own drive, so a host path becomes the file system's public path.
        FormShow(ExpandCommandLine(argument));
        // SDL drops a present made while the window is hidden. Show the window, then present the
        // cleared title-size frame, so nothing stretches a smaller image across the desktop.
        _host.Reveal();
        Display.PresentInitialFrame();
    }

    private void FormCreate()
    {
        CombatClasses.Register(UI.Engine);
        UI.Engine.InitializeHexSpriteSet($"{UI.Engine.StartupDirectory}RELEASE\\RELEASE.HSS", progress: null);
        _windowState = UI.Engine.Registry.GetMainWindowState();
        UI.SoundDialog.MusicVolumeSlider.Position = UI.Engine.Registry.GetMusicVolume();
        UI.SoundDialog.EffectsVolumeSlider.Position = UI.Engine.Registry.GetSfxVolume();
        SoundSettings settings = UI.SoundDialog.Settings;
        settings.MusicEnabled = UI.Engine.Registry.GetMusicEnabled();
        UI.SoundDialog.Settings = settings;
        SoundSettings settings2 = UI.SoundDialog.Settings;
        settings2.SfxEnabled = UI.Engine.Registry.GetSfxEnabled();
        UI.SoundDialog.Settings = settings2;
        SoundSettings settings3 = UI.SoundDialog.Settings;
        settings3.UseDirectSound = UI.Engine.Registry.GetUseDirectSound();
        UI.SoundDialog.Settings = settings3;
        UI.SoundDialog.SoundQuality = UI.Engine.Registry.GetSoundQuality();
        SoundSettings settings4 = UI.SoundDialog.Settings;
        settings4.SampleVoices = 16;
        UI.SoundDialog.Settings = settings4;
        SoundSettings settings5 = UI.SoundDialog.Settings;
        settings5.SampleRate = UI.SoundDialog.SoundQuality == 1 ? 22050 : 44100;
        UI.SoundDialog.Settings = settings5;
        SoundSettings settings6 = UI.SoundDialog.Settings;
        settings6.OutputMode = UI.SoundDialog.SoundQuality switch
        {
            1 => SoundOutputModes.Mono | SoundOutputModes.Bits8,
            2 => SoundOutputModes.Mono | SoundOutputModes.Bits16,
            3 => SoundOutputModes.Stereo | SoundOutputModes.Bits16,
            _ => SoundOutputModes.Stereo | SoundOutputModes.Bits16 | SoundOutputModes.HighQuality
        };
        UI.SoundDialog.Settings = settings6;
        if (UI.SoundDialog.SoundQuality != 0)
        {
            _ = AudioPlayback.InitializeSoundSystem("SDL", UI.SoundDialog.Settings);
            AudioPlayback.SetMusicVolume(UI.SoundDialog.MusicVolumeSlider.Position);
            AudioPlayback.SetSfxVolume(UI.SoundDialog.EffectsVolumeSlider.Position);
        }
        int displayWidth = UI.Engine.Registry.GetDisplayWidth();
        int displayHeight = UI.Engine.Registry.GetDisplayHeight();
        if (displayWidth <= 0 || displayHeight <= 0)
        {
            // A non-positive stored size takes the original's absent-setting default (AoWReg.pas:353,
            // 364). Every reader of the chosen size then sees a valid pair.
            displayWidth = 640;
            displayHeight = 480;
        }
        VideoDialog.SetVideoSize(UI.VideoDialog, displayWidth, displayHeight);
        VideoDialog.SetVideoMode(UI.VideoDialog, fullScreen: _host.Fullscreen ? VideoDialog.ScreenMode.Game : VideoDialog.ScreenMode.Windowed);
        if (_host.Fullscreen)
        {
            (int titleWidth, int titleHeight) = UI.VideoDialog.FullscreenTitleSize();
            _host.ResizeImage(titleWidth, titleHeight);
            Display.ResizeBackSurfaces(titleWidth, titleHeight);
        }

        UI.General.Manager.WinWidth = Display.BackSurfaceWidth;
        UI.General.Manager.WinHeight = Display.BackSurfaceHeight;
        UI.General.Manager.Aligned = false;
        string name = UI.Engine.Registry.GetString(0);
        if (!DelphiStrings.IsEmpty(name))
        {
            UI.MultiWindow.TcpNameEdit.Text = name;
            UI.MultiWindow.IpxNameEdit.Text = name;
        }
        string address = UI.Engine.Registry.GetString(1);
        if (!DelphiStrings.IsEmpty(address))
        {
            UI.MultiWindow.IPAddressEdit.Text = address;
        }

        WindowActions.RestoreWindowLayout(UI.General);
        _ = RtlHost.Files.SetCurrentDirectory(UI.Engine.StartupDirectory);
        UI.Engine.CombatFont = UI.Fonts.Age8;
    }

    // A refused command line is the same as a name that is not a file. FormShow then leaves the intro or the title up.
    private static string ExpandCommandLine(string argument)
    {
        if (argument.Length == 0)
        {
            return argument;
        }

        try
        {
            if (argument.Length < 2 || argument[1] != ':')
            {
                argument = Path.GetFullPath(argument);
            }
            return RtlHost.Files.ExpandPath(argument);
        }
        catch (Exception error) when (error is ArgumentException or UnauthorizedAccessException or NotSupportedException or PathTooLongException)
        {
            return argument;
        }
    }

    // A command-line save names a world or campaign save by its original or own extension (own-formats.md 2.9).
    public static bool IsSaveName(string argument)
        => DocumentKind.Save.HasExtension(Path.GetExtension(argument)) || DocumentKind.CampaignSave.HasExtension(Path.GetExtension(argument));

    private void FormShow(string argument)
    {
        // The startup has installed the sound host.
        AudioHost.SongPlayer.SetSongChangeHandler(_ => UI.SoundDialog.SongChange());
        UI.Engine.OutputDebugString($"ParamStr: {argument}");
        if (argument.Length != 0 && RtlHost.Files.FileExists(argument) && IsSaveName(argument))
        {
            UI.TitleScene.ShowScene(false);
            GameHost.DeferredSetupAction = 2;
            UI.FileDialogWindow.LastFileName = argument;
            return;
        }
        if (_playsIntro && !UI.Engine.Registry.GetDebugMode() && !UI.Engine.Registry.GetSkipIntro())
        {
            UI.IntroScene.Execute();
        }
        else
        {
            UI.TitleScene.ShowScene(true);
        }
    }

    // AoWUnit.pas:448 DisplaySwapDC gives the full screen controller its size, and its activation
    // sizes the back surfaces to it (TDDrawFullScrDC.Activate). AoWUnit.pas:397 DisplayActivateDC
    // marks the windowed mode, and the display's Resize after this handler sizes the back surfaces
    // to the window (TWindowsDC.Activate). The one controller runs this after the host switched.
    private void DisplaySwapDisplayController()
    {
        if (_host.Fullscreen)
        {
            UI.VideoDialog.RestoreFullscreenMode();
            (int width, int height) = UI.VideoDialog.FullscreenSize();
            Display.ResizeBackSurfaces(width, height);
        }
        else
        {
            VideoDialog.SetVideoMode(UI.VideoDialog, fullScreen: VideoDialog.ScreenMode.Windowed);
        }
    }

    public void DisplayResizeBackSurface(int width, int height)
    {
        // The host's minimum image is the window's. The full screen image comes from the video settings.
        (int minimumWidth, int minimumHeight) = _host.Fullscreen ? (640, 480) : _host.MinimumImage;
        UI.General.Manager.WinWidth = Math.Max(minimumWidth, Display.BackSurfaceWidth);
        UI.General.Manager.WinHeight = Math.Max(minimumHeight, Display.BackSurfaceHeight);
        UI.General.ResetLayout();
    }

    public void Run(int frames = 0)
    {
        if (frames > 0 && Display.PresentedFrames >= frames)
        {
            return;
        }

        Display.FramePresented = frame =>
        {
            if (frames > 0 && frame >= frames)
            {
                Display.StopUpdateFrameLoop();
            }
        };
        Display.StartUpdateFrameLoop();
    }

    public void DisplayUpdateFrame(object sender, DisplayController? displayController, int surfaceType)
    {
        RtlHost.Clock.WaitMilliseconds(UI.Engine.Registry.GetDebugMode() ? 1 : 0);
        switch (GameHost.DeferredSetupAction)
        {
            // The setup screen asks for this action, and it has its control while it is open.
            case 1: GameHost.DeferredSetupAction = 0; _ = UI.ScenarioSetup.SetupControl.PlayerSetupDone(); break;
            case 2: GameHost.DeferredSetupAction = 0; FileDialogWindow.OpenSelectedGame(UI.FileDialogWindow); break;
            default:
                break;
        }
        if (UI.SetupEvents.DirectPlay.DPlay is not null)
        {
            UI.SetupEvents.DirectPlay.CheckMessages();
        }

        try
        {
            try
            {
                AudioPlayback.ProcessSound();
            }
            catch (Exception error)
            {
                if (!DrawFault.Record(error, itemKind: "ProcessSound"))
                {
                    throw;
                }
            }

            try
            {
                UI.Engine.StrategicMapOrNull?.NewFrame();
            }
            catch (Exception error)
            {
                InputFault.MarkStateUnknown();
                HostLog.CatchDialog(RtlHost.Logger, location: "MainForm.DisplayUpdateFrame.NewFrame", text: "Exception during AoWHSMap.NewFrame", error: error);
                LegacyApplication.ShowMessage("Exception during AoWHSMap.NewFrame");
            }

            if (displayController?.GetSurface(1) is Surface back)
            {
                int x = -1, y = -1;
                Display.GetMousePosition(ref x, ref y);
                // The map scrolls at a finger too, but only a mouse has a cursor.
                int cursorX = _host.CursorShown ? x : -1;
                bool haveRectangle = false;
                Rect rectangle = default;
                try
                {
                    rectangle = GetCursorRectangle(cursorX, y);
                    haveRectangle = true;
                }
                catch (Exception error)
                {
                    if (!DrawFault.Record(error, itemKind: "Cursor"))
                    {
                        throw;
                    }
                }

                if (haveRectangle)
                {
                    StrategicMap? strategicMap = UI.Engine.StrategicMapOrNull;
                    FCursorChanged |= (strategicMap is not null && strategicMap.Mouse.CursorVisible) ||
                        FLastCursorRectangle.Left != rectangle.Left || FLastCursorRectangle.Top != rectangle.Top ||
                        FLastCursorRectangle.Right != rectangle.Right || FLastCursorRectangle.Bottom != rectangle.Bottom;
                }

                // Scroll runs even when the cursor cannot be drawn. A failed cursor is not drawn.
                try
                {
                    if (UI.Engine.StrategicMapOrNull is not null)
                    {
                        ScrollMap(x, y);
                    }
                }
                catch (Exception error)
                {
                    if (!DrawFault.Record(error, itemKind: "ScrollMap"))
                    {
                        throw;
                    }
                }

                try
                {
                    UI.General.Manager.DrawSurface(back);
                }
                catch (Exception error)
                {
                    if (!DrawFault.Record(error, itemKind: "DrawSurface"))
                    {
                        throw;
                    }
                }

                if (haveRectangle)
                {
                    LockedSurface descriptor = default;
                    if (cursorX != -1 && back.Lock(ref descriptor) >= 0)
                    {
                        try
                        {
                            try
                            {
                                DrawCursor(cursorX, y, surface: descriptor);
                            }
                            catch (Exception error)
                            {
                                if (!DrawFault.Record(error, itemKind: "Cursor"))
                                {
                                    throw;
                                }
                            }
                        }
                        finally
                        {
                            _ = back.Unlock();
                        }
                    }

                    FLastCursorRectangle = rectangle;
                }

                try
                {
                    UI.DebugWindow.ShowFrameRate(Display.CurrentFrameRate);
                }
                catch (Exception error)
                {
                    if (!DrawFault.Record(error, itemKind: "ShowFrameRate"))
                    {
                        throw;
                    }
                }
            }

            UI.PyreScreen.EndFailedScreen();
            if (_host.TextInputShown && UI.General.Manager.FocusedTextField() is null)
            {
                _host.HideTextInput();
            }

            StrategicMap? engineStrategicMap = UI.Engine.StrategicMapOrNull;
            if (engineStrategicMap is not null && engineStrategicMap.ExitPending)
            {
                UI.General.ReturnToTitle();
            }

            try
            {
                UI.VideoDialog.ApplyMode();
            }
            catch (Exception error)
            {
                if (!DrawFault.Record(error, itemKind: "ApplyMode"))
                {
                    throw;
                }
            }
        }
        finally
        {
            DrawFault.ShowPending();
        }
    }

    private int CursorIndex => FCursor == 9999 && UI.Engine.StrategicMapOrNull is not null ? UI.Engine.StrategicMap.Mouse.Cursor : FCursor;

    public Rect GetCursorRectangle(int x, int y)
    {
        Rect rectangle = default;
        if (x == -1)
        {
            return rectangle;
        }

        void Include(LibraryImage? image, int dx, int dy)
        {
            if (image is null)
            {
                return;
            }

            Rect bounds = image.GetVisualDimensions();
            bounds.Left += x + dx;
            bounds.Right += x + dx;
            bounds.Top += y + dy;
            bounds.Bottom += y + dy;
            _ = _cursorBounds.Union(right: bounds, result: out _cursorBounds);
        }
        _cursorBounds = default;
        if (UI.Engine.StrategicMapOrNull is not null)
        {
            Include(FCursorImage, -15, -20);
            if (CursorIndex != 1)
            {
                Include(ImageDraw.OptionalSlot(UI.Engine.GamePack.CursorImages, index: CursorIndex), -25, -25);
            }
        }
        else if (FCursor != 1)
        {
            Include(ImageDraw.Optional(UI.Graphics.Cursors, index: FCursor), -25, -25);
        }

        rectangle = _cursorBounds;
        return rectangle;
    }

    private Rect _cursorBounds;

    public void DrawCursor(int x, int y, in LockedSurface surface)
    {
        if (x == -1)
        {
            return;
        }

        StrategicMap strategicMap = UI.Engine.StrategicMap;
        if (strategicMap is not null && strategicMap.Status.Contains(HexSpriteMapStatuses.Activated))
        {
            FCursorImage?.Show(x - 15, y - 20, lockedSurface: surface);
            LibraryImage? image = CursorIndex != 1 ? ImageDraw.OptionalSlot(UI.Engine.GamePack.CursorImages, index: CursorIndex) : null;
            if (image is null)
            {
                return;
            }

            if (strategicMap.SeatedPlayer is not null && strategicMap.CombatMap is null)
            {
                Player? player = strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer);
                if (player.GetBusy() && player.GameOverStatus == GameOverStatus.None)
                {
                    image.ShowBlended(x - 25, y - 25, lockedSurface: surface, table: GraphicsState.AlphaBlendTable.GetLookupTables(Math.Abs(((strategicMap.Frame << 2) % 100) - 50) + 30));
                    FCursorChanged = true;
                    return;
                }
            }
            image.Show(x - 25, y - 25, lockedSurface: surface);
        }
        else if (FCursor != 1 && ImageDraw.Optional(UI.Graphics.Cursors, index: FCursor) is { } drawnImage)
        {
            drawnImage.ShowClipped(x - 25, y - 25, lockedSurface: surface);
        }
    }

    public void ScrollMap(int x, int y)
    {
        if (General.HasModalWindow(UI.General) || x == -1 || !_host.HasFocus)
        {
            return;
        }

        if (x <= 1)
        {
            UI.MapWindow.MapViewer.SceneX -= 16;
            UI.ScannerWindow.Scanner.SetTLeft((UI.MapWindow.MapViewer.SceneX / 32) - 6);
        }
        // DisplayUpdateFrame scrolls for a frame of the active controller, which has a front surface.
        if (x >= Display.ActiveDisplayController!.GetSurface(0)!.Width - 1)
        {
            UI.MapWindow.MapViewer.SceneX += 16;
            UI.ScannerWindow.Scanner.SetTLeft((UI.MapWindow.MapViewer.SceneX / 32) - 6);
        }
        if (y <= 1)
        {
            UI.MapWindow.MapViewer.SceneY -= 16;
            UI.ScannerWindow.Scanner.SetTTop((UI.MapWindow.MapViewer.SceneY / 32) - 6);
        }
        if (y >= Display.ActiveDisplayController!.GetSurface(0)!.Height - 1)
        {
            UI.MapWindow.MapViewer.SceneY += 16;
            UI.ScannerWindow.Scanner.SetTTop((UI.MapWindow.MapViewer.SceneY / 32) - 6);
        }
    }

    // What the fingers moved the map that made no whole step yet.
    private int _panX, _panY;

    private bool MapFollowsFingers => UI.Engine.StrategicMapOrNull is not null && !General.HasModalWindow(UI.General);

    /// <summary>One finger moves the map or the list under it. Elsewhere it is the left button of a mouse.</summary>
    public FingerDrag DragAt(int x, int y)
        => UI.General.Manager.WheelStepHeight(x, y) is > 0 and var stepHeight
            ? new FingerDrag(FingerDragTarget.List, stepHeight)
            : MapFollowsFingers && ReferenceEquals(UI.General.Manager.WindowUnder(x, y), objB: UI.MapWindow.MainWindow)
                ? new FingerDrag(FingerDragTarget.Map)
                : default;

    /// <summary>The map follows the fingers, where no dialog is above it.</summary>
    public void Pan(int x, int y)
    {
        if (!MapFollowsFingers)
        {
            return;
        }

        // The fog and the shadows are a checkerboard of single pixels that belongs to the map. A move by
        // an odd number of pixels swaps its two colors on the screen, which flickers.
        const int Grain = 2;
        _panX += x;
        _panY += y;
        (int stepsX, _panX) = Math.DivRem(_panX, Grain);
        (int stepsY, _panY) = Math.DivRem(_panY, Grain);
        UI.MapWindow.MapViewer.SceneX -= stepsX * Grain;
        UI.MapWindow.MapViewer.SceneY -= stepsY * Grain;
        UI.ScannerWindow.Scanner.SetTLeft((UI.MapWindow.MapViewer.SceneX / 32) - 6);
        UI.ScannerWindow.Scanner.SetTTop((UI.MapWindow.MapViewer.SceneY / 32) - 6);
    }

    // The on-screen keyboard opens for a click in a text field, not for a field that a dialog
    // focuses by itself, and closes when the field loses the focus or its window closes.
    private void ShowTextInput(int x, int y)
    {
        if (UI.General.Manager.FocusedTextField() is { Window: { } window } field)
        {
            int left = window.AbsoluteLeft + field.WinLeft, top = window.AbsoluteTop + field.WinTop;
            if (x >= left && x < left + field.WinWidth && y >= top && y < top + field.WinHeight)
            {
                _host.ShowTextInput(top, bottom: top + field.WinHeight);
            }
        }
    }

    public void MouseDown(MouseButton button, ShiftStates shift, int x, int y)
    {
        Display.MouseButtons = shift;
        UI.General.Manager.CheckMouseDown(button, shift, x, y);
    }

    public void MouseUp(MouseButton button, ShiftStates shift, int x, int y)
    {
        Display.MouseButtons = shift;
        try
        {
            UI.General.Manager.CheckMouseUp(button, shift, x, y);
            if (button == MouseButton.Left)
            {
                ShowTextInput(x, y);
            }
        }
        finally
        {
            if (UI.Engine.StrategicMapOrNull?.Mouse is GameMapMouse mouse)
            {
                mouse.ResetRectangleSelection();
            }
        }
    }

    public void MouseMove(ShiftStates shift, int x, int y)
    {
        Display.MouseButtons = shift;
        UI.General.Manager.CheckMouseMove(shift, x, y);
    }

    public void MouseWheel(int steps, ShiftStates shift, int x, int y) => UI.General.Manager.CheckMouseWheel(steps, shift, x, y);

    public void KeyDown(ushort key, ShiftStates shift)
    {
        if (key == 13 && shift.Contains(ShiftStates.Alt))
        {
            // Alt+Enter is the player choosing the other mode. The note is set before the switch.
            _host.NoteDisplayModeChosenByPlayer();
            _ = Display.SwapDisplayController();
            return;
        }
        UI.General.Manager.CheckKeyDown(ref key, shift);
        if (key == 112 && UI.Engine.StrategicMapOrNull is not null && UI.Engine.StrategicMap.GameType == GameType.Tutorial)
        {
            TutorialWindow.ShowTutorialMessage(UI.TutorialWindow);
        }
    }

    public void KeyUp(int key, ShiftStates shift) => UI.MapWindow.ReleaseEndTurnKey(key);

    public void KeyPress(byte key) => UI.General.Manager.CheckKeyPress(ref key);

    public void DoubleClick()
    {
        StrategicMap strategicMap = UI.Engine.StrategicMap;
        if (strategicMap is not null && !General.HasModalWindow(UI.General))
        {
            strategicMap.Mouse.DoubleClick();
        }
    }

    public void Resize(int width, int height)
    {
        // In full screen, Display.Resize reads ClientSize (the current image) and runs
        // DisplayResizeBackSurface without changing the size. Windowed, skip Display.Resize when
        // ClientSize already matches the back surface (such as a 1-pixel drag at scale > 1 or a
        // clamp at the minimum), so General.ResetLayout does not close open windows.
        if (!_host.Fullscreen)
        {
            (int clientWidth, int clientHeight) = _host.ClientSize;
            if (clientWidth != Display.BackSurfaceWidth || clientHeight != Display.BackSurfaceHeight)
            {
                Display.Resize();
            }
        }

        // A pixel-size change, including a density change. Full screen reads the desktop again.
        UI.VideoDialog.DesktopChanged();
    }

    public void DesktopChanged() => UI.VideoDialog.DesktopChanged();

    public void FocusChanged(bool active)
    {
        if (!active)
        {
            Display.MouseButtons = default;
            UI.MapWindow.ReleaseEndTurnKeys();
        }
    }

    public bool CloseRequested()
    {
        StrategicMap strategicMap = UI.Engine.StrategicMap;
        if (strategicMap is null)
        {
            return IsClosed = true;
        }

        if (strategicMap.CombatMap is null)
        {
            strategicMap.ExitGame(ExitGameMode.Terminate, (_, exited) => IsClosed |= exited);
            return IsClosed |= UI.Engine.StrategicMap.ExitPending;
        }
        UI.ConfirmationDialog.Confirm(UI.Engine.TranslateResourceString(LobbyText.ConfirmText), text: UI.Engine.TranslateResourceString(PopupWindows.QuitCombatText),
            onConfirmed: UI.PopupWindows.SurrenderCombat);
        return false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Display.Dispose();
        WinDisplayController.Dispose();
        AudioPlayback.ReleaseSoundSystem();
        if (_created)
        {
            UI.General.SaveLayout();
            GameSettings registry = UI.Engine.Registry;
            registry.SetMainWindowState(_windowState);
            registry.SetString(0, value: UI.MultiWindow.TcpNameEdit.Text);
            registry.SetString(1, value: UI.MultiWindow.IPAddressEdit.Text);
            // A mode from --fullscreen or --windowed applies to this run. The exit write keeps the
            // saved mode and size unless the player chose a mode.
            bool forcedAndUntouched = _host is SdlDisplayHost display && display.DisplayModeForced && !display.DisplayModeChosenByPlayer;
            if (!forcedAndUntouched)
            {
                registry.SetDisplayWidth(UI.VideoDialog.DisplayWidth);
                registry.SetDisplayHeight(UI.VideoDialog.DisplayHeight);
                registry.SetDisplayMode(_host.Fullscreen ? 1 : 0);
            }
            registry.SetUseDirectSound(UI.SoundDialog.Settings.UseDirectSound);
            registry.SetSfxEnabled(UI.SoundDialog.Settings.SfxEnabled);
            registry.SetMusicEnabled(UI.SoundDialog.Settings.MusicEnabled);
            registry.SetSoundQuality(UI.SoundDialog.SoundQuality);
            registry.SetSfxVolume(UI.SoundDialog.EffectsVolumeSlider.Position);
            registry.SetMusicVolume(UI.SoundDialog.MusicVolumeSlider.Position);
        }
        UI.Dispose();
        if (GameHost.MainForm == this)
        {
            GameHost.MainForm = null;
        }
    }
}
