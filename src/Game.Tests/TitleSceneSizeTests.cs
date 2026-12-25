using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.UI.Dialogs;
using Aow.Platform;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 579. The full screen title scene takes the size the rules give, the frames before the
/// title draw are a whole-number letterbox, the scroll image covers the width, and the menus sit
/// on that width. The host is headless: a null display, no window, no sound.
/// </summary>
public sealed class TitleSceneSizeTests(ITestOutputHelper output)
{
    [InstalledFact]
    public void FullScreenOptionOffStartsAtTheChosenDisplaySize()
        => Boot(fullscreen: true, allowSwitches: false, displayWidth: 1_280, displayHeight: 720, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 640, windowHeight: 480,
            body: (form, displayHost) => Exercise(form, displayHost, expectedWidth: 1_280, expectedHeight: 720, outputWidth: 1_920, outputHeight: 1_080, allowSwitches: false, cover: false));

    [InstalledFact]
    public void FullScreenOptionOnUsesWideTitleOn1080()
        => Boot(fullscreen: true, allowSwitches: true, displayWidth: 1_280, displayHeight: 720, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 640, windowHeight: 480,
            body: (form, displayHost) => Exercise(form, displayHost, expectedWidth: 960, expectedHeight: 480, outputWidth: 1_920, outputHeight: 1_080, allowSwitches: true, cover: true));

    [InstalledFact]
    public void FullScreenOptionOnUses853On1440()
        => Boot(fullscreen: true, allowSwitches: true, displayWidth: 1_280, displayHeight: 720, desktopWidth: 2_560, desktopHeight: 1_440, windowWidth: 640, windowHeight: 480,
            body: (form, displayHost) => Exercise(form, displayHost, expectedWidth: 853, expectedHeight: 480, outputWidth: 2_560, outputHeight: 1_440, allowSwitches: true, cover: true));

    [InstalledFact]
    public void WidestDisplayListTitleCoversTheWidth()
    {
        IReadOnlyList<(int Width, int Height)> sizes = PixelFormats.IntegerScaleSizes(3_840, 2_160);
        (int widestWidth, int widestHeight) = sizes[^1];
        output.WriteLine($"widest {widestWidth}x{widestHeight} of {sizes.Count}");
        Boot(fullscreen: true, allowSwitches: false, displayWidth: widestWidth, displayHeight: widestHeight, desktopWidth: 3_840, desktopHeight: 2_160, windowWidth: 640, windowHeight: 480,
            body: (form, displayHost) => Exercise(form, displayHost, expectedWidth: widestWidth, expectedHeight: widestHeight, outputWidth: 3_840, outputHeight: 2_160, allowSwitches: false, cover: true));
    }

    [InstalledFact]
    public void TitleAt640CoversAndPlacesMenus()
        => Boot(fullscreen: true, allowSwitches: false, displayWidth: 640, displayHeight: 480, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 640, windowHeight: 480,
            body: (form, displayHost) => Exercise(form, displayHost, expectedWidth: 640, expectedHeight: 480, outputWidth: 1_920, outputHeight: 1_080, allowSwitches: false, cover: true));

    [InstalledFact]
    public void WindowedTitleFollowsTheWindowWithTheOptionOff()
        => Boot(fullscreen: false, allowSwitches: false, displayWidth: 1_280, displayHeight: 720, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 800, windowHeight: 600,
            body: (form, displayHost) => Exercise(form, displayHost, expectedWidth: 800, expectedHeight: 600, outputWidth: 800, outputHeight: 600, allowSwitches: false, cover: false));

    [InstalledFact]
    public void WindowedTitleFollowsTheWindowWithTheOptionOn()
        => Boot(fullscreen: false, allowSwitches: true, displayWidth: 1_280, displayHeight: 720, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 800, windowHeight: 600,
            body: (form, displayHost) => Exercise(form, displayHost, expectedWidth: 800, expectedHeight: 600, outputWidth: 800, outputHeight: 600, allowSwitches: true, cover: false));

    // Issue 663. The toolkit is laid out for the window, and never for less than the minimum image:
    // 640 by 480 unless the run sets another one.
    [InstalledFact]
    public void TheLayoutIsNeverBelow640By480ByDefault()
    {
        AssertLayout(minimumImage: null, windowWidth: 500, windowHeight: 400, expectedWidth: 640, expectedHeight: 480);
        AssertLayout(minimumImage: null, windowWidth: 734, windowHeight: 372, expectedWidth: 734, expectedHeight: 480);
        AssertLayout(minimumImage: null, windowWidth: 640, windowHeight: 480, expectedWidth: 640, expectedHeight: 480);
        AssertLayout(minimumImage: null, windowWidth: 800, windowHeight: 600, expectedWidth: 800, expectedHeight: 600);
    }

    [InstalledFact]
    public void TheLayoutFollowsAnotherMinimumImage()
    {
        AssertLayout(minimumImage: (734, 372), windowWidth: 734, windowHeight: 372, expectedWidth: 734, expectedHeight: 372);
        AssertLayout(minimumImage: (734, 372), windowWidth: 640, windowHeight: 480, expectedWidth: 734, expectedHeight: 480);
        AssertLayout(minimumImage: (1_000, 700), windowWidth: 800, windowHeight: 600, expectedWidth: 1_000, expectedHeight: 700);
    }

    // The panels of the title menus are 480 high and slide in, so on a lower image a redraw reaches
    // past the bottom of the surface.
    [InstalledFact]
    public void AMenuThatSlidesInDrawsOnAnImageLowerThanItsPanel()
        => Boot(fullscreen: false, allowSwitches: false, displayWidth: 640, displayHeight: 480, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 734, windowHeight: 372,
            minimumImage: (734, 372),
            body: (form, _) =>
            {
                Step(form);
                form.UI.MultiWindow.Execute("");
                for (int i = 0; i < 60; i++)
                {
                    Step(form);
                }

                Assert.True(form.UI.MultiWindow.GamePanel.Visible);
                Assert.Equal(0, form.UI.MultiWindow.GamePanel.WinTop);
            });

    // A finger is the pointer without a cursor. The game still knows where it is.
    [InstalledFact]
    public void AFingerHasNoCursor()
        => Boot(fullscreen: false, allowSwitches: false, displayWidth: 640, displayHeight: 480, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 640, windowHeight: 480,
            body: (form, displayHost) =>
            {
                displayHost.Mouse = (100, 100);
                Step(form);
                Assert.NotEqual(default, actual: form.FLastCursorRectangle);
                displayHost.CursorShown = false;
                Step(form);
                Assert.Equal(default, actual: form.FLastCursorRectangle);
                int x = -1, y = -1;
                form.Display.GetMousePosition(ref x, ref y);
                Assert.Equal((100, 100), (x, y));
                displayHost.CursorShown = true;
                Step(form);
                Assert.NotEqual(default, actual: form.FLastCursorRectangle);
            });

    // The minimum image is the window's. Full screen takes its image from the video settings, and a
    // layout wider or higher than that image would put the task bar and the scanner off the screen.
    [InstalledFact]
    public void FullScreenIgnoresTheMinimumImageOfTheWindow()
    {
        RoundTrip(minimumWidth: 734, minimumHeight: 372);
        RoundTrip(minimumWidth: 800, minimumHeight: 600);

        void RoundTrip(int minimumWidth, int minimumHeight)
            => Boot(fullscreen: false, allowSwitches: false, displayWidth: 640, displayHeight: 480, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: minimumWidth, windowHeight: minimumHeight,
                minimumImage: (minimumWidth, minimumHeight),
                loadSave: true,
                body: (form, displayHost) =>
                {
                    Step(form);
                    AssertManager(form, expectedWidth: minimumWidth, expectedHeight: minimumHeight);
                    ToggleFullScreen(form, displayHost, label: "to full screen");
                    Assert.True(displayHost.Fullscreen);
                    AssertManager(form, expectedWidth: 640, expectedHeight: 480);
                    ToggleFullScreen(form, displayHost, label: "back to the window");
                    Assert.False(displayHost.Fullscreen);
                    // The headless host keeps one size, so the window's comes back by hand, as in AltEnterRoundTrip.
                    form.Display.ResizeBackSurfaces(minimumWidth, minimumHeight);
                    Step(form);
                    AssertManager(form, expectedWidth: minimumWidth, expectedHeight: minimumHeight);
                });
    }

