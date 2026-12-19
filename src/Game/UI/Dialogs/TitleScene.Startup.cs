#nullable disable warnings
using Aow.Game.Audio;
using Aow.Game.Host;
using Aow.Game.Saves;
using Aow.Rtl;

namespace Aow.Game.UI.Dialogs;

public sealed partial class TitleScene
{
    public void ShowScene(bool playMusic)
    {
        SongPlayer? player = AudioHost.SongPlayer;
        if (playMusic && !(player.CurrentIndex >= 0 && player.CurrentIndex < player.Songs.Count && player.Songs[player.CurrentIndex] == "SONGS\\TITLE.IT"))
        {
            player.Songs.Clear();
            _ = player.Songs.Add("SONGS\\TITLE.IT");
            _ = player.Play(0);
        }
        UI.General.Manager.OverlayPriority = 0;
        TitleSceneImages.LoadDiscardableImageData();
        UI.VideoDialog.SetSceneSize(640, H: 480);
        VideoDialog.SetVideoMode(UI.VideoDialog, fullScreen: VideoDialog.ScreenMode.Title);
        UI.VideoDialog.ApplyMode();
        GameHost.MainForm.Display.SetFrameRate(30);
        GameHost.MainForm.DisplayController.UseVerticalBlank = true;
        _redrawBackground = true;
        _pressedButton = _hoverButton = -1;
        _font = _creditsFont = UI.Fonts.Age15WhiteOnGrey;
        Window.WindowManager.ImageLibraryIndexTBack = 4;
        Window.Visible = true;
    }

    public void WindowHide()
    {
        Window.WindowManager.ImageLibraryIndexTBack = 0;
        GameHost.MainForm?.Display.SetFrameRate(30);
        if (GameHost.MainForm is { } form)
        {
            form.DisplayController.UseVerticalBlank = false;
        }

        Window.Visible = false;
        TitleSceneImages.ReleaseDiscardableImageData();
    }

    public void WindowMouseUp(MouseButton button, ShiftStates shift, int x, int y)
    {
        _mouseX = x;
        _mouseY = y;
        if (HitTest() == _pressedButton)
        {
            _selectedButton = _pressedButton;
            switch (_selectedButton)
            {
                case 0:
                    Window.Visible = false;
                    UI.General.PlayButtonSound(0);
                    UI.MultiWindow.Execute("");
                    break;
                case 1:
                    if (!UI.Engine.Demo)
                    {
                        Window.Visible = false;
                        UI.General.PlayButtonSound(0);
                        ShowFactionSelection(UI.FactionSelectionWindow);
                    }
                    else
                    {
                        UI.MessageDialog.ShowDemoMessage();
                    }

                    break;
                case 2:
                    {
                        string tutorial = FileBoundary.ReadName($"{UI.Engine.StartupDirectory}Scenario\\Custom\\TUTORIAL.HSM");
                        FileLogRecord previousFailure = FileBoundary.LastFailure;
                        if (General.LoadGame(UI.General, name: tutorial) && UI.Engine.StrategicMap is { } map)
                        {
                            map.FixedLeaders = true;
                            General.StartGame(UI.General);
                            Window.Visible = false;
                        }
                        else
                        {
                            UI.FileDialogWindow.PresentLoadFailure(tutorial, previousFailure: previousFailure);
                        }
                    }

                    break;
                case 3:
                    UI.General.PlayButtonSound(0);
                    UI.FileDialogWindow.Mode = 0;
                    UI.FileDialogWindow.Window.Visible = true;
                    break;
                case 4:
                    Window.Visible = false;
                    UI.General.PlayButtonSound(0);
                    if (UI.Engine.Demo)
                    {
                        UI.TitleWindow.ShowExitSplash();
                    }
                    else
                    {
                        _ = GameHost.MainForm.CloseRequested();
                    }

                    break;
                default:
                    break;
            }
        }
        _pressedButton = -1;
    }
}
