using Microsoft.Extensions.Logging;

namespace Aow.Game.Tests;

/// <summary>
/// Captures formatted log messages from <see cref="RtlHost.Logger"/> during a test.
/// </summary>
internal sealed class WarningLogger : ILogger
{
    public List<string> Texts { get; } = [];

    public List<Exception?> Errors { get; } = [];

    public IDisposable Isolate() => RtlHost.IsolateLoggerFactory(new Factory(this));

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        Texts.Add(formatter(state, exception));
        Errors.Add(exception);
    }

    private sealed class Factory(WarningLogger logger) : ILoggerFactory
    {
        public ILogger CreateLogger(string categoryName) => logger;

        public void AddProvider(ILoggerProvider provider) { }

        public void Dispose() { }
    }
}
