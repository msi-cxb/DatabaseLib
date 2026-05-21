using Microsoft.Extensions.Logging;

namespace DatabaseExample.Tests;

/// <summary>Minimal ILoggerFactory that captures log entries for assertions.</summary>
internal sealed class TestLoggerFactory : ILoggerFactory
{
    public readonly TestLogger Logger = new();
    public ILogger CreateLogger(string categoryName) => Logger;
    public void AddProvider(ILoggerProvider provider) { }
    public void Dispose() { }
}

internal sealed class TestLogger : ILogger
{
    private readonly List<(LogLevel Level, EventId EventId, string Message)> _entries = new();

    public IReadOnlyList<(LogLevel Level, EventId EventId, string Message)> Entries
    {
        get { lock (_entries) return _entries.ToList(); }
    }

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
        Exception? exception, Func<TState, Exception?, string> formatter)
    {
        lock (_entries) _entries.Add((logLevel, eventId, formatter(state, exception)));
    }

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
}