    private static void AssertManager(MainForm form, int expectedWidth, int expectedHeight)
    {
        Assert.Equal((expectedWidth, expectedHeight), (form.Display.BackSurfaceWidth, form.Display.BackSurfaceHeight));
        Assert.Equal((expectedWidth, expectedHeight), (form.UI.General.Manager.WinWidth, form.UI.General.Manager.WinHeight));
    }

    private void AssertLayout((int Width, int Height)? minimumImage, int windowWidth, int windowHeight, int expectedWidth, int expectedHeight)
        => Boot(fullscreen: false, allowSwitches: false, displayWidth: 640, displayHeight: 480, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: windowWidth, windowHeight: windowHeight,
            minimumImage: minimumImage,
            body: (form, _) =>
            {
                form.DisplayResizeBackSurface(windowWidth, windowHeight);
                Assert.Equal((windowWidth, windowHeight), (form.Display.BackSurfaceWidth, form.Display.BackSurfaceHeight));
                Assert.Equal((expectedWidth, expectedHeight), (form.UI.General.Manager.WinWidth, form.UI.General.Manager.WinHeight));
            });

    // Windowed title, option on. Alt+Enter, then the play scene General.StartGame stores, then
    // the return to the title and Alt+Enter again.
    [InstalledFact]
    public void AltEnterAfterReturnFromThePlaySceneWithOptionOn()
        => Boot(fullscreen: false, allowSwitches: true, displayWidth: 1_280, displayHeight: 720, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 800, windowHeight: 600,
            body: (form, displayHost) => AltEnterRoundTrip(form, displayHost, fullWidth: 960, fullHeight: 480));

    [InstalledFact]
    public void AltEnterRoundTripFromWindowedTitleWithOptionOff()
        => Boot(fullscreen: false, allowSwitches: false, displayWidth: 1_280, displayHeight: 720, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 800, windowHeight: 600,
            body: (form, displayHost) => AltEnterRoundTrip(form, displayHost, fullWidth: 1_280, fullHeight: 720));

    // Recheck M1: a windowed title on 1920 by 1080 moves to a 2560 by 1440 desktop, then Alt+Enter.
    [InstalledFact]
    public void RecheckDesktopChangeBeforeAltEnterToWider()
        => Boot(fullscreen: false, allowSwitches: true, displayWidth: 1_280, displayHeight: 720, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 800, windowHeight: 600,
            body: (form, displayHost) => DesktopChangeBeforeAltEnter(form, displayHost, newWidth: 2_560, newHeight: 1_440, ruleWidth: 853, ruleHeight: 480));

    // Recheck M2: the same start, then an 800 by 600 desktop, then Alt+Enter.
    [InstalledFact]
    public void RecheckDesktopChangeBeforeAltEnterToNarrower()
        => Boot(fullscreen: false, allowSwitches: true, displayWidth: 1_280, displayHeight: 720, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 800, windowHeight: 600,
            body: (form, displayHost) => DesktopChangeBeforeAltEnter(form, displayHost, newWidth: 800, newHeight: 600, ruleWidth: 800, ruleHeight: 480));

    // In play, option on, a full screen entry chosen from a window replaces the scene stored at the start.
    [InstalledFact]
    public void ChosenFullScreenEntryFromAWindowReplacesTheStartupScene()
        => Boot(fullscreen: false, allowSwitches: true, displayWidth: 1_280, displayHeight: 720, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 800, windowHeight: 600,
            body: ChooseFullScreenEntryDuringPlay);

    // In play, option on, already full screen. The chosen entry stays across two Alt+Enter presses.
    [InstalledFact]
    public void ChosenFullScreenEntryWhileFullScreenStaysAcrossAltEnter()
        => Boot(fullscreen: true, allowSwitches: true, displayWidth: 1_280, displayHeight: 720, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 640, windowHeight: 480,
            body: ChooseFullScreenEntryWhileFullScreen);

    // Full screen title, option on. The desktop changes while the game stays full screen.
    [InstalledFact]
    public void FullScreenTitleFollowsDesktopChangeTo800By600()
        => Boot(fullscreen: true, allowSwitches: true, displayWidth: 1_280, displayHeight: 720, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 640, windowHeight: 480,
            body: (form, displayHost) => FullScreenDesktopChange(form, displayHost, newWidth: 800, newHeight: 600, ruleWidth: 800, ruleHeight: 480));

    [InstalledFact]
    public void FullScreenTitleFollowsDesktopChangeTo2560By1440()
        => Boot(fullscreen: true, allowSwitches: true, displayWidth: 1_280, displayHeight: 720, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 640, windowHeight: 480,
            body: (form, displayHost) => FullScreenDesktopChange(form, displayHost, newWidth: 2_560, newHeight: 1_440, ruleWidth: 853, ruleHeight: 480));

    // The video dialog's full screen list follows a desktop change, and an old entry is not applied.
    [InstalledFact]
    public void VideoListAfterDesktopChangeOffersOnlyTheCurrentDesktop()
        => Boot(fullscreen: false, allowSwitches: true, displayWidth: 1_280, displayHeight: 720, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 800, windowHeight: 600,
            body: VideoListAfterDesktopChange);

    // Issue 579, fold 4 (B1): a stored size larger than the current desktop fits the desktop and
    // leaves the stored setting intact.
    [InstalledFact]
    public void FullScreenStartWithStoredSizeLargerThanTheDesktopFitsTheDesktop()
        => Boot(fullscreen: true, allowSwitches: false, displayWidth: 1_920, displayHeight: 1_080, desktopWidth: 1_280, desktopHeight: 720, windowWidth: 640, windowHeight: 480,
            body: (form, displayHost) =>
            {
                Step(form);
                Log(form, displayHost, label: "start larger stored");
                Assert.True(displayHost.Fullscreen);
                AssertSurface(form, expectedWidth: 1_280, expectedHeight: 720, label: "start larger stored");
                AssertFittedDesktop(form, displayHost, desktopWidth: 1_280, desktopHeight: 720, label: "start larger stored");
                AssertLetterbox(displayHost, outputWidth: 1_280, outputHeight: 720);
                Assert.Equal((1_920, 1_080), actual: (form.UI.VideoDialog.DisplayWidth, form.UI.VideoDialog.DisplayHeight));
            });

    [InstalledFact]
    public void PlaySceneFitsWhenTheDesktopShrinksWhileFullScreen()
        => Boot(fullscreen: true, allowSwitches: true, displayWidth: 1_920, displayHeight: 1_080, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 640, windowHeight: 480,
            body: (form, displayHost) =>
            {
                Step(form);
                VideoDialog video = form.UI.VideoDialog;
                video.SetSceneSize(video.DisplayWidth, H: video.DisplayHeight);
                VideoDialog.SetVideoMode(video, fullScreen: VideoDialog.ScreenMode.Game);
                Step(form);
                AssertSurface(form, expectedWidth: 1_920, expectedHeight: 1_080, label: "play before shrink");
                AssertFittedDesktop(form, displayHost, desktopWidth: 1_920, desktopHeight: 1_080, label: "play before shrink");
                displayHost.DesktopSize = (1_280, 720);
                form.Resize(1_280, 720);
                Step(form);
                Step(form);
                Log(form, displayHost, label: "play after full screen shrink");
                Assert.True(displayHost.Fullscreen);
                AssertSurface(form, expectedWidth: 1_280, expectedHeight: 720, label: "play after full screen shrink");
                AssertFittedDesktop(form, displayHost, desktopWidth: 1_280, desktopHeight: 720, label: "play after full screen shrink");
                Assert.Equal((1_920, 1_080), actual: (video.DisplayWidth, video.DisplayHeight));
            });

