using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Aow.Platform.Logging;

public sealed record FileLoggerSettings(string Directory, int RetainedFileCount, string? StartupError = null)
{
    // The synthesized hash takes the identity hash of the record's EqualityContract type, and game code takes no identity hash (issue 417).
    public override int GetHashCode()
        => throw new NotSupportedException("FileLoggerSettings does not support identity hashing on the game thread (issue 417).");

    public const string DirectoryVariable = "OPENAOW_LOG_DIRECTORY";
    public const string RetainedFileCountVariable = "OPENAOW_LOG_RETAINED_COUNT";
    public const int MaximumRetainedFileCount = 100;

    public static FileLoggerSettings FromEnvironment(string defaultDirectory, bool honorOverrides = true)
    {
        try
        {
            string? directory = honorOverrides ? Environment.GetEnvironmentVariable(DirectoryVariable) : null;
            string? retainedText = honorOverrides ? Environment.GetEnvironmentVariable(RetainedFileCountVariable) : null;
            int retained = 10;
            string? error = null;
            if (!string.IsNullOrWhiteSpace(retainedText) && (!int.TryParse(retainedText, style: NumberStyles.Integer, provider: CultureInfo.InvariantCulture, result: out retained) || retained < 0 || retained > MaximumRetainedFileCount))
            {
                retained = 10;
                error = $"{RetainedFileCountVariable} must be an integer from 0 to {MaximumRetainedFileCount}. Using {retained}.";
            }

            string selected = string.IsNullOrWhiteSpace(directory) ? defaultDirectory : directory;
            try
            {
                return new(Path.GetFullPath(selected), RetainedFileCount: retained, StartupError: error);
            }
            catch (Exception pathError)
            {
                string message = $"Log directory {selected} is invalid: {pathError.Message}";
                return new(Path.GetFullPath(defaultDirectory), RetainedFileCount: retained, StartupError: error is null ? message : $"{error} {message}");
            }
        }
        catch (Exception error)
        {
            return new(defaultDirectory, RetainedFileCount: 10, StartupError: error.Message);
        }
    }
}

public sealed class FileLoggerProvider : ILoggerProvider
{
    private readonly Lock _lock = new();
    private readonly StreamWriter _writer;
    private readonly FileStream? _logLock;
    private bool _disposed;

    private static bool FailLockForTests { get; set; }

    public FileLoggerProvider(FileLoggerSettings settings)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(settings.RetainedFileCount);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(settings.RetainedFileCount, other: FileLoggerSettings.MaximumRetainedFileCount);
        _ = Directory.CreateDirectory(settings.Directory);
        string current = Path.Combine(settings.Directory, "openaow.log");
        FileStream? logLock = null;
        try
        {
            logLock = new FileStream(Path.Combine(settings.Directory, "openaow.lock"), mode: FileMode.OpenOrCreate, access: FileAccess.ReadWrite, share: FileShare.ReadWrite);
            AcquireLock(logLock);
            CleanProcessLogs(settings);
            if (File.Exists(current))
            {
                using FileStream probe = new(current, mode: FileMode.Open, access: FileAccess.ReadWrite, share: FileShare.ReadWrite);
            }

            RollFiles(settings, current);
            _writer = Open(current);
            FilePath = current;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            logLock?.Dispose();
            logLock = null;
            string fallback = Path.Combine(settings.Directory, $"openaow.pid.{Environment.ProcessId}.{Guid.NewGuid():N}.log");
            _writer = Open(fallback);
            FilePath = fallback;
            StartupError = $"Log file {current} is unavailable: {error.Message} Using {fallback}.";
        }
        _logLock = logLock;
    }

    public string FilePath { get; }

    public string? StartupError { get; }

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _writer.Dispose();
            _logLock?.Dispose();
        }
    }

    [SuppressMessage("Interoperability", "CA1416:Validate platform compatibility", Justification = "Windows uses FileStream.Lock. Linux and macOS take the flock branch instead.")]
    private static void AcquireLock(FileStream stream)
    {
        if (FailLockForTests)
        {
            throw new DllNotFoundException("Simulated flock import failure.");
        }
        if (OperatingSystem.IsWindows())
        {
            stream.Lock(position: 0, length: 1);
            return;
        }

        // LOCK_EX | LOCK_NB. The kernel releases this advisory lock when the handle closes.
        if (Flock(stream.SafeFileHandle.DangerousGetHandle(), operation: 2 | 4) != 0)
        {
            throw new IOException($"The log lock is held: {Marshal.GetLastPInvokeError()}");
        }
    }

    [DllImport("libc", EntryPoint = "flock", SetLastError = true)]
    private static extern int Flock(nint handle, int operation);

    private static StreamWriter Open(string path) => new(new FileStream(path, mode: FileMode.Create, access: FileAccess.Write, share: FileShare.Read), encoding: new UTF8Encoding(false))
    {
        AutoFlush = true,
        NewLine = "\n"
    };

    private static void CleanProcessLogs(FileLoggerSettings settings)
    {
        foreach (string path in Directory.EnumerateFiles(settings.Directory, searchPattern: "openaow.*.log", enumerationOptions: new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive }))
        {
            string name = Path.GetFileNameWithoutExtension(path);
            bool processForm = name.StartsWith("openaow.pid.", comparisonType: StringComparison.OrdinalIgnoreCase);
            string idText = processForm ? name["openaow.pid.".Length..].Split('.')[0] : name["openaow.".Length..];
            if (!int.TryParse(idText, style: NumberStyles.Integer, provider: CultureInfo.InvariantCulture, result: out int processId)
                || (!processForm && processId <= settings.RetainedFileCount) || ProcessExists(processId))
            {
                continue;
            }
            File.Delete(path);
        }
    }

    private static bool ProcessExists(int processId)
    {
        try
        {
            using Process process = Process.GetProcessById(processId);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch
        {
            return true;
        }
    }

    private static void RollFiles(FileLoggerSettings settings, string current)
    {
        if (!File.Exists(current))
        {
            return;
        }

        if (settings.RetainedFileCount == 0)
        {
            File.Delete(current);
            return;
        }

        File.Delete(Path.Combine(settings.Directory, $"openaow.{settings.RetainedFileCount}.log"));
        for (int index = settings.RetainedFileCount - 1; index >= 1; index--)
        {
            string source = Path.Combine(settings.Directory, $"openaow.{index}.log");
            if (File.Exists(source))
            {
                File.Move(source, destFileName: Path.Combine(settings.Directory, $"openaow.{index + 1}.log"), overwrite: true);
            }
        }

        if (File.Exists(current))
        {
            File.Move(current, destFileName: Path.Combine(settings.Directory, "openaow.1.log"), overwrite: true);
        }
    }

    private sealed class FileLogger(FileLoggerProvider provider, string categoryName) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            try
            {
                lock (provider._lock)
                {
                    if (provider._disposed)
                    {
                        return;
                    }

                    provider._writer.Write(DateTimeOffset.UtcNow.ToString("O", formatProvider: CultureInfo.InvariantCulture));
                    provider._writer.Write(' ');
                    provider._writer.Write(logLevel);
                    provider._writer.Write(' ');
                    provider._writer.Write(categoryName);
                    provider._writer.Write(": ");
                    provider._writer.WriteLine(formatter(state, exception));
                    if (exception is not null)
                    {
                        provider._writer.WriteLine(exception);
                    }
                }
            }
            catch
            {
            }
        }
    }
}
