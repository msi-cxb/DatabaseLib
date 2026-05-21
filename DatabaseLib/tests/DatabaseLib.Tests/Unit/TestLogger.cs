using Microsoft.Extensions.Logging;

namespace DatabaseLib.Tests.Unit;

/// <summary>
/// In-process test logger that captures all log entries for assertion in unit tests.
/// Thread-safe. Optionally filters by minimum log level.
/// </summary>
internal sealed class TestLogger : ILogger
{
    private readonly List<LogEntry> _entries = new();
    private readonly LogLevel _minimumLevel;

    public TestLogger(LogLevel minimumLevel = LogLevel.Trace)
    {
        _minimumLevel = minimumLevel;
    }

    public IReadOnlyList<LogEntry> Entries
    {
        get { lock (_entries) return _entries.ToList(); }
    }

    public bool IsEnabled(LogLevel logLevel) => logLevel >= _minimumLevel;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel)) return;
        lock (_entries)
        {
            _entries.Add(new LogEntry(logLevel, eventId, formatter(state, exception), exception));
        }
    }

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

    private sealed class NullScope : IDisposable
    {
        public static readonly NullScope Instance = new();
        public void Dispose() { }
    }
}

/// <summary>
/// Provides a <see cref="TestLogger"/> via <see cref="ILoggerFactory"/> for injection into factories.
/// </summary>
internal sealed class TestLoggerFactory : ILoggerFactory
{
    public readonly TestLogger Logger;

    public TestLoggerFactory(LogLevel minimumLevel = LogLevel.Trace)
    {
        Logger = new TestLogger(minimumLevel);
    }

    public ILogger CreateLogger(string categoryName) => Logger;
    public void AddProvider(ILoggerProvider provider) { }
    public void Dispose() { }
}

/// <summary>A captured log entry.</summary>
internal sealed record LogEntry(LogLevel Level, EventId EventId, string Message, Exception? Exception);