    [InstalledFact]
    public void PlaySceneFitsOnAltEnterAfterTheDesktopShrinksWhileWindowed()
        => Boot(fullscreen: false, allowSwitches: true, displayWidth: 1_920, displayHeight: 1_080, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 800, windowHeight: 600,
            body: (form, displayHost) =>
            {
                Step(form);
                VideoDialog video = form.UI.VideoDialog;
                video.SetSceneSize(video.DisplayWidth, H: video.DisplayHeight);
                VideoDialog.SetVideoMode(video, fullScreen: VideoDialog.ScreenMode.Game);
                Step(form);
                displayHost.DesktopSize = (1_280, 720);
                form.DesktopChanged();
                form.KeyDown(13, shift: ShiftStates.Alt);
                Step(form);
                Log(form, displayHost, label: "play after windowed shrink and alt-enter");
                Assert.True(displayHost.Fullscreen);
                AssertSurface(form, expectedWidth: 1_280, expectedHeight: 720, label: "play after windowed shrink and alt-enter");
                AssertFittedDesktop(form, displayHost, desktopWidth: 1_280, desktopHeight: 720, label: "play after windowed shrink and alt-enter");
                Assert.Equal((1_920, 1_080), actual: (video.DisplayWidth, video.DisplayHeight));
            });

    [InstalledFact]
    public void StoredDisplaySizeSurvivesShrinkAndAppliesWhenTheDesktopGrowsBack()
        => Boot(fullscreen: true, allowSwitches: false, displayWidth: 1_920, displayHeight: 1_080, desktopWidth: 1_280, desktopHeight: 720, windowWidth: 640, windowHeight: 480,
            body: (form, displayHost) =>
            {
                Step(form);
                VideoDialog video = form.UI.VideoDialog;
                AssertSurface(form, expectedWidth: 1_280, expectedHeight: 720, label: "start shrunk");
                AssertFittedDesktop(form, displayHost, desktopWidth: 1_280, desktopHeight: 720, label: "start shrunk");
                Assert.Equal((1_920, 1_080), actual: (video.DisplayWidth, video.DisplayHeight));

                displayHost.DesktopSize = (1_920, 1_080);
                form.DesktopChanged();
                Step(form);
                Step(form);
                Log(form, displayHost, label: "title after grow back");
                AssertSurface(form, expectedWidth: 1_920, expectedHeight: 1_080, label: "title after grow back");
                AssertFittedDesktop(form, displayHost, desktopWidth: 1_920, desktopHeight: 1_080, label: "title after grow back");
                Assert.Equal((1_920, 1_080), actual: (video.DisplayWidth, video.DisplayHeight));

                video.SetSceneSize(video.DisplayWidth, H: video.DisplayHeight);
                VideoDialog.SetVideoMode(video, fullScreen: VideoDialog.ScreenMode.Game);
                Step(form);
                displayHost.DesktopSize = (1_280, 720);
                form.Resize(1_280, 720);
                Step(form);
                Step(form);
                AssertSurface(form, expectedWidth: 1_280, expectedHeight: 720, label: "play shrunk");
                Assert.Equal((1_920, 1_080), actual: (video.DisplayWidth, video.DisplayHeight));

                displayHost.DesktopSize = (1_920, 1_080);
                form.Resize(1_920, 1_080);
                Step(form);
                Step(form);
                Log(form, displayHost, label: "play after grow back");
                AssertSurface(form, expectedWidth: 1_920, expectedHeight: 1_080, label: "play after grow back");
                AssertFittedDesktop(form, displayHost, desktopWidth: 1_920, desktopHeight: 1_080, label: "play after grow back");
                Assert.Equal((1_920, 1_080), actual: (video.DisplayWidth, video.DisplayHeight));
            });

    [InstalledFact]
    public void FullScreenOptionOffOnTinyDesktopFallsBackToTitleRuleSize()
        => Boot(fullscreen: true, allowSwitches: false, displayWidth: 1_920, displayHeight: 1_080, desktopWidth: 600, desktopHeight: 400, windowWidth: 640, windowHeight: 480,
            body: (form, displayHost) =>
            {
                Step(form);
                Log(form, displayHost, label: "tiny desktop option off");
                AssertSurface(form, expectedWidth: 600, expectedHeight: 480, label: "tiny desktop option off");
                Assert.Equal((1_920, 1_080), actual: (form.UI.VideoDialog.DisplayWidth, form.UI.VideoDialog.DisplayHeight));
                PresentedView lastView = displayHost.Presented[^1];
                Assert.True(lastView.SourceWidth == 600 && lastView.SourceHeight == 480 && lastView.Scale == 1 && lastView.Left == 0 && lastView.Top == -40,
                    userMessage: $"frame {lastView.SourceWidth}x{lastView.SourceHeight} scale {lastView.Scale} at {lastView.Left},{lastView.Top}");
            });

    [InstalledFact]
    public void FullScreenAfterAltEnterRoundTripStaysFullScreenOnDesktopChange()
        => Boot(fullscreen: true, allowSwitches: true, displayWidth: 1_920, displayHeight: 1_080, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 640, windowHeight: 480,
            body: (form, displayHost) =>
            {
                Step(form);
                VideoDialog video = form.UI.VideoDialog;
                video.SetSceneSize(video.DisplayWidth, H: video.DisplayHeight);
                VideoDialog.SetVideoMode(video, fullScreen: VideoDialog.ScreenMode.Game);
                Step(form);
                ToggleFullScreen(form, displayHost, label: "round trip windowed");
                form.Display.ResizeBackSurfaces(800, 600);
                Step(form);
                ToggleFullScreen(form, displayHost, label: "round trip full");
                displayHost.DesktopSize = (1_280, 720);
                form.Resize(1_280, 720);
                Step(form);
                Step(form);
                Log(form, displayHost, label: "round trip after desktop shrink");
                Assert.True(displayHost.Fullscreen, userMessage: "desktop change left full screen after Alt+Enter round trip");
                AssertSurface(form, expectedWidth: 1_280, expectedHeight: 720, label: "round trip after desktop shrink");
                AssertFittedDesktop(form, displayHost, desktopWidth: 1_280, desktopHeight: 720, label: "round trip after desktop shrink");
                Assert.Equal((1_920, 1_080), actual: (video.DisplayWidth, video.DisplayHeight));
            });

    // Issue 579, fold 5 (B1): a desktop event that leaves the applied size unchanged does not mark
    // ModeChanged or run General.ResetLayout, so open windows in play stay open.
    [InstalledFact]
    public void DesktopEventWithUnchangedDesktopInFullScreenPlayKeepsOpenWindows()
        => Boot(fullscreen: true, allowSwitches: true, displayWidth: 1_280, displayHeight: 720, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 640, windowHeight: 480,
            body: (form, displayHost) =>
            {
                OpenMagicWindowInLoadedGame(form);
                AssertSurface(form, expectedWidth: 1_280, expectedHeight: 720, label: "unchanged desktop before");
                form.DesktopChanged();
                Assert.False(form.UI.VideoDialog.ModeChanged, userMessage: "DesktopChanged marked ModeChanged when the applied size did not change");
                form.Resize(1_280, 720);
                Assert.False(form.UI.VideoDialog.ModeChanged, userMessage: "Resize marked ModeChanged when the applied size did not change");
                Step(form);
                Step(form);
                Log(form, displayHost, label: "unchanged desktop after");
                Assert.True(displayHost.Fullscreen);
                AssertSurface(form, expectedWidth: 1_280, expectedHeight: 720, label: "unchanged desktop after");
                Assert.True(form.UI.MagicWindow.Window.Visible, userMessage: "open magic window closed after an unchanged desktop event");
            }, loadSave: true);

