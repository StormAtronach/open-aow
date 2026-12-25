using Aow.Platform;
using Aow.Platform.Logging;
using Aow.Rtl;
using Aow.Rtl.Host;
using Microsoft.Extensions.Logging;
using SDL;
using static SDL.SDL3;

namespace Aow.Mobile;

/// <summary>
/// Starts the game as <c>src/Aow/Program.cs</c> does, with folders in place of a command line.
/// It names no Android type, so it compiles on a desktop too.
/// </summary>
internal static class GameStart
{
    public static void Run(string root, int scale)
    {
        string game = GameFolders.Game(root);
        string user = Path.Combine(root, "user");
        try
        {
            _ = Directory.CreateDirectory(game);
            _ = Directory.CreateDirectory(user);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ShowError($"The game folders cannot be created in {root}.\n\n{error.Message}");
            return;
        }

        using ILoggerFactory loggerFactory = HostLogging.Create(user);
        GlobalExceptionHandlers.Install(loggerFactory);
        RtlHost.LoggerFactory = loggerFactory;
        try
        {
            if (GateSwitches.CultureError("OpenAoW") is { } culture)
            {
                ShowError(culture);
                return;
            }

            GateSwitches.Enter("Game", arguments: []);
            if (ConfiguredPaths.MissingShippedContent(game) is { } missing)
            {
                HostLog.Error(loggerFactory.CreateLogger("OpenAoW"), text: missing);
                ShowError($"The Age of Wonders game files are not here yet.\n\nCopy the contents of your installed game folder into:\n{game}\n\nThen start OpenAoW again.");
                return;
            }

            _ = SDL_SetHint("SDL_ORIENTATIONS", "LandscapeLeft LandscapeRight");
            // Without this, Back ends the activity in the middle of a game.
            _ = SDL_SetHint("SDL_ANDROID_TRAP_BACK_BUTTON", "1");
            using SdlHost host = new(game, userDirectory: user, scale: scale, fullscreen: false, loggerFactory: loggerFactory, displayModeForced: true, reportInputExceptions: true, minimumImage: (640, 320));
            RtlHost.InstallHost(host);
            using MainForm form = MainForm.Create(host.Display, mute: false, audioOutput: true, playIntro: true);
            form.Run();
        }
        catch (Exception error)
        {
            HostLog.HostError(loggerFactory.CreateLogger("OpenAoW"), error: error, location: "GameStart.Run");
            ShowError($"OpenAoW stopped.\n\n{error.Message}\n\nThe log is in:\n{user}");
        }
    }

    private static unsafe void ShowError(string text)
        => _ = SDL_ShowSimpleMessageBox(SDL_MessageBoxFlags.SDL_MESSAGEBOX_ERROR, title: "OpenAoW", message: text, window: null);
}
