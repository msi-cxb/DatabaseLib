using System.Data;
using NUnit.Framework;

namespace DatabaseLib.Tests.Integration;

/// <summary>
/// Validates that 50 concurrent async callers each receive correct, isolated query results
/// with no corruption or deadlocks (SC-005).
/// Each caller creates its own service instance via factory — no shared service state.
/// </summary>
[TestFixture]
[Category("Integration")]
public class ConcurrencyTests
{
    private const int ReaderCount = 50;
    private const int WriterCount = 20;

    // ── SQLite concurrent readers ────────────────────────────────────────────

    [Test]
    public async Task ConcurrentReaders_50_SQLite_AllSucceed()
    {
        var tasks = Enumerable.Range(0, ReaderCount).Select(async _ =>
        {
            // Each reader gets its own in-memory SQLite DB — no file contention.
            await using var svc = new SqliteFactory().CreateDatabaseService();
            await svc.ConnectAsync("Data Source=:memory:;Version=3;");
            DataTable result = await svc.ExecuteQueryAsync("SELECT 42 AS answer");
            Assert.That(result.Rows.Count, Is.EqualTo(1));
            Assert.That(Convert.ToInt32(result.Rows[0]["answer"]), Is.EqualTo(42));
        });

        await Task.WhenAll(tasks);
    }

    // ── DuckDB concurrent readers ────────────────────────────────────────────

    [Test]
    public async Task ConcurrentReaders_50_DuckDB_AllSucceed()
    {
        var tasks = Enumerable.Range(0, ReaderCount).Select(async _ =>
        {
            // Each reader gets its own in-memory DuckDB instance.
            await using var svc = new DuckDbFactory().CreateDatabaseService();
            await svc.ConnectAsync("Data Source=:memory:");
            DataTable result = await svc.ExecuteQueryAsync("SELECT 42 AS answer");
            Assert.That(result.Rows.Count, Is.EqualTo(1));
            Assert.That(Convert.ToInt32(result.Rows[0]["answer"]), Is.EqualTo(42));
        });

        await Task.WhenAll(tasks);
    }

    // ── PostgreSQL concurrent readers ────────────────────────────────────────

    [Test]
    public async Task ConcurrentReaders_50_PostgreSQL_AllSucceed()
    {
        var connStr = Environment.GetEnvironmentVariable("POSTGRES_CONN_STR")
            ?? "Host=localhost;Port=5432;Database=testdb;Username=postgres;Password=test;";

        var tasks = Enumerable.Range(0, ReaderCount).Select(async _ =>
        {
            // Each reader creates its own service; Npgsql connection pool manages connections.
            await using var svc = new PostgreSqlFactory().CreateDatabaseService();
            await svc.ConnectAsync(connStr);
            DataTable result = await svc.ExecuteQueryAsync("SELECT 42 AS answer");
            Assert.That(result.Rows.Count, Is.EqualTo(1));
            Assert.That(Convert.ToInt32(result.Rows[0]["answer"]), Is.EqualTo(42));
        });

        await Task.WhenAll(tasks);
    }

    // ── SQLite concurrent transactional writers ──────────────────────────────

    [Test]
    public async Task ConcurrentWriters_20_SQLite_NoConflicts()
    {
        // Each writer has its own in-memory DB — completely isolated, no conflicts.
        var tasks = Enumerable.Range(0, WriterCount).Select(async i =>
        {
            await using var svc = new SqliteFactory().CreateDatabaseService();
            await svc.ConnectAsync("Data Source=:memory:;Version=3;");
            await svc.ExecuteNonQueryAsync("CREATE TABLE ledger (id INTEGER PRIMARY KEY, amount REAL)");

            await svc.BeginTransactionAsync();
            for (int row = 0; row < 5; row++)
                await svc.ExecuteNonQueryAsync(
                    "INSERT INTO ledger VALUES (@id, @amount)",
                    new Dictionary<string, object?> { ["@id"] = i * 10 + row, ["@amount"] = row * 1.5 });
            await svc.CommitAsync();

            DataTable result = await svc.ExecuteQueryAsync("SELECT COUNT(*) AS cnt FROM ledger");
            Assert.That(Convert.ToInt32(result.Rows[0]["cnt"]), Is.EqualTo(5));
        });

        await Task.WhenAll(tasks);
    }

    // ── DuckDB concurrent transactional writers ──────────────────────────────

    [Test]
    public async Task ConcurrentWriters_20_DuckDB_NoConflicts()
    {
        var tasks = Enumerable.Range(0, WriterCount).Select(async i =>
        {
            await using var svc = new DuckDbFactory().CreateDatabaseService();
            await svc.ConnectAsync("Data Source=:memory:");
            await svc.ExecuteNonQueryAsync("CREATE TABLE ledger (id INTEGER PRIMARY KEY, amount DOUBLE)");

            await svc.BeginTransactionAsync();
            for (int row = 0; row < 5; row++)
                await svc.ExecuteNonQueryAsync(
                    "INSERT INTO ledger VALUES (@id, @amount)",
                    new Dictionary<string, object?> { ["@id"] = i * 10 + row, ["@amount"] = row * 1.5 });
            await svc.CommitAsync();

            DataTable result = await svc.ExecuteQueryAsync("SELECT COUNT(*) AS cnt FROM ledger");
            Assert.That(Convert.ToInt64(result.Rows[0]["cnt"]), Is.EqualTo(5));
        });

        await Task.WhenAll(tasks);
    }

    // ── PostgreSQL concurrent transactional writers ──────────────────────────

    [Test]
    public async Task ConcurrentWriters_20_PostgreSQL_DistinctRows_NoConflicts()
    {
        var connStr = Environment.GetEnvironmentVariable("POSTGRES_CONN_STR")
            ?? "Host=localhost;Port=5432;Database=testdb;Username=postgres;Password=test;";

        var tbl = $"ledger_{Guid.NewGuid():N}"[..20];

        // Create shared table up front.
        await using var setup = new PostgreSqlFactory().CreateDatabaseService();
        await setup.ConnectAsync(connStr);
        await setup.ExecuteNonQueryAsync($"CREATE TABLE {tbl} (id INT PRIMARY KEY, amount DOUBLE PRECISION)");

        try
        {
            // Each writer inserts its own distinct row range — no key conflicts.
            var tasks = Enumerable.Range(0, WriterCount).Select(async i =>
            {
                await using var svc = new PostgreSqlFactory().CreateDatabaseService();
                await svc.ConnectAsync(connStr);

                await svc.BeginTransactionAsync();
                for (int row = 0; row < 5; row++)
                    await svc.ExecuteNonQueryAsync(
                        $"INSERT INTO {tbl} VALUES (@id, @amount)",
                        new Dictionary<string, object?> { ["@id"] = i * 10 + row, ["@amount"] = row * 1.5 });
                await svc.CommitAsync();
            });

            await Task.WhenAll(tasks);

            DataTable result = await setup.ExecuteQueryAsync($"SELECT COUNT(*) AS cnt FROM {tbl}");
            Assert.That(Convert.ToInt64(result.Rows[0]["cnt"]), Is.EqualTo(WriterCount * 5));
        }
        finally
        {
            await setup.ExecuteNonQueryAsync($"DROP TABLE IF EXISTS {tbl}");
        }
    }
}