    [InstalledFact]
    public void DesktopGrowWhileStoredSizeFitsInFullScreenPlayKeepsOpenWindows()
        => Boot(fullscreen: true, allowSwitches: true, displayWidth: 1_280, displayHeight: 720, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 640, windowHeight: 480,
            body: (form, displayHost) =>
            {
                OpenMagicWindowInLoadedGame(form);
                AssertSurface(form, expectedWidth: 1_280, expectedHeight: 720, label: "grow while fitting before");
                displayHost.DesktopSize = (2_560, 1_440);
                form.DesktopChanged();
                Assert.False(form.UI.VideoDialog.ModeChanged, userMessage: "DesktopChanged marked ModeChanged when the larger desktop still fits the stored size");
                form.Resize(1_280, 720);
                Assert.False(form.UI.VideoDialog.ModeChanged, userMessage: "Resize marked ModeChanged when the larger desktop still fits the stored size");
                Step(form);
                Step(form);
                Log(form, displayHost, label: "grow while fitting after");
                Assert.True(displayHost.Fullscreen);
                AssertSurface(form, expectedWidth: 1_280, expectedHeight: 720, label: "grow while fitting after");
                Assert.True(form.UI.MagicWindow.Window.Visible, userMessage: "open magic window closed after the desktop grew while the stored size fit");
            }, loadSave: true);

    [InstalledFact]
    public void WindowedPlaySameSizeResizeAndDesktopEventKeepOpenWindows()
        => Boot(fullscreen: false, allowSwitches: true, displayWidth: 1_280, displayHeight: 720, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 800, windowHeight: 600,
            body: (form, displayHost) =>
            {
                OpenMagicWindowInLoadedGame(form);
                AssertSurface(form, expectedWidth: 800, expectedHeight: 600, label: "windowed before");
                form.DesktopChanged();
                form.Resize(800, 600);
                Step(form);
                Step(form);
                Log(form, displayHost, label: "windowed after");
                Assert.False(displayHost.Fullscreen);
                AssertSurface(form, expectedWidth: 800, expectedHeight: 600, label: "windowed after");
                Assert.True(form.UI.MagicWindow.Window.Visible, userMessage: "open magic window closed in windowed play after a same-size resize or desktop event");
            }, loadSave: true);

    // Review repro R3: portrait desktop, option on, full screen.
    [InstalledFact]
    public void ReviewPortraitDesktopWithOptionOn()
        => Boot(fullscreen: true, allowSwitches: true, displayWidth: 1_280, displayHeight: 720, desktopWidth: 1_080, desktopHeight: 1_920, windowWidth: 640, windowHeight: 480,
            body: (form, displayHost) =>
            {
                Step(form);
                Log(form, displayHost, label: "portrait 1080x1920");
                AssertSurface(form, expectedWidth: 1_080, expectedHeight: 480, label: "portrait");
                AssertOne(displayHost.Presented[^1], outputWidth: 1_080, outputHeight: 1_920);
                AssertMenuWidth(form, expectedWidth: 1_080);
            });

    [InstalledFact]
    public void PortraitDesktop1440By2560WithOptionOn()
        => Boot(fullscreen: true, allowSwitches: true, displayWidth: 1_280, displayHeight: 720, desktopWidth: 1_440, desktopHeight: 2_560, windowWidth: 640, windowHeight: 480,
            body: (form, displayHost) =>
            {
                Step(form);
                Log(form, displayHost, label: "portrait 1440x2560");
                AssertSurface(form, expectedWidth: 720, expectedHeight: 480, label: "1440x2560");
                AssertOne(displayHost.Presented[^1], outputWidth: 1_440, outputHeight: 2_560);
                AssertMenuWidth(form, expectedWidth: 720);
            });

    [InstalledFact]
    public void NarrowDesktop1200By960WithOptionOn()
        => Boot(fullscreen: true, allowSwitches: true, displayWidth: 1_280, displayHeight: 720, desktopWidth: 1_200, desktopHeight: 960, windowWidth: 640, windowHeight: 480,
            body: (form, displayHost) =>
            {
                Step(form);
                Log(form, displayHost, label: "narrow 1200x960");
                AssertSurface(form, expectedWidth: 1_200, expectedHeight: 480, label: "1200x960");
                AssertOne(displayHost.Presented[^1], outputWidth: 1_200, outputHeight: 960);
                AssertMenuWidth(form, expectedWidth: 1_200);
            });

    // Outside the rule (below 640 by 480): the surface stays W by 480 and crops at scale 1.
    [InstalledFact]
    public void TinyDesktop600By400WithOptionOnCropsAtScaleOne()
        => Boot(fullscreen: true, allowSwitches: true, displayWidth: 1_280, displayHeight: 720, desktopWidth: 600, desktopHeight: 400, windowWidth: 640, windowHeight: 480,
            body: (form, displayHost) =>
            {
                Step(form);
                Log(form, displayHost, label: "tiny 600x400");
                AssertSurface(form, expectedWidth: 600, expectedHeight: 480, label: "600x400");
                Assert.NotEmpty(displayHost.Presented);
                foreach (PresentedView view in displayHost.Presented)
                {
                    Assert.True(view.SourceWidth == 600 && view.SourceHeight == 480 && view.Scale == 1
                        && view.Left == 0 && view.Top == -40 && view.OutputWidth == 600 && view.OutputHeight == 400,
                        userMessage: $"frame {view.SourceWidth}x{view.SourceHeight} scale {view.Scale} at {view.Left},{view.Top} on {view.OutputWidth}x{view.OutputHeight}");
                }

                Assert.Equal(640, actual: form.UI.General.Manager.WinWidth);
                Assert.Equal(480, actual: form.UI.General.Manager.WinHeight);
            });

    // Review repro R5: stored display width 0, windowed start, option off, Alt+Enter to full screen.
    [InstalledFact]
    public void ReviewAltEnterWithStoredWidthZero()
        => Boot(fullscreen: false, allowSwitches: false, displayWidth: 0, displayHeight: 480, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 800, windowHeight: 600,
            body: AltEnterWithInvalidStoredSize);

    [InstalledFact]
    public void AltEnterWithStoredNegativeWidth()
        => Boot(fullscreen: false, allowSwitches: false, displayWidth: -800, displayHeight: 480, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 800, windowHeight: 600,
            body: AltEnterWithInvalidStoredSize);

    [InstalledFact]
    public void FullScreenWithStoredNegativeHeightUsesDefaultSize()
        => Boot(fullscreen: true, allowSwitches: false, displayWidth: 1_280, displayHeight: -720, desktopWidth: 1_920, desktopHeight: 1_080, windowWidth: 800, windowHeight: 600,
            body: (form, displayHost) =>
            {
                Step(form);
                Log(form, displayHost, label: "full screen negative height");
                Assert.True(displayHost.Fullscreen, userMessage: "full screen run left full screen");
                AssertSurface(form, expectedWidth: 640, expectedHeight: 480, label: "negative height");
                AssertOne(displayHost.Presented[^1], outputWidth: 1_920, outputHeight: 1_080);
            });

