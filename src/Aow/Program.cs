using Aow.Platform;
using Aow.Platform.Logging;
using Aow.Rtl;
using Aow.Rtl.Host;
using Microsoft.Extensions.Logging;

namespace Aow;

internal static class Program
{
    public static int Main(string[] arguments)
    {
        ProcessSafety.Initialize();
        DisplayModeRequest requestedMode = DisplayModeRequest.Read(arguments);
        if (requestedMode.Conflict)
        {
            WriteUsage(Console.Error);
            return 1;
        }

        DisplaySizeRequest requestedSize = DisplaySizeRequest.Read(arguments);
        if (requestedSize.Error is { } sizeError)
        {
            Console.Error.WriteLine(sizeError);
            WriteUsage(Console.Error);
            return 1;
        }

        using ILoggerFactory loggerFactory = HostLogging.Create(LogDirectory(arguments), honorEnvironmentOverrides: !IsToolRun(arguments));
        GlobalExceptionHandlers.Install(loggerFactory);
        RtlHost.LoggerFactory = loggerFactory;
        if (GateSwitches.CultureError("OpenAoW") is { } culture)
        {
            Console.Error.WriteLine(culture);
            return 1;
        }
        GateSwitches.Enter("Game", arguments);
        StreamWriter? fileLog = null;
        try
        {
            if (Value(arguments, name: "--file-log") is { } fileLogPath)
            {
                // own-formats.md 4.2: every open and write at the file boundary, refusals included.
                StreamWriter log = fileLog = new StreamWriter(Path.GetFullPath(fileLogPath), append: false, encoding: new System.Text.UTF8Encoding(false));
                Game.Saves.FileBoundary.Log = record =>
                {
                    log.Write($"{record.ToJson()}\n");
                    log.Flush();
                };
            }
            if (arguments.Contains("--verify"))
            {
                return Verification.Run(RequireGameRoot(arguments), sourceRoot: Value(arguments, name: "--source-root"));
            }

            if (arguments.Contains("--verify-frame-inputs"))
            {
                return FrameFixtureChecks.Run(RequireGameRoot(arguments));
            }

            if (arguments.Contains("--verify-pacing"))
            {
                return PacingVerification.Run(Value(arguments, name: "--out") ?? throw new ArgumentException("--verify-pacing requires --out PATH"));
            }

            if (arguments.Contains("--verify-sdl"))
            {
                return SdlVerification.Run();
            }

            if (arguments.Contains("--smoke-test"))
            {
                return FrameFixture.Run(RequireFixtures(arguments), name: "title-60", gameRoot: RequireGameRoot(arguments),
                    // In-tree output is three directories deep: artifacts/bin or artifacts/publish, then the project, then the configuration.
                    output: Value(arguments, name: "--out") ?? Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "obj", "smoke", Guid.NewGuid().ToString("N")),
                    frameLimit: int.Parse(Value(arguments, name: "--frames") ?? "3"));
            }

            if (Value(arguments, name: "--fixture") is { } fixture)
            {
                return FrameFixture.Run(RequireFixtures(arguments), name: fixture, gameRoot: RequireGameRoot(arguments),
                    output: Value(arguments, name: "--out") ?? throw new ArgumentException("--fixture requires --out PATH"));
            }

            if (arguments.Contains("--help"))
            {
                WriteUsage(Console.Out);
                return 0;
            }
            string? single = Value(arguments, name: "--single-directory");
            if (single is not null && Value(arguments, name: "--user-data") is not null)
            {
                throw new ArgumentException("Choose one user data option.");
            }

            string root = single ?? RequireGameRoot(arguments);

            int scale = requestedSize.Scale(Value(arguments, name: "--scale"));
            int frames = int.Parse(Value(arguments, name: "--frames") ?? "0");
            if (frames < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(frames));
            }

