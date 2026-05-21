using System.Data;
using Microsoft.Extensions.Logging;
using NUnit.Framework;

namespace DatabaseLib.Tests.Unit;

// ── Helpers ──────────────────────────────────────────────────────────────────

file static class LoggingTestHelpers
{
    public static async Task<(IDatabaseService Svc, TestLogger Log)> CreateSqliteAsync()
    {
        var loggerFactory = new TestLoggerFactory();
        var svc = new SqliteFactory(loggerFactory).CreateDatabaseService();
        await svc.ConnectAsync("Data Source=:memory:;Version=3;");
        await svc.ExecuteNonQueryAsync(
            "CREATE TABLE items (id INTEGER PRIMARY KEY, val TEXT)");
        await svc.ExecuteNonQueryAsync("INSERT INTO items VALUES (1,'a'),(2,'b')");
        return (svc, loggerFactory.Logger);
    }
}

// ── US1: Query / Table Logging ────────────────────────────────────────────────

[TestFixture]
public class QueryLoggingTests
{
    [Test]
    public async Task ExecuteQueryAsync_Success_EmitsQueryExecuted()
    {
        var (svc, log) = await LoggingTestHelpers.CreateSqliteAsync();
        await using (svc)
        {
            await svc.ExecuteQueryAsync("SELECT * FROM items");

            Assert.That(log.Entries, Has.Some.Matches<LogEntry>(e =>
                e.EventId.Id == 100 && e.Level == LogLevel.Debug));
        }
    }

    [Test]
    public async Task ExecuteQueryAsync_BadSql_EmitsQueryFailed()
    {
        var (svc, log) = await LoggingTestHelpers.CreateSqliteAsync();
        await using (svc)
        {
            Assert.ThrowsAsync<DatabaseQueryException>(() =>
                svc.ExecuteQueryAsync("SELECT * FROM nonexistent_table_xyz"));

            Assert.That(log.Entries, Has.Some.Matches<LogEntry>(e =>
                e.EventId.Id == 101 && e.Level == LogLevel.Error && e.Exception != null));
        }
    }

    [Test]
    public async Task ExecuteNonQueryAsync_Success_EmitsNonQueryExecuted()
    {
        var (svc, log) = await LoggingTestHelpers.CreateSqliteAsync();
        await using (svc)
        {
            await svc.ExecuteNonQueryAsync("INSERT INTO items VALUES (3,'c')");

            Assert.That(log.Entries, Has.Some.Matches<LogEntry>(e =>
                e.EventId.Id == 110 && e.Level == LogLevel.Debug));
        }
    }

    [Test]
    public async Task ExecuteScalarAsync_Success_EmitsScalarExecuted()
    {
        var (svc, log) = await LoggingTestHelpers.CreateSqliteAsync();
        await using (svc)
        {
            await svc.ExecuteScalarAsync("SELECT COUNT(*) FROM items");

            Assert.That(log.Entries, Has.Some.Matches<LogEntry>(e =>
                e.EventId.Id == 120 && e.Level == LogLevel.Debug));
        }
    }

    [Test]
    public async Task ReadTableAsync_Success_EmitsTableRead()
    {
        var (svc, log) = await LoggingTestHelpers.CreateSqliteAsync();
        await using (svc)
        {
            await svc.ReadTableAsync("items");

            Assert.That(log.Entries, Has.Some.Matches<LogEntry>(e =>
                e.EventId.Id == 200 && e.Level == LogLevel.Debug));
        }
    }

    [Test]
    public async Task WriteTableAsync_Success_EmitsTableWritten()
    {
        var (svc, log) = await LoggingTestHelpers.CreateSqliteAsync();
        await using (svc)
        {
            DataTable dt = await svc.ReadTableAsync("items");
            DataRow r = dt.NewRow(); r["id"] = 99; r["val"] = "z"; dt.Rows.Add(r);
            await svc.WriteTableAsync(dt);

            Assert.That(log.Entries, Has.Some.Matches<LogEntry>(e =>
                e.EventId.Id == 210 && e.Level == LogLevel.Debug));
        }
    }

    [Test]
    public async Task LogMessages_NeverContainParameterValues()
    {
        var (svc, log) = await LoggingTestHelpers.CreateSqliteAsync();
        await using (svc)
        {
            await svc.ExecuteQueryAsync(
                "SELECT * FROM items WHERE id = @id",
                new Dictionary<string, object?> { ["@id"] = 42 });

            // The value 42 must not appear in any log message
            Assert.That(log.Entries, Has.None.Matches<LogEntry>(e =>
                e.Message.Contains("42")));
        }
    }
}

