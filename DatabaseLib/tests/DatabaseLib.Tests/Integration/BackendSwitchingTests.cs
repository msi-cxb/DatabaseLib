using System.Data;
using NUnit.Framework;

namespace DatabaseLib.Tests.Integration;

/// <summary>
/// Validates User Story 6 (SC-006): identical application code runs against all 5 factories
/// by changing only the factory instantiation line. Uses only INTEGER and TEXT columns —
/// the lowest common denominator that maps cleanly across all supported backends.
/// </summary>
[TestFixture]
[Category("Integration")]
public class BackendSwitchingTests
{
    // ── Shared workflow ──────────────────────────────────────────────────────

    /// <summary>
    /// Runs <see cref="ExecuteQueryAsync"/>, <see cref="ReadTableAsync"/>, and
    /// <see cref="WriteTableAsync"/> against an already-connected service using
    /// a pre-created table <paramref name="tableName"/>.
    /// </summary>
    private static async Task RunWorkflow(IDatabaseService svc, string tableName)
    {
        // Insert two known rows via the standard parameterized API.
        await svc.ExecuteNonQueryAsync(
            $"INSERT INTO {tableName} VALUES (@id, @name)",
            new Dictionary<string, object?> { ["@id"] = 1, ["@name"] = "Alpha" });
        await svc.ExecuteNonQueryAsync(
            $"INSERT INTO {tableName} VALUES (@id, @name)",
            new Dictionary<string, object?> { ["@id"] = 2, ["@name"] = "Beta" });

        // ── ExecuteQueryAsync ────────────────────────────────────────────────
        DataTable q = await svc.ExecuteQueryAsync(
            $"SELECT * FROM {tableName} ORDER BY id");

        Assert.That(q.Rows.Count, Is.EqualTo(2), "ExecuteQueryAsync row count");

        // Column names must include 'id' and 'name' (case-insensitive).
        var colNames = q.Columns.Cast<DataColumn>()
                        .Select(c => c.ColumnName.ToLowerInvariant())
                        .ToList();
        Assert.That(colNames, Does.Contain("id"),   "column 'id' present");
        Assert.That(colNames, Does.Contain("name"), "column 'name' present");

        // Values must round-trip correctly.
        Assert.That(Convert.ToString(q.Rows[0]["name"]), Is.EqualTo("Alpha"));
        Assert.That(Convert.ToString(q.Rows[1]["name"]), Is.EqualTo("Beta"));

        // ── ReadTableAsync ───────────────────────────────────────────────────
        DataTable t = await svc.ReadTableAsync(tableName);

        Assert.That(t.Rows.Count, Is.EqualTo(2), "ReadTableAsync row count");

        var tColNames = t.Columns.Cast<DataColumn>()
                         .Select(c => c.ColumnName.ToLowerInvariant())
                         .ToList();
        Assert.That(tColNames, Does.Contain("id"),   "ReadTable column 'id'");
        Assert.That(tColNames, Does.Contain("name"), "ReadTable column 'name'");

        // ── WriteTableAsync ──────────────────────────────────────────────────
        // Add a third row through the DataTable change-tracking API.
        DataRow newRow = t.NewRow();
        newRow["id"]   = 3;
        newRow["name"] = "Gamma";
        t.Rows.Add(newRow);
        await svc.WriteTableAsync(t);

        // Confirm the write persisted via an independent query.
        DataTable after = await svc.ExecuteQueryAsync(
            $"SELECT COUNT(*) AS cnt FROM {tableName}");
        Assert.That(Convert.ToInt64(after.Rows[0]["cnt"]), Is.EqualTo(3),
            "WriteTableAsync persisted the new row");
    }

    // ── SQLite native ────────────────────────────────────────────────────────

    [Test]
    public async Task BackendSwitch_SQLite_SameCodeSameResults()
    {
        await using var svc = new SqliteFactory().CreateDatabaseService();
        await svc.ConnectAsync("Data Source=:memory:;Version=3;");

        await svc.ExecuteNonQueryAsync(
            "CREATE TABLE products (id INTEGER PRIMARY KEY, name TEXT)");

        await RunWorkflow(svc, "products");
    }

    // ── DuckDB native ────────────────────────────────────────────────────────

    [Test]
    public async Task BackendSwitch_DuckDB_SameCodeSameResults()
    {
        await using var svc = new DuckDbFactory().CreateDatabaseService();
        await svc.ConnectAsync("Data Source=:memory:");

        await svc.ExecuteNonQueryAsync(
            "CREATE TABLE products (id INTEGER PRIMARY KEY, name TEXT)");

        await RunWorkflow(svc, "products");
    }

    // ── PostgreSQL native ────────────────────────────────────────────────────

    [Test]
    public async Task BackendSwitch_PostgreSQL_SameCodeSameResults()
    {
        var connStr = Environment.GetEnvironmentVariable("POSTGRES_CONN_STR")
            ?? "Host=localhost;Port=5432;Database=testdb;Username=postgres;Password=test;";

        // Use a unique table name to avoid conflicts with parallel test runs.
        var tbl = $"sw_{Guid.NewGuid():N}"[..20];

        await using var svc = new PostgreSqlFactory().CreateDatabaseService();
        await svc.ConnectAsync(connStr);
        await svc.ExecuteNonQueryAsync(
            $"CREATE TABLE {tbl} (id INTEGER PRIMARY KEY, name TEXT)");
        try
        {
            await RunWorkflow(svc, tbl);
        }
        finally
        {
            await svc.ExecuteNonQueryAsync($"DROP TABLE IF EXISTS {tbl}");
        }
    }

    // ── SQLite ODBC ──────────────────────────────────────────────────────────

    [Test]
    [Category("ODBC")]
    public async Task BackendSwitch_SQLiteOdbc_SameCodeSameResults()
    {
        var dbPath = Path.GetTempFileName();
        try
        {
            var connStr = $"Driver=SQLite3 ODBC Driver;NoWCHAR=1;Database={dbPath};";
            await using var svc = new SqliteOdbcFactory().CreateDatabaseService();
            await svc.ConnectAsync(connStr);

            await svc.ExecuteNonQueryAsync(
                "CREATE TABLE products (id INTEGER PRIMARY KEY, name TEXT)");

            await RunWorkflow(svc, "products");
        }
        finally
        {
            File.Delete(dbPath);
        }
    }

    // ── DuckDB ODBC ──────────────────────────────────────────────────────────

    [Test]
    [Category("ODBC")]
    public async Task BackendSwitch_DuckDbOdbc_SameCodeSameResults()
    {
        var dbPath = Path.ChangeExtension(Path.GetTempFileName(), ".duckdb");
        try
        {
            var connStr = $"Driver=DuckDB Driver;Database={dbPath};";
            await using var svc = new DuckDbOdbcFactory().CreateDatabaseService();
            await svc.ConnectAsync(connStr);

            await svc.ExecuteNonQueryAsync(
                "CREATE TABLE products (id INTEGER PRIMARY KEY, name TEXT)");

            await RunWorkflow(svc, "products");
        }
        finally
        {
            if (File.Exists(dbPath)) File.Delete(dbPath);
        }
    }
}