    private void AltEnterRoundTrip(MainForm form, HeadlessDisplayHost displayHost, int fullWidth, int fullHeight)
    {
        Step(form);
        Log(form, displayHost, label: "windowed");
        Assert.False(displayHost.Fullscreen);
        AssertSurface(form, expectedWidth: 800, expectedHeight: 600, label: "windowed");
        AssertOne(displayHost.Presented[^1], outputWidth: 800, outputHeight: 600);

        ToggleFullScreen(form, displayHost, label: "alt-enter full");
        AssertSurface(form, expectedWidth: fullWidth, expectedHeight: fullHeight, label: "alt-enter full");
        AssertOne(displayHost.Presented[^1], outputWidth: 1_920, outputHeight: 1_080);

        ToggleFullScreen(form, displayHost, label: "alt-enter windowed");
        Assert.False(displayHost.Fullscreen);
        // The headless host stores one size for both image and window. Restore the 800 by 600
        // window that SDL reads from the OS after leaving full screen.
        form.Display.ResizeBackSurfaces(800, 600);
        Step(form);
        AssertSurface(form, expectedWidth: 800, expectedHeight: 600, label: "alt-enter windowed");
        AssertOne(displayHost.Presented[^1], outputWidth: 800, outputHeight: 600);

        form.Display.ResizeBackSurfaces(800, 600);
        // General.StartGame stores the chosen display size as the play scene (General.cs:1019)
        // and leaves the title. The return has to mark the title again. A path that left the
        // play scene in place enters full screen at 1280 by 720 with the option on.
        VideoDialog video = form.UI.VideoDialog;
        video.SetSceneSize(video.DisplayWidth, H: video.DisplayHeight);
        VideoDialog.SetVideoMode(video, fullScreen: VideoDialog.ScreenMode.Game);
        form.UI.General.ReturnToTitle();
        Step(form);
        Log(form, displayHost, label: "windowed return");
        AssertSurface(form, expectedWidth: 800, expectedHeight: 600, label: "windowed return");

        ToggleFullScreen(form, displayHost, label: "alt-enter after return");
        AssertSurface(form, expectedWidth: fullWidth, expectedHeight: fullHeight, label: "alt-enter after return");
        AssertOne(displayHost.Presented[^1], outputWidth: 1_920, outputHeight: 1_080);
        AssertHit(form);
    }

    private void ToggleFullScreen(MainForm form, HeadlessDisplayHost displayHost, string label)
    {
        bool wasFullscreen = displayHost.Fullscreen;
        form.KeyDown(13, shift: ShiftStates.Alt);
        Step(form);
        Log(form, displayHost, label: label);
        Assert.Equal(!wasFullscreen, actual: displayHost.Fullscreen);
    }

    private void DesktopChangeBeforeAltEnter(MainForm form, HeadlessDisplayHost displayHost, int newWidth, int newHeight, int ruleWidth, int ruleHeight)
    {
        Step(form);
        Log(form, displayHost, label: "windowed before desktop change");
        AssertSurface(form, expectedWidth: 800, expectedHeight: 600, label: "windowed before desktop change");
        displayHost.DesktopSize = (newWidth, newHeight);
        Assert.Equal((ruleWidth, ruleHeight), actual: form.UI.VideoDialog.FullscreenTitleSize());
        form.KeyDown(13, shift: ShiftStates.Alt);
        Step(form);
        Log(form, displayHost, label: "after desktop change");
        Assert.True(displayHost.Fullscreen);
        AssertSurface(form, expectedWidth: ruleWidth, expectedHeight: ruleHeight, label: "after desktop change");
        AssertOne(displayHost.Presented[^1], outputWidth: newWidth, outputHeight: newHeight);
    }

    private void ChooseFullScreenEntryDuringPlay(MainForm form, HeadlessDisplayHost displayHost)
    {
        Step(form);
        VideoDialog video = form.UI.VideoDialog;
        video.SetSceneSize(video.DisplayWidth, H: video.DisplayHeight);
        VideoDialog.SetVideoMode(video, fullScreen: VideoDialog.ScreenMode.Game);
        Assert.Equal((1_280, 720), actual: (video.DisplayWidth, video.DisplayHeight));
        video.ShowModes();
        IReadOnlyList<(int Width, int Height)> sizes = displayHost.FullscreenSizes ?? throw new InvalidOperationException("The desktop list is missing.");
        int sizeIndex = -1;
        for (int i = 0; i < sizes.Count; i++)
        {
            if (sizes[i].Width == 1_920 && sizes[i].Height == 1_080)
            {
                sizeIndex = i;
            }
        }

        Assert.True(sizeIndex >= 0, userMessage: "1920 by 1080 is not in the full screen list");
        video.DisplayModesList.Selected = sizeIndex + 1;
        video.ApplyBtnClick();
        Step(form);
        Log(form, displayHost, label: "chosen entry");
        Assert.True(displayHost.Fullscreen);
        Assert.Equal((1_920, 1_080), actual: (video.DisplayWidth, video.DisplayHeight));
        AssertSurface(form, expectedWidth: 1_920, expectedHeight: 1_080, label: "chosen entry");
        ToggleFullScreen(form, displayHost, label: "chosen entry window");
        form.Display.ResizeBackSurfaces(800, 600);
        Step(form);
        ToggleFullScreen(form, displayHost, label: "chosen entry again");
        AssertSurface(form, expectedWidth: 1_920, expectedHeight: 1_080, label: "chosen entry again");
    }

    private void ChooseFullScreenEntryWhileFullScreen(MainForm form, HeadlessDisplayHost displayHost)
    {
        Step(form);
        Log(form, displayHost, label: "full screen title before the choice");
        AssertSurface(form, expectedWidth: 960, expectedHeight: 480, label: "full screen title before the choice");
        VideoDialog video = form.UI.VideoDialog;
        video.SetSceneSize(video.DisplayWidth, H: video.DisplayHeight);
        VideoDialog.SetVideoMode(video, fullScreen: VideoDialog.ScreenMode.Game);
        Step(form);
        Assert.Equal((1_280, 720), actual: (video.DisplayWidth, video.DisplayHeight));
        AssertSurface(form, expectedWidth: 1_280, expectedHeight: 720, label: "play scene");
        video.ShowModes();
        int selected = FullScreenListIndex(video, width: 1_920, height: 1_080);
        video.DisplayModesList.Selected = selected;
        video.ApplyBtnClick();
        Step(form);
        Log(form, displayHost, label: "chosen while full screen");
        Assert.True(displayHost.Fullscreen);
        Assert.Equal((1_920, 1_080), actual: (video.DisplayWidth, video.DisplayHeight));
        AssertSurface(form, expectedWidth: 1_920, expectedHeight: 1_080, label: "chosen while full screen");
        ToggleFullScreen(form, displayHost, label: "chosen while full screen window");
        // The headless host stores one size for the image and the window. The created window is
        // 640 by 480, which SDL restores when full screen ends.
        form.Display.ResizeBackSurfaces(640, 480);
        Step(form);
        ToggleFullScreen(form, displayHost, label: "chosen while full screen again");
        Assert.True(displayHost.Fullscreen);
        AssertSurface(form, expectedWidth: 1_920, expectedHeight: 1_080, label: "chosen while full screen again");
        AssertOne(displayHost.Presented[^1], outputWidth: 1_920, outputHeight: 1_080);
    }