// ── US2: Connection Lifecycle Logging ────────────────────────────────────────

[TestFixture]
public class ConnectionLoggingTests
{
    [Test]
    public async Task ConnectAsync_Success_EmitsConnectionOpened_Information()
    {
        var loggerFactory = new TestLoggerFactory();
        await using var svc = new SqliteFactory(loggerFactory).CreateDatabaseService();
        await svc.ConnectAsync("Data Source=:memory:;Version=3;");

        Assert.That(loggerFactory.Logger.Entries, Has.Some.Matches<LogEntry>(e =>
            e.EventId.Id == 1 && e.Level == LogLevel.Information));
    }

    [Test]
    public async Task ConnectAsync_Failure_EmitsConnectionFailed_Error()
    {
        var loggerFactory = new TestLoggerFactory();
        await using var svc = new SqliteFactory(loggerFactory).CreateDatabaseService();

        Assert.ThrowsAsync<DatabaseConnectionException>(() =>
            svc.ConnectAsync(@"Data Source=Z:\nonexistent\bad.sqlite;Version=3;"));

        Assert.That(loggerFactory.Logger.Entries, Has.Some.Matches<LogEntry>(e =>
            e.EventId.Id == 2 && e.Level == LogLevel.Error && e.Exception != null));
    }

    [Test]
    public async Task CloseAsync_EmitsConnectionClosed_Debug()
    {
        var loggerFactory = new TestLoggerFactory();
        await using var svc = new SqliteFactory(loggerFactory).CreateDatabaseService();
        await svc.ConnectAsync("Data Source=:memory:;Version=3;");
        await svc.CloseAsync();

        Assert.That(loggerFactory.Logger.Entries, Has.Some.Matches<LogEntry>(e =>
            e.EventId.Id == 3 && e.Level == LogLevel.Debug));
    }

    [Test]
    public async Task DisposeAsync_EmitsConnectionDisposed_Debug()
    {
        var loggerFactory = new TestLoggerFactory();
        var svc = new SqliteFactory(loggerFactory).CreateDatabaseService();
        await svc.ConnectAsync("Data Source=:memory:;Version=3;");
        await svc.DisposeAsync();

        Assert.That(loggerFactory.Logger.Entries, Has.Some.Matches<LogEntry>(e =>
            e.EventId.Id == 4 && e.Level == LogLevel.Debug));
    }

    [Test]
    public async Task DisposeAsync_WithActiveTransaction_EmitsTransactionRolledBackOnDispose()
    {
        var loggerFactory = new TestLoggerFactory();
        var svc = new SqliteFactory(loggerFactory).CreateDatabaseService();
        await svc.ConnectAsync("Data Source=:memory:;Version=3;");
        await svc.ExecuteNonQueryAsync("CREATE TABLE t (id INTEGER)");
        await svc.BeginTransactionAsync();
        await svc.DisposeAsync();

        var entries = loggerFactory.Logger.Entries.ToList();
        var rollbackIdx = entries.FindIndex(e => e.EventId.Id == 5);
        var disposeIdx  = entries.FindIndex(e => e.EventId.Id == 4);
        Assert.That(rollbackIdx, Is.GreaterThanOrEqualTo(0), "TransactionRolledBackOnDispose not emitted");
        Assert.That(disposeIdx,  Is.GreaterThanOrEqualTo(0), "ConnectionDisposed not emitted");
        Assert.That(rollbackIdx, Is.LessThan(disposeIdx), "Rollback must precede dispose");
    }

    [Test]
    public async Task ConnectAsync_LogMessage_DoesNotContainPassword()
    {
        var loggerFactory = new TestLoggerFactory();
        await using var svc = new SqliteFactory(loggerFactory).CreateDatabaseService();
        // Use a connection string that would contain a password if not redacted.
        // The driver may reject password-protected connections; either way the log entry is captured.
        try { await svc.ConnectAsync("Data Source=:memory:;Password=SuperSecret;Version=3;"); }
        catch (DatabaseConnectionException) { /* expected on environments without password support */ }

        Assert.That(loggerFactory.Logger.Entries, Has.None.Matches<LogEntry>(e =>
            e.Message.Contains("SuperSecret")));
    }
}

// ── US3: Transaction Logging ──────────────────────────────────────────────────

[TestFixture]
public class TransactionLoggingTests
{
    private TestLoggerFactory? _loggerFactory;
    private IDatabaseService? _svc;

