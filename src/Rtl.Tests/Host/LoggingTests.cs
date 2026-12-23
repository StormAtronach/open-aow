using System.Collections.Concurrent;
using System.Reflection;
using Aow.Platform.Logging;
using Microsoft.Extensions.Logging;

namespace Aow.Rtl.Tests;

public sealed class LoggingTests
{
    [Fact]
    public void TestLogDirectoryRollsIndependentlyOfPlaytestLogs()
    {
        string root = TemporaryDirectory();
        string playtest = Path.Combine(root, "playtest");
        string tests = Path.Combine(root, "tests");
        try
        {
            for (int run = 0; run < 13; run++)
            {
                using FileLoggerProvider provider = new(new(tests, RetainedFileCount: 10));
                HostLog.Information(provider.CreateLogger("Test"), text: $"run {run}");
            }

            string[] files = Directory.GetFiles(tests, searchPattern: "openaow*.log");
            Assert.Equal(11, files.Length);
            Assert.Contains("run 12", File.ReadAllText(Path.Combine(tests, "openaow.log")));
            Assert.Contains("run 11", File.ReadAllText(Path.Combine(tests, "openaow.1.log")));
            Assert.Contains("run 2", File.ReadAllText(Path.Combine(tests, "openaow.10.log")));
            Assert.False(File.Exists(Path.Combine(tests, "openaow.11.log")));
            Assert.False(Directory.Exists(playtest));
            Assert.NotEqual(Path.GetFullPath(playtest), Path.GetFullPath(tests));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void EnvironmentVariablesOverrideLogDirectoryAndRetainedCount()
    {
        string root = TemporaryDirectory();
        string playtest = Path.Combine(root, "playtest");
        string tests = Path.Combine(root, "tests");
        string? previousDirectory = Environment.GetEnvironmentVariable(FileLoggerSettings.DirectoryVariable);
        string? previousCount = Environment.GetEnvironmentVariable(FileLoggerSettings.RetainedFileCountVariable);
        try
        {
            Environment.SetEnvironmentVariable(FileLoggerSettings.DirectoryVariable, value: tests);
            Environment.SetEnvironmentVariable(FileLoggerSettings.RetainedFileCountVariable, value: "3");
            FileLoggerSettings settings = FileLoggerSettings.FromEnvironment(playtest);
            Assert.Equal(Path.GetFullPath(tests), settings.Directory);
            Assert.Equal(3, settings.RetainedFileCount);
            _ = Directory.CreateDirectory(tests);
            for (int run = 0; run < 5; run++)
            {
                using FileLoggerProvider provider = new(settings);
                HostLog.Information(provider.CreateLogger("Test"), text: $"run {run}");
            }

            Assert.Equal(4, Directory.GetFiles(tests, searchPattern: "openaow*.log").Length);
            Assert.False(Directory.Exists(playtest));
        }
        finally
        {
            Environment.SetEnvironmentVariable(FileLoggerSettings.DirectoryVariable, value: previousDirectory);
            Environment.SetEnvironmentVariable(FileLoggerSettings.RetainedFileCountVariable, value: previousCount);
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public async Task IsolatedFactoriesFlowWithTheTestAndRestoreTheirPredecessor()
    {
        using CollectingLoggerFactory first = new();
        using CollectingLoggerFactory second = new();
        ILoggerFactory previous = RtlHost.LoggerFactory;
        using (RtlHost.IsolateLoggerFactory(first))
        {
            HostLog.Information(RtlHost.Logger, text: "first");
            await Task.Run(() => HostLog.Information(RtlHost.Logger, text: "first-async"));
            using (RtlHost.IsolateLoggerFactory(second))
            {
                HostLog.Warning(RtlHost.Logger, text: "second");
            }

            HostLog.Information(RtlHost.Logger, text: "first-after");
        }

        Assert.Same(previous, RtlHost.LoggerFactory);
        Assert.Equal(["first", "first-async", "first-after"], first.Messages);
        Assert.Equal(["second"], second.Messages);
    }

    [Fact]
    public void ToolRunIgnoresSetEnvironmentOverride()
    {
        string root = TemporaryDirectory();
        string playtest = Path.Combine(root, "playtest");
        string tests = Path.Combine(root, "tests");
        string? previousDirectory = Environment.GetEnvironmentVariable(FileLoggerSettings.DirectoryVariable);
        string? previousCount = Environment.GetEnvironmentVariable(FileLoggerSettings.RetainedFileCountVariable);
        try
        {
            Environment.SetEnvironmentVariable(FileLoggerSettings.DirectoryVariable, value: playtest);
            Environment.SetEnvironmentVariable(FileLoggerSettings.RetainedFileCountVariable, value: "1");
            using ILoggerFactory factory = HostLogging.Create(tests, honorEnvironmentOverrides: false);
            HostLog.Information(factory.CreateLogger("Test"), text: "tool");
            Assert.False(Directory.Exists(playtest));
            Assert.True(File.Exists(Path.Combine(tests, "openaow.log")));
        }
        finally
        {
            Environment.SetEnvironmentVariable(FileLoggerSettings.DirectoryVariable, value: previousDirectory);
            Environment.SetEnvironmentVariable(FileLoggerSettings.RetainedFileCountVariable, value: previousCount);
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void InvalidRetainedCountKeepsTheDefaultAndLogsAnError()
    {
        string root = TemporaryDirectory();
        string? previousCount = Environment.GetEnvironmentVariable(FileLoggerSettings.RetainedFileCountVariable);
        try
        {
            Environment.SetEnvironmentVariable(FileLoggerSettings.RetainedFileCountVariable, value: "101");
            using ILoggerFactory factory = HostLogging.Create(root);
            HostLog.Information(factory.CreateLogger("Test"), text: "default");
            factory.Dispose();
            string text = File.ReadAllText(Path.Combine(root, "openaow.log"));
            Assert.Contains("OPENAOW_LOG_RETAINED_COUNT must be an integer from 0 to 100", text);
            Assert.Contains("default", text);
        }
        finally
        {
            Environment.SetEnvironmentVariable(FileLoggerSettings.RetainedFileCountVariable, value: previousCount);
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void LockedCurrentLogUsesProcessFileOnWindowsKeepsTheNameOnNonWindowsAndDisposalDropsLateEntries()
    {
        string root = TemporaryDirectory();
        try
        {
            string current = Path.Combine(root, "openaow.log");
            _ = Directory.CreateDirectory(root);
            using FileStream held = new(current, mode: FileMode.Create, access: FileAccess.Write, share: FileShare.Read);
            FileLoggerProvider provider = new(new(root, RetainedFileCount: 10));
            if (OperatingSystem.IsWindows())
            {
                // A held log is locked on Windows, so the provider takes the process file
                // and the held file stays in place.
                Assert.NotEqual(current, provider.FilePath);
                Assert.StartsWith("openaow.pid.", Path.GetFileName(provider.FilePath));
                Assert.False(File.Exists(Path.Combine(root, "openaow.1.log")));
            }
            else
            {
                // Non-Windows locks are advisory on Linux and macOS, so the held log
                // opens, rolls to the first retained name, and the provider keeps the
                // current name. A second provider over a held log then truncates the
                // first log instead of taking the process file.
                Assert.Equal(current, provider.FilePath);
                Assert.True(File.Exists(Path.Combine(root, "openaow.1.log")));
            }
            ILogger logger = provider.CreateLogger("Test");
            HostLog.Information(logger, text: "process");
            provider.Dispose();
            Assert.Null(Record.Exception(() => logger.Log(LogLevel.Information, eventId: 0, state: "late", exception: null, formatter: (value, _) => value)));
            Assert.Contains("process", File.ReadAllText(provider.FilePath));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void ASecondProviderDoesNotRollTheLiveLogOnAnyPlatform()
    {
        string root = TemporaryDirectory();
        try
        {
            FileLoggerProvider first = new(new(root, RetainedFileCount: 10));
            try
            {
                ILogger firstLogger = first.CreateLogger("First");
                HostLog.Information(firstLogger, text: "first-before");
                Assert.True(File.Exists(Path.Combine(root, "openaow.lock")));
                using FileLoggerProvider second = new(new(root, RetainedFileCount: 10));
                Assert.StartsWith("openaow.pid.", Path.GetFileName(second.FilePath));
                Assert.False(File.Exists(Path.Combine(root, "openaow.1.log")));
                HostLog.Information(second.CreateLogger("Second"), text: "second-entry");
                HostLog.Information(firstLogger, text: "first-after");
                Assert.Contains("first-before", ReadLive(first.FilePath));
                Assert.Contains("first-after", ReadLive(first.FilePath));
                Assert.DoesNotContain("second-entry", ReadLive(first.FilePath));
                Assert.Contains("second-entry", ReadLive(second.FilePath));
            }
            finally
            {
                first.Dispose();
            }
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void AThirdProviderKeepsTheSecondProvidersLiveLog()
    {
        string root = TemporaryDirectory();
        FileLoggerProvider? second = null;
        try
        {
            string stale = Path.Combine(root, $"openaow.{int.MaxValue}.log");
            _ = Directory.CreateDirectory(root);
            File.WriteAllText(stale, contents: "stale");
            FileLoggerProvider first = new(new(root, RetainedFileCount: 10));
            second = new(new(root, RetainedFileCount: 10));
            ILogger secondLogger = second.CreateLogger("Second");
            HostLog.Information(secondLogger, text: "second-before-third");
            first.Dispose();
            using FileLoggerProvider third = new(new(root, RetainedFileCount: 10));
            Assert.Equal(Path.Combine(root, "openaow.log"), third.FilePath);
            HostLog.Information(secondLogger, text: "second-after-third");
            HostLog.Information(third.CreateLogger("Third"), text: "third");

            Assert.Contains("second-before-third", ReadLive(second.FilePath));
            Assert.Contains("second-after-third", ReadLive(second.FilePath));
            Assert.Contains("third", ReadLive(third.FilePath));
            Assert.DoesNotContain("second-after-third", ReadLive(third.FilePath));
            Assert.False(File.Exists(stale));
            second.Dispose();
            second = null;
        }
        finally
        {
            second?.Dispose();
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void ALockImportFailureClosesTheLockAndUsesAUniqueFallback()
    {
        string root = TemporaryDirectory();
        PropertyInfo? failure = typeof(FileLoggerProvider).GetProperty("FailLockForTests", bindingAttr: BindingFlags.Static | BindingFlags.NonPublic);
        try
        {
            failure?.SetValue(null, value: true);
            using FileLoggerProvider provider = new(new(root, RetainedFileCount: 10));
            Assert.StartsWith("openaow.pid.", Path.GetFileName(provider.FilePath));
            Assert.False(File.Exists(Path.Combine(root, "openaow.log")));
        }
        finally
        {
            failure?.SetValue(null, value: false);
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void InvalidDirectoryFallsBackToConsoleOnly()
    {
        string root = TemporaryDirectory();
        try
        {
            using ILoggerFactory factory = HostLogging.Create(Path.Combine(root, "invalid\0directory"));
            HostLog.Error(factory.CreateLogger("Test"), text: "console");
            Assert.False(Directory.Exists(root));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void LoggerForCachesOneLoggerPerFactoryAndCategory()
    {
        using CollectingLoggerFactory factory = new();
        using (RtlHost.IsolateLoggerFactory(factory))
        {
            Assert.Same(RtlHost.Logger, RtlHost.Logger);
            Assert.Same(RtlHost.LoggerFor("OpenAoW.Engine"), RtlHost.LoggerFor("OpenAoW.Engine"));
            Assert.NotSame(RtlHost.Logger, RtlHost.LoggerFor("OpenAoW.Engine"));
        }
    }

    private static string TemporaryDirectory() => Path.Combine(AppContext.BaseDirectory, "log-tests", Guid.NewGuid().ToString("N"));

    private static string ReadLive(string path)
    {
        using FileStream stream = new(path, mode: FileMode.Open, access: FileAccess.Read, share: FileShare.ReadWrite);
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }

    private sealed class CollectingLoggerFactory : ILoggerFactory
    {
        private readonly ConcurrentQueue<string> _messages = new();

        public string[] Messages => [.. _messages];

        public ILogger CreateLogger(string categoryName) => new Collector(_messages);

        public void AddProvider(ILoggerProvider provider) { }

        public void Dispose() { }

        private sealed class Collector(ConcurrentQueue<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => messages.Enqueue(formatter(state, exception));
        }
    }
}
