using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Aow.Platform;
using Aow.Platform.Logging;
using Aow.Rtl;
using Aow.Rtl.Host;
using Microsoft.Extensions.Logging;
using static SDL.SDL3;

namespace Aow.Ios;

/// <summary>iOS prototype entry. UIKit owns the main thread, so SDL starts the application and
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
        string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        string library = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library");
        string gameRoot = Path.Combine(documents, "GameData");
        string userDirectory = Path.Combine(library, "Application Support", "OpenAoW");
        _ = Directory.CreateDirectory(userDirectory);
        _ = SDL_SetHint(SDL_HINT_ORIENTATIONS, value: "LandscapeLeft LandscapeRight");

        using ILoggerFactory loggerFactory = HostLogging.Create(userDirectory, honorEnvironmentOverrides: false);
        GlobalExceptionHandlers.Install(loggerFactory);
        RtlHost.LoggerFactory = loggerFactory;
        ILogger logger = loggerFactory.CreateLogger("OpenAoW");
        try
        {
            if (!File.Exists(Path.Combine(gameRoot, "Release", "Release.hss")))
            {
                HostLog.HostError(logger, error: new FileNotFoundException($"No game data in {gameRoot}"), location: "Ios.RunGame");
                _ = SDL_ShowSimpleMessageBox(SDL.SDL_MessageBoxFlags.SDL_MESSAGEBOX_ERROR, title: "OpenAoW", message: $"Copy the Age of Wonders game files to the app's Documents/GameData folder.", window: null);
                return 1;
            }

            // Scale 3 is one game pixel per point on a 3x iPhone.
            using SdlHost host = new(gameRoot, userDirectory: userDirectory, scale: 3, fullscreen: false, loggerFactory: loggerFactory, displayModeForced: true, minimumImage: (734, 372));
            RtlHost.InstallHost(host);
            using MainForm form = MainForm.Create(host.Display, argument: "", mute: true, audioOutput: true);
            form.Run();
            return 0;
        }
        catch (Exception error)
        {
            HostLog.HostError(logger, error: error, location: "Ios.RunGame");
            return 1;
        }
    }
}