    [SetUp]
    public async Task SetUp()
    {
        _loggerFactory = new TestLoggerFactory();
        _svc = new SqliteFactory(_loggerFactory).CreateDatabaseService();
        await _svc.ConnectAsync("Data Source=:memory:;Version=3;");
        await _svc.ExecuteNonQueryAsync("CREATE TABLE t (id INTEGER PRIMARY KEY)");
    }

    [TearDown]
    public async Task TearDown()
    {
        if (_svc is not null) await _svc.DisposeAsync();
        _loggerFactory?.Dispose();
    }

    [Test]
    public async Task BeginTransactionAsync_EmitsTransactionStarted_Debug()
    {
        await _svc!.BeginTransactionAsync();
        await _svc.RollbackAsync();

        Assert.That(_loggerFactory!.Logger.Entries, Has.Some.Matches<LogEntry>(e =>
            e.EventId.Id == 300 && e.Level == LogLevel.Debug));
    }

    [Test]
    public async Task CommitAsync_EmitsTransactionCommitted_Debug()
    {
        await _svc!.BeginTransactionAsync();
        await _svc.CommitAsync();

        Assert.That(_loggerFactory!.Logger.Entries, Has.Some.Matches<LogEntry>(e =>
            e.EventId.Id == 310 && e.Level == LogLevel.Debug));
    }

    [Test]
    public async Task RollbackAsync_EmitsTransactionRolledBack_Debug()
    {
        await _svc!.BeginTransactionAsync();
        await _svc.RollbackAsync();

        Assert.That(_loggerFactory!.Logger.Entries, Has.Some.Matches<LogEntry>(e =>
            e.EventId.Id == 320 && e.Level == LogLevel.Debug));
    }
}

// ── US4: Verbosity Control ────────────────────────────────────────────────────

[TestFixture]
public class VerbosityTests
{
    [Test]
    public async Task MinimumLevelWarning_SuccessfulQuery_EmitsNoEntries()
    {
        var loggerFactory = new TestLoggerFactory(LogLevel.Warning);
        await using var svc = new SqliteFactory(loggerFactory).CreateDatabaseService();
        await svc.ConnectAsync("Data Source=:memory:;Version=3;");
        await svc.ExecuteNonQueryAsync("CREATE TABLE t (id INTEGER)");

        await svc.ExecuteQueryAsync("SELECT * FROM t");

        // Information (ConnectAsync) is also below Warning, so zero entries expected
        Assert.That(loggerFactory.Logger.Entries, Is.Empty);
    }

    [Test]
    public async Task MinimumLevelDebug_SuccessfulQuery_EmitsQueryExecutedEntry()
    {
        var loggerFactory = new TestLoggerFactory(LogLevel.Debug);
        await using var svc = new SqliteFactory(loggerFactory).CreateDatabaseService();
        await svc.ConnectAsync("Data Source=:memory:;Version=3;");
        await svc.ExecuteNonQueryAsync("CREATE TABLE t (id INTEGER)");

        await svc.ExecuteQueryAsync("SELECT * FROM t");

        Assert.That(loggerFactory.Logger.Entries, Has.Some.Matches<LogEntry>(e =>
            e.EventId.Id == 100));
    }

    [Test]
    public async Task MinimumLevelWarning_ConnectionSuccess_EmitsNoEntries()
    {
        // Information is below Warning — ConnectionOpened must not appear
        var loggerFactory = new TestLoggerFactory(LogLevel.Warning);
        await using var svc = new SqliteFactory(loggerFactory).CreateDatabaseService();
        await svc.ConnectAsync("Data Source=:memory:;Version=3;");

        Assert.That(loggerFactory.Logger.Entries, Is.Empty);
    }
}

// ── Polish: No-logger smoke test ─────────────────────────────────────────────

[TestFixture]
public class NoLoggerSmokeTests
{
    [Test]
    public async Task SqliteFactory_NoLogger_WorksIdenticallyToLogged()
    {
        await using var svc = new SqliteFactory().CreateDatabaseService();
        await svc.ConnectAsync("Data Source=:memory:;Version=3;");
        await svc.ExecuteNonQueryAsync("CREATE TABLE t (id INTEGER)");
        await svc.ExecuteNonQueryAsync("INSERT INTO t VALUES (1)");

        var result = await svc.ExecuteQueryAsync("SELECT * FROM t");
        Assert.That(result.Rows.Count, Is.EqualTo(1));
        Assert.That(svc.IsOpen(), Is.True);
    }
}