            // A mode from the command line, the device's included, applies to this run only.
            bool? fullscreen = requestedSize.Fullscreen(requestedMode.Fullscreen);
            using SdlHost host = new(root, userDirectory: single ?? Value(arguments, name: "--user-data"), scale, fullscreen: fullscreen, hidden: arguments.Contains("--hidden"), vsync: arguments.Contains("--no-vsync") ? false : null, loggerFactory: loggerFactory, displayModeForced: fullscreen is not null, reportInputExceptions: true, minimumImage: (requestedSize.MinimumWidth, requestedSize.MinimumHeight));
            // iOS prototype: --capture DIR writes every --capture-every Nth frame there, and --script
            // delivers input at given frames.
            if (Value(arguments, name: "--capture") is { } captureDirectory)
            {
                host.Display.CaptureDirectory = Path.GetFullPath(captureDirectory);
                host.Display.CaptureEvery = int.Parse(Value(arguments, name: "--capture-every") ?? "30", provider: System.Globalization.CultureInfo.InvariantCulture);
            }
            if (Value(arguments, name: "--script") is { } script)
            {
                host.Display.Script = ScriptedInput.Parse(File.Exists(script) ? File.ReadAllText(script) : script);
            }
            RtlHost.InstallHost(host);
            using MainForm form = MainForm.Create(host.Display, argument: arguments.FirstOrDefault(MainForm.IsSaveName) ?? "", mute: arguments.Contains("--mute"), audioOutput: true, playIntro: true);
            form.Run(frames);
            Console.WriteLine($"Title scene: presented {form.Display.PresentedFrames} frames, mute={arguments.Contains("--mute")}");
            return 0;
        }
        catch (Exception error)
        {
            HostLog.HostError(loggerFactory.CreateLogger("OpenAoW"), error: error, location: "Program.Main");
            return 1;
        }
        finally
        {
            Game.Saves.FileBoundary.Log = null;
            fileLog?.Dispose();
        }
    }

    private static string RequireGameRoot(string[] arguments)
        => ConfiguredPaths.RequireGameRoot(Value(arguments, name: "--game-root"));

    private static string RequireFixtures(string[] arguments)
        => ConfiguredPaths.RequireFrameFixtures(Value(arguments, name: "--fixtures"));

    private static string? Value(string[] arguments, string name)
    {
        int index = Array.IndexOf(arguments, value: name);
        return index < 0 ? null : index + 1 < arguments.Length ? arguments[index + 1] : throw new ArgumentException($"Missing value for {name}");
    }

    private static bool IsToolRun(string[] arguments) => arguments.Contains("--fixture") || arguments.Contains("--smoke-test") || arguments.Any(argument => argument.StartsWith("--verify", comparisonType: StringComparison.Ordinal));

    private static string LogDirectory(string[] arguments)
    {
        try
        {
            string? output = OptionalValue(arguments, name: "--out");
            if (arguments.Contains("--fixture") || arguments.Contains("--smoke-test") || IsToolRun(arguments))
            {
                return output is null ? Path.Combine(AppContext.BaseDirectory, "logs") : Path.GetFullPath(output);
            }

            string? directory = OptionalValue(arguments, name: "--single-directory") ?? OptionalValue(arguments, name: "--user-data");
            return directory is null ? SdlHost.DefaultUserDirectory() : Path.GetFullPath(directory);
        }
        catch
        {
            return SdlHost.DefaultUserDirectory();
        }
    }

    private static string? OptionalValue(string[] arguments, string name)
    {
        int index = Array.IndexOf(arguments, value: name);
        return index >= 0 && index + 1 < arguments.Length ? arguments[index + 1] : null;
    }

    private static void WriteUsage(TextWriter writer)
    {
        writer.WriteLine("OpenAoW [--game-root PATH] [--user-data PATH | --single-directory PATH] [--scale N] [--fullscreen] [--windowed] [--min-size WIDTHxHEIGHT] [--target-device NAME] [--no-vsync] [--mute] [--smoke-test --fixtures PATH] [--frames N] [--file-log PATH]");
        writer.WriteLine("Passing --fullscreen and --windowed together is refused.");
        writer.WriteLine("--min-size is the smallest game image of the window in game pixels, 640x480 by default, from 320x200 to 16384x16384. The window starts at that size.");
        writer.WriteLine("--target-device sets the defaults of --min-size, --scale and --windowed for a device. The switches themselves win over it. Devices:");
        foreach (TargetDevice device in TargetDevice.All)
        {
            writer.WriteLine($"  {device.Name}: --min-size {device.MinimumWidth}x{device.MinimumHeight} --scale {device.Scale} {(device.Fullscreen ? "--fullscreen" : "--windowed")}");
        }

        writer.WriteLine("OpenAoW --verify [--game-root PATH] [--source-root RECOVERED_DELPHI_DIRECTORY]");
        writer.WriteLine("OpenAoW --verify-sdl");
        writer.WriteLine("OpenAoW --fixture NAME --fixtures PATH --out PATH [--game-root PATH]");
        writer.WriteLine("OpenAoW --verify-frame-inputs [--game-root PATH]");
        writer.WriteLine($"Set {ConfiguredPaths.GameRootVariable} when omitting --game-root, and {ConfiguredPaths.FrameFixturesVariable} when omitting --fixtures.");
    }
}