    private void FullScreenDesktopChange(MainForm form, HeadlessDisplayHost displayHost, int newWidth, int newHeight, int ruleWidth, int ruleHeight)
    {
        Step(form);
        Log(form, displayHost, label: "full screen before desktop change");
        AssertSurface(form, expectedWidth: 960, expectedHeight: 480, label: "full screen before desktop change");
        displayHost.DesktopSize = (newWidth, newHeight);
        form.Resize(newWidth, newHeight);
        Step(form);
        Step(form);
        Log(form, displayHost, label: "full screen after desktop change");
        Assert.True(displayHost.Fullscreen);
        Assert.Equal((ruleWidth, ruleHeight), actual: form.UI.VideoDialog.FullscreenTitleSize());
        AssertSurface(form, expectedWidth: ruleWidth, expectedHeight: ruleHeight, label: "full screen after desktop change");
        Assert.NotEmpty(displayHost.Presented);
        AssertOne(displayHost.Presented[^1], outputWidth: newWidth, outputHeight: newHeight);
        Assert.Equal(ruleWidth, actual: displayHost.Presented[^1].SourceWidth);
        Assert.Equal(ruleHeight, actual: displayHost.Presented[^1].SourceHeight);
        PresentedView last = displayHost.Presented[^1];
        if ((newWidth, newHeight) == (800, 600))
        {
            Assert.Equal(1, actual: last.Scale);
            Assert.Equal(0, actual: last.Left);
            Assert.Equal(60, actual: last.Top);
        }
        else if ((newWidth, newHeight) == (2_560, 1_440))
        {
            Assert.Equal(3, actual: last.Scale);
            Assert.Equal(0, actual: last.Left);
            Assert.Equal(0, actual: last.Top);
        }
    }

    private void VideoListAfterDesktopChange(MainForm form, HeadlessDisplayHost displayHost)
    {
        Step(form);
        displayHost.DesktopSize = (800, 600);
        VideoDialog video = form.UI.VideoDialog;
        video.ShowModes();
        List<string> entries = [];
        for (int i = 0; i < video.DisplayModesList.Items.Count; i++)
        {
            entries.Add(video.DisplayModesList.Items[i]);
        }

        string line = $"list on desktop 800x600: {string.Join(separator: " | ", values: entries)}";
        output.WriteLine(line);
        Assert.Equal(2, video.DisplayModesList.Items.Count);
        Assert.Contains(entries, filter: entry => entry.Contains("800x600", comparisonType: StringComparison.Ordinal));
        Assert.DoesNotContain(entries, filter: entry => entry.Contains("1920", comparisonType: StringComparison.Ordinal));
        Assert.DoesNotContain(entries, filter: entry => entry.Contains("1280x720", comparisonType: StringComparison.Ordinal));
        Assert.DoesNotContain(entries, filter: entry => entry.Contains("960x540", comparisonType: StringComparison.Ordinal));
        video.DisplayModesList.Selected = FullScreenListIndex(video, width: 800, height: 600);
        video.ApplyBtnClick();
        Step(form);
        Log(form, displayHost, label: "applied list entry");
        Assert.True(displayHost.Fullscreen);
        Assert.Equal((800, 600), actual: (video.DisplayWidth, video.DisplayHeight));
        AssertSurface(form, expectedWidth: 800, expectedHeight: 600, label: "applied list entry");
    }

    private static int FullScreenListIndex(VideoDialog video, int width, int height)
    {
        for (int i = 0; i < video.DisplayModesList.Items.Count; i++)
        {
            if (video.DisplayModesList.Items[i].Contains($"{width}x{height}", comparisonType: StringComparison.Ordinal))
            {
                return i;
            }
        }

        throw new InvalidOperationException($"{width} by {height} is not in the full screen list.");
    }

    private void AltEnterWithInvalidStoredSize(MainForm form, HeadlessDisplayHost displayHost)
    {
        Step(form);
        AssertSurface(form, expectedWidth: 800, expectedHeight: 600, label: "windowed invalid stored");
        Assert.Equal((640, 480), actual: (form.UI.VideoDialog.DisplayWidth, form.UI.VideoDialog.DisplayHeight));
        Exception? error = Record.Exception(() => ToggleFullScreen(form, displayHost, label: "alt-enter invalid stored"));
        Assert.Null(error);
        Assert.True(displayHost.Fullscreen);
        AssertSurface(form, expectedWidth: 640, expectedHeight: 480, label: "alt-enter invalid stored");
        AssertOne(displayHost.Presented[^1], outputWidth: 1_920, outputHeight: 1_080);
    }

    private static void AssertMenuWidth(MainForm form, int expectedWidth)
    {
        string line = $"back {form.Display.BackSurfaceWidth}x{form.Display.BackSurfaceHeight} manager {form.UI.General.Manager.WinWidth}x{form.UI.General.Manager.WinHeight} title window {form.UI.TitleScene.Window.WinWidth}x{form.UI.TitleScene.Window.WinHeight}";
        Assert.True(form.Display.BackSurfaceWidth >= 640 && form.UI.General.Manager.WinWidth == expectedWidth && form.UI.TitleScene.Window.WinWidth == expectedWidth, userMessage: line);
    }

    private static void AssertFittedDesktop(MainForm form, HeadlessDisplayHost displayHost, int desktopWidth, int desktopHeight, string label)
    {
        Assert.NotEmpty(displayHost.Presented);
        PresentedView lastView = displayHost.Presented[^1];
        string detail = $"{label}: desktop {desktopWidth}x{desktopHeight} back {form.Display.BackSurfaceWidth}x{form.Display.BackSurfaceHeight} last {lastView.SourceWidth}x{lastView.SourceHeight} scale {lastView.Scale} at {lastView.Left},{lastView.Top} on {lastView.OutputWidth}x{lastView.OutputHeight} manager {form.UI.General.Manager.WinWidth}x{form.UI.General.Manager.WinHeight}";
        Assert.True(lastView.Left >= 0 && lastView.Top >= 0
            && form.Display.BackSurfaceWidth <= desktopWidth && form.Display.BackSurfaceHeight <= desktopHeight
            && form.UI.General.Manager.WinWidth == Math.Max(640, form.Display.BackSurfaceWidth)
            && form.UI.General.Manager.WinHeight == Math.Max(480, form.Display.BackSurfaceHeight),
            userMessage: detail);
        AssertOne(lastView, outputWidth: desktopWidth, outputHeight: desktopHeight);
    }

    private void Exercise(MainForm form, HeadlessDisplayHost displayHost, int expectedWidth, int expectedHeight, int outputWidth, int outputHeight, bool allowSwitches, bool cover)
    {
        Log(form, displayHost, label: "startup");
        Assert.Multiple(
            () => AssertFirst(displayHost, expectedWidth, expectedHeight, outputWidth, outputHeight),
            () => AssertLetterbox(displayHost, outputWidth, outputHeight),
            () => AssertSurface(form, expectedWidth, expectedHeight, label: "startup"),
            () =>
            {
                Step(form);
                Log(form, displayHost, label: "drawn");
                if (cover)
                {
                    AssertScrollCovers(form);
                }

                AssertHit(form);
            },
            () => AssertFileDialog(form, expectedWidth, expectedHeight),
            () => AssertMultiplayer(form, expectedWidth, expectedHeight),
            () => AssertReturn(form, expectedWidth, expectedHeight, label: "win"),
            () => AssertLoss(form, displayHost, expectedWidth, expectedHeight, allowSwitches: allowSwitches),
            () => AssertQuit(form, expectedWidth, expectedHeight),
            () => AssertFactionClose(form, expectedWidth, expectedHeight),
            () => AssertLetterbox(displayHost, outputWidth, outputHeight));
    }

