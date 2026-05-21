using DatabaseExample.Examples;
using Microsoft.Extensions.Logging;
using NUnit.Framework;

namespace DatabaseExample.Tests.Examples;

[TestFixture]
[Category("Integration")]
public class LoggingTests
{
    [Test]
    public async Task SqliteExample_WithLoggerFactory_CapturesLogEntries()
    {
        var loggerFactory = new TestLoggerFactory();
        var example = new SqliteExample(loggerFactory);

        await example.RunAsync("Data Source=:memory:;Version=3;");

        Assert.That(loggerFactory.Logger.Entries, Is.Not.Empty,
            "At least one log entry should be captured");
        Assert.That(loggerFactory.Logger.Entries,
            Has.Some.Matches<(LogLevel Level, EventId EventId, string Message)>(e =>
                e.EventId.Id == 1), // ConnectionOpened
            "ConnectionOpened (EventId 1) should be logged");
    }
}
