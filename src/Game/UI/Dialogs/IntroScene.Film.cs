using Aow.Game.Audio;
using Aow.Game.Draw;
using Aow.Game.Video;
using Aow.Rtl;

namespace Aow.Game.UI.Dialogs;

// The film of the intro. FilmPlayer stands in for the form's VideoPlayer component and for the
// DirectSound buffer that AoWIntroScene.pas filled itself.
public sealed partial class IntroScene
{
    private const string FilmName = "IMAGES\\SCENES\\INTRO.AVI";

    private FilmPlayer? _film;

    // AoWIntroScene.pas:131. The original releases the sound system for its own DirectSound buffer and
    // starts it again in ReleaseSound. The film plays through the mixer of the running system here.
    public void Execute()
    {
        CloseFilm();
        _film = OpenFilm();
        if (_film is null)
        {
            UI.TitleScene.ShowScene(true);
            return;
        }

        UI.VideoDialog.SetSceneSize(640, H: 480);
        VideoDialog.SetVideoMode(UI.VideoDialog, fullScreen: VideoDialog.ScreenMode.Title);
        UI.VideoDialog.ApplyMode();
        UI.General.Manager.ImageLibraryIndexTBack = 4;
        _film.Play(AudioHost.SoundSystem);
        Window.Visible = true;
    }

    // AoWIntroScene.pas:180
    public void WindowHide()
    {
        UI.General.Manager.ImageLibraryIndexTBack = 0;
        CloseFilm();
    }

    // AoWIntroScene.pas:186
    public void WindowUpdate()
    {
        Window.SurfaceValid = false;
        if (_film is not { IsPlaying: true })
        {
            Finish();
        }
    }

    // AoWIntroScene.pas:154. The film keeps its size and lies in the middle of the surface.
    public void WindowDrawSurfaceEx(Surface? surface, out bool handled)
    {
        LockedSurface target = default;
        // A window that plays the film has its surface.
        if (_film is { } film && surface!.Lock(ref target).IsSuccess())
        {
            film.Update();
            film.Show((target.Width - film.Width) / 2, (target.Height - film.Height) / 2, surface: target);
            _ = surface.Unlock();
        }

        handled = true;
    }

    public override void Dispose()
    {
        CloseFilm();
        base.Dispose();
    }

    private void CloseFilm()
    {
        _film?.Dispose();
        _film = null;
    }

    private FilmPlayer? OpenFilm()
    {
        try
        {
            return new(RtlHost.Files.Open(UI.Engine.StartupDirectory + FilmName, mode: FileOpenMode.Read | FileOpenMode.ShareDenyWrite), RtlHost.Clock);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            HostLog.Warning(RtlHost.Logger, text: $"The intro film is skipped. {error.GetType().Name}: {error.Message}");
            return null;
        }
    }
}