    private void Log(MainForm form, HeadlessDisplayHost displayHost, string label)
    {
        string frames = string.Join(separator: " | ", values: displayHost.Presented.Select(static view => $"{view.SourceWidth}x{view.SourceHeight} scale {view.Scale} at {view.Left},{view.Top} on {view.OutputWidth}x{view.OutputHeight}"));
        string line = $"{label} back {form.Display.BackSurfaceWidth}x{form.Display.BackSurfaceHeight} frames [{frames}]";
        output.WriteLine(line);
        Console.WriteLine(line);
    }

    private static void AssertFirst(HeadlessDisplayHost displayHost, int expectedWidth, int expectedHeight, int outputWidth, int outputHeight)
    {
        Assert.NotEmpty(displayHost.Presented);
        PresentedView firstView = displayHost.Presented[0];
        Assert.True(firstView.SourceWidth == expectedWidth && firstView.SourceHeight == expectedHeight,
            userMessage: $"first frame {firstView.SourceWidth}x{firstView.SourceHeight} scale {firstView.Scale} at {firstView.Left},{firstView.Top} on {firstView.OutputWidth}x{firstView.OutputHeight}, expected {expectedWidth}x{expectedHeight} on {outputWidth}x{outputHeight}");
        AssertOne(firstView, outputWidth, outputHeight);
    }

    private static void AssertLetterbox(HeadlessDisplayHost displayHost, int outputWidth, int outputHeight)
    {
        Assert.NotEmpty(displayHost.Presented);
        foreach (PresentedView view in displayHost.Presented)
        {
            AssertOne(view, outputWidth, outputHeight);
        }
    }

    private static void AssertOne(PresentedView view, int outputWidth, int outputHeight)
    {
        int destinationWidth = view.SourceWidth * view.Scale;
        int destinationHeight = view.SourceHeight * view.Scale;
        Assert.True(view.Scale >= 1 && destinationWidth <= view.OutputWidth && destinationHeight <= view.OutputHeight
            && view.Left == (view.OutputWidth - destinationWidth) / 2 && view.Top == (view.OutputHeight - destinationHeight) / 2
            && view.OutputWidth == outputWidth && view.OutputHeight == outputHeight,
            userMessage: $"frame {view.SourceWidth}x{view.SourceHeight} scale {view.Scale} at {view.Left},{view.Top} dest {destinationWidth}x{destinationHeight} on {view.OutputWidth}x{view.OutputHeight}, output {outputWidth}x{outputHeight}");
    }

    private static void AssertSurface(MainForm form, int expectedWidth, int expectedHeight, string label)
        => Assert.True(form.Display.BackSurfaceWidth == expectedWidth && form.Display.BackSurfaceHeight == expectedHeight,
            userMessage: $"{label} back {form.Display.BackSurfaceWidth}x{form.Display.BackSurfaceHeight}, expected {expectedWidth}x{expectedHeight}");

    private static void AssertFileDialog(MainForm form, int expectedWidth, int expectedHeight)
    {
        form.UI.FileDialogWindow.Window.Visible = true;
        Step(form);
        int left = form.UI.FileDialogWindow.Window.WinLeft;
        int width = form.UI.FileDialogWindow.Window.WinWidth;
        Assert.True(left == (expectedWidth - width) / 2, userMessage: $"file dialog left {left} width {width} on {expectedWidth}");
        AssertSurface(form, expectedWidth, expectedHeight, label: "load-open");
        form.UI.FileDialogWindow.CloseClick();
        Step(form);
        Assert.False(form.UI.FileDialogWindow.Window.Visible);
        AssertSurface(form, expectedWidth, expectedHeight, label: "load-cancel");
    }

    private static void AssertMultiplayer(MainForm form, int expectedWidth, int expectedHeight)
    {
        form.UI.MultiWindow.Execute("");
        Step(form);
        int left = form.UI.MultiWindow.MultiPanel.WinLeft;
        int width = form.UI.MultiWindow.MultiPanel.WinWidth;
        Assert.True(form.UI.MultiWindow.MultiPanel.Visible, userMessage: "multiplayer panel hidden");
        Assert.True(left == (expectedWidth - width) / 2, userMessage: $"multi panel left {left} width {width} on {expectedWidth}");
        AssertSurface(form, expectedWidth, expectedHeight, label: "multi");
        Assert.True(form.UI.TitleScene.Window.WinWidth == expectedWidth, userMessage: $"title window {form.UI.TitleScene.Window.WinWidth} on {expectedWidth}");
    }

    private static void AssertReturn(MainForm form, int expectedWidth, int expectedHeight, string label)
    {
        form.Display.ResizeBackSurfaces(800, 600);
        form.UI.General.ReturnToTitle();
        Step(form);
        AssertSurface(form, expectedWidth, expectedHeight, label: label);
    }

    private static void AssertLoss(MainForm form, HeadlessDisplayHost displayHost, int expectedWidth, int expectedHeight, bool allowSwitches)
    {
        form.UI.VideoDialog.SetSceneSize(640, H: 480);
        VideoDialog.SetVideoMode(form.UI.VideoDialog, fullScreen: VideoDialog.ScreenMode.Title);
        form.UI.VideoDialog.ApplyMode();
        if (displayHost.Fullscreen && allowSwitches)
        {
            AssertSurface(form, expectedWidth: 640, expectedHeight: 480, label: "pyre");
        }

        form.UI.General.ReturnToTitle();
        Step(form);
        AssertSurface(form, expectedWidth, expectedHeight, label: "loss");
    }

    private static void AssertQuit(MainForm form, int expectedWidth, int expectedHeight)
    {
        form.Display.ResizeBackSurfaces(800, 600);
        form.UI.General.ReturnToTitle();
        Step(form);
        AssertSurface(form, expectedWidth, expectedHeight, label: "quit");
    }

    private static void AssertFactionClose(MainForm form, int expectedWidth, int expectedHeight)
    {
        form.Display.ResizeBackSurfaces(800, 600);
        form.UI.FactionSelectionWindow.FactionPanel.Visible = true;
        Step(form);
        int left = form.UI.FactionSelectionWindow.FactionPanel.WinLeft;
        int width = form.UI.FactionSelectionWindow.FactionPanel.WinWidth;
        Assert.True(left == (expectedWidth - width) / 2, userMessage: $"faction panel left {left} width {width} on {expectedWidth}");
        form.UI.FactionSelectionWindow.CloseSelection();
        Step(form);
        Assert.False(form.UI.FactionSelectionWindow.FactionPanel.Visible);
        AssertSurface(form, expectedWidth, expectedHeight, label: "faction-close");
    }

    private static void AssertHit(MainForm form)
    {
        LibraryImage buttonImage = form.UI.TitleScene.TitleSceneImages[10] ?? throw new InvalidOperationException("The title button image is missing.");
        int sceneWidth = form.Display.BackSurfaceWidth;
        int sceneTop = (form.Display.BackSurfaceHeight / 2) - 240;
        int origin = ((buttonImage.Width + sceneWidth) / 2) - 320;
        int x = origin + (120 * 2) + (buttonImage.Width / 2);
        int y = sceneTop + 400;
        form.UI.TitleScene.WindowMouseMove(shift: default, X: x, Y: y);
        Assert.True(form.UI.TitleScene.HitTest() == 2, userMessage: $"hit {form.UI.TitleScene.HitTest()} at {x},{y} on {sceneWidth}");
    }

