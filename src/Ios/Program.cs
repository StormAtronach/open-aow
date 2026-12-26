using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Aow.Platform;
using Aow.Platform.Import;
using Aow.Platform.Logging;
using Aow.Rtl;
using Aow.Rtl.Host;
using Microsoft.Extensions.Logging;
using static SDL.SDL3;

namespace Aow.Ios;

/// <summary>The iOS entry. UIKit owns the main thread, so SDL starts the application and
/// calls back into <see cref="RunGame"/> once it has launched, where the game runs its own
/// frame loop as on the desktop.</summary>
internal static unsafe class Program
{
    public static int Main()
    {
        NativeLibrary.SetDllImportResolver(typeof(SDL.SDL3).Assembly, resolver: ResolveSdl);
        return SDL_RunApp(0, argv: null, mainFunction: &RunGame, reserved: 0);
    }

    // The xcframework embeds SDL3.framework in the bundle's Frameworks directory.
    private static nint ResolveSdl(string name, Assembly assembly, DllImportSearchPath? path)
        => name == "SDL3" ? NativeLibrary.Load("@rpath/SDL3.framework/SDL3", assembly, searchPath: path) : 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int RunGame(int argumentCount, byte** argumentValues)
    {
        // SDL keeps the application alive after this returns, with an empty screen. The process
        // services of the game start once, so a second start needs a new process anyway.
        Environment.Exit(Run());
        return 0;
    }

    private static int Run()
    {
        string library = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library");
        string gameRoot = Path.Combine(library, "Application Support", "GameData");
        string settingsDirectory = Path.Combine(library, "Application Support", "OpenAoW");
        // The Files app shows this folder, so the player can copy saves and e-mail games in and out.
        string playerDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents");
        _ = Directory.CreateDirectory(settingsDirectory);
        _ = SDL_SetHint(SDL_HINT_ORIENTATIONS, value: "LandscapeLeft LandscapeRight");
        // The silent switch mutes the game, and the player's own music goes on. SDL's default ignores the switch.
        _ = SDL_SetHint(SDL_HINT_AUDIO_CATEGORY, value: "ambient");

        using ILoggerFactory loggerFactory = HostLogging.Create(settingsDirectory, honorEnvironmentOverrides: false);
        GlobalExceptionHandlers.Install(loggerFactory);
        RtlHost.LoggerFactory = loggerFactory;
        ILogger logger = loggerFactory.CreateLogger("OpenAoW");
        PlayerFolders.Prepare(playerDirectory, settingsDirectory, logger);
        try
        {
            if (!GameDataImporter.FindGame(gameRoot))
            {
                ImportScreen.Run(gameRoot, log: error => HostLog.HostError(logger, error: error, location: "Ios.ImportScreen"));
            }

            // One game pixel for one point: 3 on an iPhone 15 Pro, 2 on an iPad.
            int scale = Math.Max(1, (int)Math.Round(UITraitCollection.CurrentTraitCollection.DisplayScale));
            using SdlHost host = new(gameRoot, userDirectory: playerDirectory, settingsDirectory: settingsDirectory, scale: scale, fullscreen: false, loggerFactory: loggerFactory, displayModeForced: true, minimumImage: (734, 372));
            RtlHost.InstallHost(host);
            using MainForm form = MainForm.Create(host.Display, argument: "", mute: false, audioOutput: true);
            form.Run();
            return 0;
        }
        catch (Exception error)
        {
            HostLog.HostError(logger, error: error, location: "Ios.RunGame");
            _ = SDL_ShowSimpleMessageBox(SDL.SDL_MessageBoxFlags.SDL_MESSAGEBOX_ERROR, title: "OpenAoW", message: $"OpenAoW stopped.\n\n{error.Message}", window: null);
            return 1;
        }
    }
}
