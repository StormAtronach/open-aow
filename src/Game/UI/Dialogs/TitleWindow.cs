// Translated from AOWTitleWindow.pas.
using Aow.Game.Audio;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.UI.Windows;
using Aow.Rtl;

namespace Aow.Game.UI.Dialogs;

// splash timer, splash stage
public sealed partial class TitleWindow(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Window MainWindow { get; private set; } = null!;
    public Panel TitlePanel { get; private set; } = null!;
    public Panel SplashPanel { get; private set; } = null!;
    public InterfaceImageLibrary DemoImages { get; private set; } = null!;

    private int _splashTimer;

    // AOWTitleWindow.pas:66
    public void HideSplash()
    {
        DemoImages.ReleaseDiscardableImageData();
        SplashPanel.Visible = false;
        MainWindow.Visible = false;
    }

    // AOWTitleWindow.pas:73
    public void InitializeSplash()
    {
        UI.VideoDialog.SetSceneSize(640, H: 480);
        VideoDialog.SetVideoMode(UI.VideoDialog, fullScreen: VideoDialog.ScreenMode.Title);
        UI.VideoDialog.ApplyMode();
        MainWindow.Visible = true;
        TitlePanel.Visible = false;
        SplashPanel.ImageLibraryTexture = DemoImages;
        SplashPanel.ImageLibraryIndexTexture = 0;
        SplashPanel.Visible = true;
        _splashTimer = 450;
    }

    // AOWTitleWindow.pas:97
    public void ShowExitSplash()
    {
        InitializeSplash();
        SplashPanel.ImageLibraryIndexTexture = 2;
        _splashTimer = 300;
    }

    // AOWTitleWindow.pas:105
    public void NextSplash()
        /* TODO: Implement Forms.Close in the platform or editor service. */
        => throw new NotImplementedException();

    // AOWTitleWindow.pas:87
    public void ShowSplash()
    {
        InitializeSplash();
        AudioHost.SongPlayer.Songs.Clear();
        _ = AudioHost.SongPlayer.Songs.Add("SONGS\\TITLE.IT");
        _ = AudioHost.SongPlayer.Play(0);
        SplashPanel.ImageLibraryIndexTexture = 0;
        _splashTimer = 450;
    }

    // AOWTitleWindow.pas:42
    public void TitleWinDrawSurface(Surface? surface, int X, int Y)
    {
        if (UI.FactionSelectionWindow.FactionPanel.Visible && UI.FactionSelectionWindow.Fade >= 0)
        {
            LockedSurface lockedSurface = default;
            // The window passes the display's surface.
            _ = surface!.Lock(ref lockedSurface);
            if (UI.FactionSelectionWindow.FadeDirection == 0)
            {
                ImageDraw.Required(UI.Graphics.FactionWindow, index: UI.FactionSelectionWindow.FadeImage).ShowBlended(UI.FactionSelectionWindow.FactionPanel.AbsoluteLeft, UI.FactionSelectionWindow.FactionPanel.AbsoluteTop, lockedSurface, table: GraphicsState.AlphaBlendTable.LookupTables[100 - UI.FactionSelectionWindow.Fade]);
            }
            else
            {
                ImageDraw.Required(UI.Graphics.FactionWindow, index: UI.FactionSelectionWindow.FadeImage).ShowBlended(UI.FactionSelectionWindow.FactionPanel.AbsoluteLeft, UI.FactionSelectionWindow.FactionPanel.AbsoluteTop, lockedSurface, table: GraphicsState.AlphaBlendTable.LookupTables[UI.FactionSelectionWindow.Fade]);
            }

            _ = surface.Unlock();
        }
    }

    // AOWTitleWindow.pas:61
    public void TitlePnlDrawBack(LockedSurface lockedSurface) => ImageDraw.Required(UI.Graphics.FactionWindow, index: 0).Show(UI.FactionSelectionWindow.FactionPanel.AbsoluteLeft, UI.FactionSelectionWindow.FactionPanel.AbsoluteTop, lockedSurface);

    // AOWTitleWindow.pas:115
    public void SplashPnlUpdate()
    {
        _splashTimer -= 1;
        if (_splashTimer == 0)
        {
            NextSplash();
        }
    }

    // AOWTitleWindow.pas:121
    public void SplashPnlKeyDown(in int key, ShiftStates shift)
    {
        if (key == 27)
        {
            HideSplash();
            UI.TitleScene.ShowScene(false);
        }
        else
        {
            if (!shift.Contains(ShiftStates.Alt))
            {
                NextSplash();
            }
        }
    }

    // AOWTitleWindow.pas:131
    public void SplashPnlMouseDown(MouseButton button, ShiftStates shift, int X, int Y) => NextSplash();
}
