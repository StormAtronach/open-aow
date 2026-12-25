// Translated from AOWPyreScrn.pas.
using Aow.Game.Audio;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Events;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Game.World.Map;
using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiPaths;
namespace Aow.Game.UI.Dialogs;

// game-over event, animation frame
public sealed partial class PyreScreen(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Panel DeadPanel { get; private set; } = null!;
    public Image LeaderFaceFrame { get; private set; } = null!;
    public UserDrawBox PyreAnimationView { get; private set; } = null!;

    private object? _animation;

    public SongStatus? SavedSongStatus { get; set; }

    private ExecuteDoneEvent? _done;

    // The results window ends the pyre screen: it takes the done handler, the slot is empty
    // before the handler runs, and the handler runs once.
    internal ExecuteDoneEvent? TakeDoneHandler()
    {
        ExecuteDoneEvent? done = _done;
        _done = null;
        return done;
    }

    public GameOverEventLog? GameOverEvent { get; set; }

    private int _animationFrame;

    // AOWPyreScrn.pas:114
    public void ClearFire()
    {
        if (_animation is not null)
        {
            (_animation as IDisposable)?.Dispose();
            _animation = null;
        }
    }

    // The map of a screen that failed. The end of the chain is still to run for it.
    private StrategicMap? _failedMap;

    // AOWPyreScrn.pas:119
    // A results screen that fails ends as the continue button ends it (docs/specs/deviations.md section 240).
    public void FinishScreen()
    {
        if (GateSwitches.EmulateOriginalBugs)
        {
            OpenResults();
            return;
        }

        try
        {
            OpenResults();
        }
        catch
        {
            TeardownSequence.RunRelease(name: "results panel", release: () => UI.ResultsWindow.ResultsPanel.Visible = false);
            _failedMap = UI.Engine.StrategicMapOrNull;
            throw;
        }
    }

    // AOWPyreScrn.pas:127
    // A picture or a mode that fails puts the screen back, and the end of the chain runs as after the
    // continue button. The original leaves the overlay and the reference (docs/specs/deviations.md section 240).
    public void ShowGameOver(GameOverEventLog eventValue, ExecuteDoneEvent? done)
    {
        if (GateSwitches.EmulateOriginalBugs)
        {
            OpenGameOver(eventValue, done: done, addReference: true);
            return;
        }

        bool same = ReferenceEquals(GameOverEvent, eventValue);
        if (!same && GameOverEvent is not null)
        {
            ReleaseGameOver();
        }

        WindowManager manager = UI.General.Manager;
        int applied = manager.OverlayPriority;
        int pending = manager.PendingOverlayPriority;
        bool titlePanel = UI.TitleWindow.TitlePanel.Visible;
        bool deadPanel = DeadPanel.Visible;
        bool mainWindow = UI.TitleWindow.MainWindow.Visible;
        SongStatus? previousSong = SavedSongStatus;
        VideoDialog.SceneState scene = UI.VideoDialog.CaptureScene();
        string directory = RtlHost.Files.CurrentDirectory;
        try
        {
            OpenGameOver(eventValue, done: done, addReference: !same);
        }
        catch
        {
            TeardownSequence.RunRelease(name: "pyre fire", release: ClearFire);

            // The volume comes first, because the song fades in to it.
            TeardownSequence.RunRelease(name: "pyre volume", release: () => AudioPlayback.FadeMusicVolume(UI.SoundDialog.MusicVolumeSlider.Position, speed: 1));
            TeardownSequence.RunRelease(name: "pyre song", release: () =>
            {
                if (!ReferenceEquals(SavedSongStatus, previousSong) && SavedSongStatus is not null)
                {
                    _ = SongStatus.RestoreSongStatus(SavedSongStatus);
                }

                SavedSongStatus = previousSong;
            });
            TeardownSequence.RunRelease(name: "pyre panels", release: () =>
            {
                UI.TitleWindow.TitlePanel.Visible = titlePanel;
                DeadPanel.Visible = deadPanel;
                UI.TitleWindow.MainWindow.Visible = mainWindow;
            });
            TeardownSequence.RunRelease(name: "pyre video", release: () => UI.VideoDialog.RestoreScene(scene));
            TeardownSequence.RunRelease(name: "pyre overlay", release: () => manager.RestoreOverlay(applied, pending: pending));
            TeardownSequence.RunRelease(name: "pyre directory", release: () => _ = RtlHost.Files.SetCurrentDirectory(directory));
            _failedMap = UI.Engine.StrategicMapOrNull;
            throw;
        }
    }

    // Runs the end of the chain after a screen that failed. The frame calls it when the map and the windows
    // are done, because the end can close the map, and the screen can fail inside a move of that map.
    // The player has read the first failure, so a failure of the end goes to the log file.
    internal void EndFailedScreen()
    {
        if (_failedMap is not { } map)
        {
            return;
        }

        _failedMap = null;
        try
        {
            if (ReferenceEquals(map, UI.Engine.StrategicMapOrNull))
            {
                UI.ResultsWindow.EndGameOver(isClick: false);
            }
            else
            {
                // Another way out closed the game first. The log belongs to that game.
                ReleaseGameOver();
            }
        }
        catch (Exception error)
        {
            HostLog.Fallback(RtlHost.Logger, error: error, location: "PyreScreen.EndFailedScreen");
        }
    }

    private void ReleaseGameOver()
    {
        GameOverEventLog? log = GameOverEvent;
        GameOverEvent = null;
        _done = null;
        _ = log?.Release();
    }

    private void OpenResults()
    {
        ClearFire();
        UI.Graphics.PyreFrames.ReleaseDiscardableImageData();
        UI.PyreScreen.DeadPanel.Visible = false;
        ShowResults(UI.ResultsWindow);
    }

    private void OpenGameOver(GameOverEventLog eventValue, ExecuteDoneEvent? done, bool addReference)
    {
        _animationFrame = 0;
        if (addReference)
        {
            _ = eventValue.AddRef();
        }

        GameOverEvent = eventValue;
        _done = done;
        SavedSongStatus = AudioPlayback.BackupSongStatus();
        _ = (AudioHost.SoundSystem?.FadeMusicVolume(0, speed: 1));
        UI.General.Manager.OverlayPriority = 249;
        switch (UI.Engine.StrategicMap.Players.GetPlayers(eventValue.Player).GameOverStatus)
        {
            case GameOverStatus.Lost:
                _animation = AudioPlayback.PlaySample("Sfx\\Attack\\Fireloop.wav", volume: 64, looped: true, delay: 0, panning: SamplePanning.Center, callback: null);
                UI.Engine.StrategicMap.TutorialControl.ShowMessage(68, immediate: true, onceOnly: true);
                break;
            case GameOverStatus.Won:
                UI.Engine.StrategicMap.TutorialControl.ShowMessage(67, immediate: true, onceOnly: true);
                break;
            case GameOverStatus.None:
            default:
                break;
        }

        UI.Graphics.PyreFrames.LoadDiscardableImageData();
        UI.TitleWindow.TitlePanel.Visible = false;
        UI.PyreScreen.DeadPanel.Visible = true;
        UI.VideoDialog.SetSceneSize(640, H: 480);
        VideoDialog.SetVideoMode(UI.VideoDialog, fullScreen: VideoDialog.ScreenMode.Title);
        UI.VideoDialog.ApplyMode();
        UI.TitleWindow.MainWindow.Visible = true;
        _ = RtlHost.Files.SetCurrentDirectory(ExtractFileDir(LegacyApplication.Application.ExeName));
    }

    // AOWPyreScrn.pas:48
    public void DeadPnlUpdate()
    {
    }

    // AOWPyreScrn.pas:51
    public void DeadPnlMouseDown(MouseButton button, ShiftStates shift, int X, int Y) => FinishScreen();

    // AOWPyreScrn.pas:54
    public void LeaderFaceFrPreDraw(LockedSurface lockedSurface)
    {
        Rect r = default;
        StrategicMap? strategicMap = UI.Engine.StrategicMapOrNull;
        if (strategicMap is not null)
        {
            r.Left = DeadPanel.AbsoluteLeft + LeaderFaceFrame.WinLeft + 45;
            r.Right = r.Left + 103;
            r.Top = DeadPanel.AbsoluteTop + LeaderFaceFrame.WinTop + 35;
            r.Bottom = r.Top + 128;
            // A leader that fell stays with the player.
            strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer).Leader!.ShowFace(r, lockedSurface);
        }
    }

    // AOWPyreScrn.pas:69
    public void PyreAnimationUpdate()
    {
        PyreAnimationView.IsDrawn = false;
        DeadPanel.IsDrawn = false;
        _animationFrame += 1;
        if (_animationFrame > 450)
        {
            FinishScreen();
        }

        if (_animationFrame > 16777215)
        {
            _animationFrame = 0;
        }
    }

    // AOWPyreScrn.pas:77
    public void PyreAnimationDraw(LockedSurface lockedSurface)
    {
        int x = PyreAnimationView.WinWidth / 2;
        int y = PyreAnimationView.WinHeight + 20 - (_animationFrame / 2);
        if (y < 400)
        {
            y = 400;
        }

        y += DeadPanel.AbsoluteTop;
        x += DeadPanel.AbsoluteLeft;
        string text;
        StrategicMap strategicMap = UI.Engine.StrategicMap;
        // The screen is open only with its log.
        switch (strategicMap.Players.GetPlayers(GameOverEvent!.Player).GameOverStatus)
        {
            case GameOverStatus.Lost:
                int frame = _animationFrame / 3 % 9;
                if (UI.Engine.Demo)
                {
                    frame = 0;
                }
                ImageDraw.Required(UI.Graphics.PyreFrames, index: frame).Show(DeadPanel.AbsoluteLeft + PyreAnimationView.WinLeft, DeadPanel.AbsoluteTop + PyreAnimationView.WinTop, lockedSurface);
                text = $"{strategicMap.Players.GetPlayers(GameOverEvent.Player).GetNameWithRace()}, {UI.Engine.TranslateResourceString(s_yourReignHasEndedText)}";
                UI.Fonts.Age15BlackOnBrown.SetTextCentered(x, y, text, lockedSurface);
                break;
            case GameOverStatus.Won:
                ImageDraw.Required(UI.Graphics.VictoryFrames, index: 0).Show(DeadPanel.AbsoluteLeft + PyreAnimationView.WinLeft, DeadPanel.AbsoluteTop, lockedSurface);
                text = $"{UI.Engine.StrategicMap.Players.GetPlayers(GameOverEvent.Player).GetNameWithRace()}, {UI.Engine.TranslateResourceString(s_youWereVictoriousText)}";
                UI.Fonts.Age15WhiteOnGrey.SetTextCentered(x, y, text, lockedSurface);
                break;
            case GameOverStatus.None:
            default:
                break;
        }
    }

    // AOWPyreScrn.pas:110
    public void DeadPnlKeyDown(in int key, ShiftStates shift)
    {
        switch (key)
        {
            case 13:
            case 27:
                FinishScreen();
                break;
            default:
                break;
        }
    }

    private static readonly string s_continueText = "Continue";

    private static readonly string s_replayText = "Replay";

    private static readonly string s_youWereVictoriousText = "you were victorious!";

    private static readonly string s_yourReignHasEndedText = "your reign has ended!";

    private static void ShowResults(ResultsWindow window)
    {
        _ = AudioPlayback.PlaySong(window.UI.Engine.Demo ? "Songs\\Special\\end2.s3m" : "Songs\\Special\\Sunset.it", fadeOut: 2, fadeIn: 2, loop: true);

        _ = (AudioHost.SoundSystem?.SetMusicVolume(0));
        AudioPlayback.FadeMusicVolume(window.UI.SoundDialog.MusicVolumeSlider.Position, speed: 1);
        window.Players.Clear();
        StrategicMap strategicMap = window.UI.Engine.StrategicMap;
        for (int i = 1, last = strategicMap.Players.Count - 1; i <= last; i++)
        {
            if (strategicMap.Players.GetPlayers(i).PlayerType != PlayerType.Independent)
            {
                window.Players.Add(i.TruncateToByte());
            }
        }

        for (int i = 0; i <= 11; i++)
        {
            window.Controls[i].Visible = i < window.Players.Count;
            bool condition = i < window.Players.Count && window.Players[i] == PlayerIdExtensions.ToOriginal(window.UI.Engine.StrategicMap.SeatedPlayer);
            window.Controls[i].Checked = condition;
        }

        if (window.UI.Engine.Campaign is not null && window.UI.Engine.StrategicMap.Players.GetPlayers(window.UI.Engine.StrategicMap.SeatedPlayer).GameOverStatus == GameOverStatus.Lost)
        {
            string replay = window.UI.Engine.TranslateResourceString(s_replayText);
            window.ContinueButton.Text = replay;
            window.ExitButton.Visible = true;
        }
        else
        {
            string continueText = window.UI.Engine.TranslateResourceString(s_continueText);
            window.ContinueButton.Text = continueText;
            window.ExitButton.Visible = false;
        }

        window.UI.ResultsWindow.ResultsPanel.Visible = true;
    }
}
