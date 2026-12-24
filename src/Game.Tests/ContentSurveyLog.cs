using Microsoft.Extensions.Logging;

namespace Aow.Game.Tests;

// The default runner hides output from a passed test. Census lines are written next to the assembly.
internal static class ContentSurveyLog
{
    private static readonly Lock s_gate = new();
    private static bool s_open;

    internal static void Line(string line)
    {
        lock (s_gate)
        {
            string path = Path.Combine(AppContext.BaseDirectory, "content-survey.txt");
            if (!s_open)
            {
                File.WriteAllText(path, contents: line + "\n");
                s_open = true;
                return;
            }

            File.AppendAllText(path, contents: line + "\n");
        }
    }
}

// Keeps a content-miss warning from a published map. The product log line stays once.
internal sealed class ContentSurveyWarnings(string mapName) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new Logger(mapName);

    public void Dispose()
    {
    }

    private sealed class Logger(string mapName) : ILogger
    {
        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull
            => Empty.Instance;

        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel != LogLevel.Warning)
            {
                return;
            }

            string text = formatter(state, exception);
            if (!IsContentMiss(text))
            {
                return;
            }

            ContentSurveyLog.Line(mapName + " " + text);
        }

        private static bool IsContentMiss(string text)
            => text.Contains(value: "has no glyph", comparisonType: StringComparison.Ordinal)
                || text.Contains(value: "has no text", comparisonType: StringComparison.Ordinal)
                || text.Contains(value: "has no sound effect", comparisonType: StringComparison.Ordinal)
                || text.Contains(value: "has no music", comparisonType: StringComparison.Ordinal)
                || text.Contains(value: "has no song", comparisonType: StringComparison.Ordinal)
                || text.Contains(value: "has no sound file", comparisonType: StringComparison.Ordinal);

        private sealed class Empty : IDisposable
        {
            public static Empty Instance { get; } = new();

            public void Dispose()
            {
            }
        }
    }
}