    private static void AssertScrollCovers(MainForm form)
    {
        LibraryImage image = form.UI.TitleScene.TitleSceneImages[0] ?? throw new InvalidOperationException("The title scroll image is missing.");
        int imageWidth = image.Width;
        int imageHeight = image.Height;
        Surface surface = form.WinDisplayController.GetSurface(1) ?? throw new InvalidOperationException("The title back surface is missing.");
        Assert.True(imageWidth > 0 && imageHeight > 0, userMessage: $"title image {imageWidth}x{imageHeight}");
        LockedSurface lockedSurface = default;
        Assert.Equal(GraphicsResult.Ok, surface.Lock(ref lockedSurface));
        try
        {
            int sceneTop = (lockedSurface.Height / 2) - 240;
            int origin = -(490 % imageWidth);
            int contentRow = -1;
            int band = Math.Min(10, imageHeight);
            for (int row = 0; row < band && contentRow < 0; row++)
            {
                int y = sceneTop + row;
                if (y < 0 || y >= lockedSurface.Height)
                {
                    continue;
                }

                int limit = Math.Min(imageWidth, lockedSurface.Width);
                for (int column = 0; column < limit; column++)
                {
                    if (Pixel(lockedSurface, column, y) != 0)
                    {
                        contentRow = y;
                        break;
                    }
                }
            }

            string note = $"title-image {imageWidth}x{imageHeight} surface {lockedSurface.Width}x{lockedSurface.Height} origin {origin} row {contentRow}";
            Console.WriteLine(note);
            Assert.True(contentRow >= 0, userMessage: $"no scroll pixel in the top {band} rows, {note}");
            int mismatches = 0;
            int firstX = -1;
            for (int x = 0; x < lockedSurface.Width; x++)
            {
                int imageColumn = Mod(x - origin, modulus: imageWidth);
                int reference = imageColumn + origin;
                if (reference < 0)
                {
                    reference += imageWidth;
                }

                if (reference < 0 || reference >= lockedSurface.Width)
                {
                    continue;
                }

                if (Pixel(lockedSurface, x, contentRow) != Pixel(lockedSurface, reference, contentRow))
                {
                    mismatches++;
                    if (firstX < 0)
                    {
                        firstX = x;
                    }
                }
            }

            Assert.True(mismatches == 0, userMessage: $"scroll gaps {mismatches} first x {firstX}, {note}");
        }
        finally
        {
            _ = surface.Unlock();
        }
    }

    private static int Pixel(in LockedSurface surface, int x, int y)
    {
        int index = surface.DataIndex + (y * surface.Pitch) + (x * 2);
        return surface.Data![index] | (surface.Data[index + 1] << 8);
    }

    private static int Mod(int value, int modulus)
    {
        int remainder = value % modulus;
        return remainder < 0 ? remainder + modulus : remainder;
    }

    private static void OpenMagicWindowInLoadedGame(MainForm form)
    {
        for (int i = 0; i < 60 && form.UI.Engine.StrategicMap is null; i++)
        {
            Step(form);
        }

        Assert.NotNull(form.UI.Engine.StrategicMap);
        Step(form);
        Step(form);
        TaskBar.ShowMagicWindow(form.UI.MagicWindow);
        Step(form);
        Assert.True(form.UI.MagicWindow.Window.Visible, userMessage: "magic window did not open in the loaded game");
    }

    internal static void Step(MainForm form) => form.Run((int)form.Display.PresentedFrames + 1);

    internal static void Boot(bool fullscreen, bool allowSwitches, int displayWidth, int displayHeight, int desktopWidth, int desktopHeight, int windowWidth, int windowHeight, Action<MainForm, HeadlessDisplayHost> body, bool loadSave = false, (int Width, int Height)? minimumImage = null)
    {
        // The Engine collection fixture writes the ImageLib and Sound marks back with the statics
        // it restores, so a later boot in this process initializes those units again. The host
        // installed for the boot is put back afterwards, so its file system does not stay.
        DirectoryInfo userDirectory = Directory.CreateTempSubdirectory("openaow-g579-");
        InstalledGameGuard guard = new(InstalledSave.Root);
        IFileSystem previousFiles = RtlHost.Files;
        IClock previousClock = RtlHost.Clock;
        ISettingsStore? previousSettings = RtlHost.Settings;
        IDialogService? previousDialogs = RtlHost.Dialogs;
        bool previousExtensions = RtlHost.WritesOwnExtensions;
        IShellService? previousShell = RtlHost.Shell;
        ILoggerFactory previousLoggerFactory = RtlHost.GlobalLoggerFactory;
        string previousExecutable = LegacyApplication.Application.ExeName;
        Action<string> previousMessage = LegacyApplication.MessageHandler;
        Func<(int Width, int Height)> previousDesktop = VideoDialog.DesktopSize;
        Func<IReadOnlyList<(int Width, int Height)>?> previousSizes = VideoDialog.FullscreenSizes;
        try
        {
            LayeredFileSystem files = new(InstalledSave.Root, userDirectory: userDirectory.FullName);
            MemorySettingsStore settings = new();
            settings.Write(@"\Software\Triumph Studios\Age of Wonders\General\Skip Intro", value: true);
            settings.Write(@"\Software\Triumph Studios\Age of Wonders\Sound\Music Enabled", value: false);
            settings.Write(@"\Software\Triumph Studios\Age of Wonders\Sound\Sound Effects Enabled", value: false);
            settings.Write(@"\Software\Triumph Studios\Age of Wonders\Video\Display Mode", value: fullscreen ? 1 : 0);
            settings.Write(@"\Software\Triumph Studios\Age of Wonders\Video\Display Width", value: displayWidth);
            settings.Write(@"\Software\Triumph Studios\Age of Wonders\Video\Display Height", value: displayHeight);
            settings.Write(@"\Software\Triumph Studios\Age of Wonders\Video\Allow Resolution Switches", value: allowSwitches);
            QuietHost host = new(InstalledSave.Root, files, settings: settings);
            RtlHost.InstallHost(host);
            HeadlessDisplayHost displayHost = new(userDirectory.FullName, width: windowWidth, height: windowHeight)
            {
                CaptureWhen = static () => false,
                Fullscreen = fullscreen,
                DesktopSize = (desktopWidth, desktopHeight),
                MinimumImage = minimumImage ?? (640, 480),
            };
            using MainForm form = loadSave
                ? MainForm.Create(displayHost, argument: InstalledSave.Stage(userDirectory.FullName), mute: true, audioOutput: false)
                : MainForm.Create(displayHost, mute: true, audioOutput: false);
            body(form, displayHost);
            guard.Verify();
        }
        finally
        {
            RtlHost.Files = previousFiles;
            RtlHost.Clock = previousClock;
            RtlHost.Settings = previousSettings;
            RtlHost.Dialogs = previousDialogs;
            RtlHost.WritesOwnExtensions = previousExtensions;
            RtlHost.Shell = previousShell;
            RtlHost.GlobalLoggerFactory = previousLoggerFactory;
            LegacyApplication.Application.ExeName = previousExecutable;
            LegacyApplication.MessageHandler = previousMessage;
            VideoDialog.DesktopSize = previousDesktop;
            VideoDialog.FullscreenSizes = previousSizes;
            userDirectory.Delete(recursive: true);
        }
    }

    private sealed class QuietHost(string gameRoot, LayeredFileSystem files, MemorySettingsStore settings) : IRtlHost, IDialogService, IClock
    {
        public IFileSystem Files => files;
        public IDialogService Dialogs => this;
        public IClock Clock => this;
        public ISettingsStore Settings { get; } = settings;
        public string ExecutableName { get; } = files.ExpandPath(Path.Combine(gameRoot, "AoW.exe"));
        public string GameRoot { get; } = gameRoot;
        public DateTime Now => new(year: 2020, month: 1, day: 2, hour: 3, minute: 4, second: 5, kind: DateTimeKind.Utc);
        public uint TickCount => 0;
        public double ElapsedMilliseconds => 0;

        public void WaitMilliseconds(int milliseconds) => ArgumentOutOfRangeException.ThrowIfNegative(milliseconds);
        public int Show(DialogRequest request) => request.DefaultResult;
    }
}
