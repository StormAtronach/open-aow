using Aow.Rtl;
using Aow.Rtl.Host;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aow.Platform;

public sealed class SdlHost : IRtlHost, IDisposable
{
    public SdlHost(string gameRoot, string? userDirectory = null, int scale = 1, bool? fullscreen = null, bool hidden = false, IDialogService? dialogs = null, bool? vsync = null, ILoggerFactory? loggerFactory = null, bool displayModeForced = false, bool reportInputExceptions = false, (int Width, int Height)? minimumImage = null, string? settingsDirectory = null)
    {
        LoggerFactory = loggerFactory ?? NullLoggerFactory.Instance;
        GameRoot = Path.GetFullPath(gameRoot);
        LayeredFileSystem files = new(GameRoot, userDirectory: userDirectory ?? DefaultUserDirectory());
        Files = files;
        Settings = new JsonSettingsStore(settingsDirectory ?? files.UserDirectory);
        // Full screen is set while the window is hidden. MainForm shows the window, then presents the first frame.
        (int minimumWidth, int minimumHeight) = minimumImage ?? (640, 480);
        Display = new SdlDisplayHost("OpenAoW", width: minimumWidth, height: minimumHeight, scale: scale, hidden: true)
        {
            DisplayModeForced = displayModeForced,
            ReportInputExceptions = reportInputExceptions,
            CanRevealWhenAsked = !hidden,
        };
        try
        {
            Display.Fullscreen = fullscreen ?? (Settings.Read(@"\Software\Triumph Studios\Age of Wonders\Video\Display Mode") is not int mode || mode != 0);
            // The port's own setting, absent from the original: on unless it reads 0.
            Display.VSync = vsync ?? (Settings.Read(@"\Software\Triumph Studios\Age of Wonders\Video\VSync") is not int interval || interval != 0);
        }
        catch
        {
            Display.Dispose();
            throw;
        }
        Dialogs = dialogs ?? new DisplayDialogs(Display);
    }

    public static string DefaultUserDirectory()
    {
        if (OperatingSystem.IsWindows())
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenAoW");
        }

        if (OperatingSystem.IsMacOS())
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "OpenAoW");
        }

        string? xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        return Path.Combine(string.IsNullOrEmpty(xdg) || !Path.IsPathRooted(xdg) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share") : xdg, "openaow");
    }

    public IFileSystem Files { get; }
    public ISettingsStore Settings { get; }
    public IClock Clock { get; } = new SdlClock();
    public ILoggerFactory LoggerFactory { get; }
    public IDialogService Dialogs { get; }
    public IShellService Shell { get; } = new SdlShell();
    public IClipboardService Clipboard { get; } = new SdlClipboard();
    public SdlDisplayHost Display { get; }
    public string GameRoot { get; }
    public string ExecutableName => ((LayeredFileSystem)Files).ExpandPath(Path.Combine(GameRoot, "AoW.exe"));

    public void Dispose() => Display.Dispose();

    /// <summary>The default browser through SDL_OpenURL. The original ignored the result of ShellExecute.</summary>
    private sealed class SdlShell : IShellService
    {
        public void OpenUrl(string url)
        {
            if (!SDL.SDL3.SDL_OpenURL(url))
            {
                HostLog.Error(RtlHost.LoggerFactory.CreateLogger("OpenAoW.Shell"), text: $"Open URL failed: {url}: {SDL.SDL3.SDL_GetError()}");
            }
        }
    }

    /// <summary>Game message boxes on the window. Each text also goes to the run's log.</summary>
    private sealed class DisplayDialogs : IDialogService
    {
        // The game's catch blocks drop the exception and show only a message (as the original
        // did), so the host keeps the last one thrown on each thread for the log.
        [ThreadStatic] private static Exception? t_last;
        private readonly SdlDisplayHost _display;

        public DisplayDialogs(SdlDisplayHost display)
        {
            _display = display;
            AppDomain.CurrentDomain.FirstChanceException += (_, e) => t_last = e.Exception;
        }

        public int Show(DialogRequest request)
        {
            HostLog.Information(RtlHost.LoggerFor("OpenAoW.Dialogs"), text: $"Message: {request.Text}");
            if (request.Text.StartsWith("Exception", comparisonType: StringComparison.Ordinal) && t_last is { } error)
            {
                HostLog.HostError(RtlHost.LoggerFor("OpenAoW.Dialogs"), error: error, location: "Dialog");
            }

            return _display.ShowMessageBox(request);
        }
    }
}
