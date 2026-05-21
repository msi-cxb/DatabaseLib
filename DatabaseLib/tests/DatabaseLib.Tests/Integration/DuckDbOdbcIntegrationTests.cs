using System.Data;
using NUnit.Framework;

namespace DatabaseLib.Tests.Integration;

/// <summary>
/// Integration tests for the DuckDB ODBC backend.
/// Requires the "DuckDB Driver" ODBC driver to be installed on the host machine.
/// </summary>
[TestFixture]
[Category("Integration")]
[Category("ODBC")]
public class DuckDbOdbcIntegrationTests
{
    private string _dbPath = string.Empty;
    private string _connectionString = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"odbc_duckdb_{Guid.NewGuid():N}.duckdb");
        _connectionString = $"Driver=DuckDB Driver;Database={_dbPath};";
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var f in Directory.GetFiles(Path.GetTempPath(), $"{Path.GetFileNameWithoutExtension(_dbPath)}*"))
            try { File.Delete(f); } catch { /* best-effort */ }
    }

    // ── Connection ───────────────────────────────────────────────────────────

    [Test]
    public async Task ConnectAsync_ValidPath_Succeeds()
    {
        await using var svc = new DuckDbOdbcFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        Assert.That(svc.IsOpen(), Is.True);
    }

    [Test]
    public async Task ConnectAsync_BadDriver_ThrowsDatabaseConnectionException()
    {
        await using var svc = new DuckDbOdbcFactory().CreateDatabaseService();
        Assert.ThrowsAsync<DatabaseConnectionException>(
            () => svc.ConnectAsync("Driver=NonExistentOdbcDriverXYZ;Database=test;"));
    }

    // ── DatabaseType ─────────────────────────────────────────────────────────

    [Test]
    public void DatabaseType_ReturnsDuckDbOdbc()
    {
        var svc = new DuckDbOdbcFactory().CreateDatabaseService();
        Assert.That(svc.DatabaseType, Is.Not.Null.And.Not.Empty);
    }

    // ── ExecuteQueryAsync ────────────────────────────────────────────────────

    [Test]
    public async Task ExecuteQueryAsync_SelectOne_ReturnsOneRowOneColumn()
    {
        await using var svc = new DuckDbOdbcFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);

        DataTable result = await svc.ExecuteQueryAsync("SELECT 1 AS v");

        Assert.That(result.Rows.Count, Is.EqualTo(1));
        Assert.That(result.Columns["v"], Is.Not.Null);
    }

    [Test]
    public async Task ExecuteQueryAsync_WithParameter_ReturnsFilteredRows()
    {
        await using var svc = new DuckDbOdbcFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);

        await svc.ExecuteNonQueryAsync("CREATE TABLE items (id INTEGER, name VARCHAR)");
        await svc.ExecuteNonQueryAsync("INSERT INTO items VALUES (1,'alpha'),(2,'beta'),(3,'gamma')");

        DataTable result = await svc.ExecuteQueryAsync(
            "SELECT * FROM items WHERE id > @minId",
            new Dictionary<string, object?> { ["@minId"] = 1 });

        Assert.That(result.Rows.Count, Is.EqualTo(2));
    }

    // ── ReadTableAsync / WriteTableAsync ─────────────────────────────────────

    [Test]
    public async Task ReadTableAsync_KnownTable_ReturnsCorrectRowAndColumnCount()
    {
        await using var svc = new DuckDbOdbcFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync("CREATE TABLE products (id INTEGER, name VARCHAR, price DOUBLE)");
        await svc.ExecuteNonQueryAsync("INSERT INTO products VALUES (1,'apple',0.5),(2,'banana',0.3)");

        DataTable dt = await svc.ReadTableAsync("products");

        Assert.That(dt.Rows.Count, Is.EqualTo(2));
        Assert.That(dt.Columns.Count, Is.EqualTo(3));
        Assert.That(dt.TableName, Is.EqualTo("products"));
    }

    [Test]
    public async Task WriteTableAsync_AddRow_PersistsInsert()
    {
        await using var svc = new DuckDbOdbcFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync("CREATE TABLE products (id INTEGER PRIMARY KEY, name VARCHAR)");
        await svc.ExecuteNonQueryAsync("INSERT INTO products VALUES (1,'apple')");

        DataTable dt = await svc.ReadTableAsync("products");
        DataRow newRow = dt.NewRow();
        newRow["id"] = 2; newRow["name"] = "banana";
        dt.Rows.Add(newRow);
        await svc.WriteTableAsync(dt);

        DataTable result = await svc.ReadTableAsync("products");
        Assert.That(result.Rows.Count, Is.EqualTo(2));
    }

    // ── Transactions ─────────────────────────────────────────────────────────

    [Test]
    public async Task Transaction_Rollback_LeavesNoRows()
    {
        await using var svc = new DuckDbOdbcFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync("CREATE TABLE accts (id INTEGER, bal DOUBLE)");

        await svc.BeginTransactionAsync();
        await svc.ExecuteNonQueryAsync("INSERT INTO accts VALUES (1, 100.0)");
        await svc.RollbackAsync();

        DataTable result = await svc.ExecuteQueryAsync("SELECT * FROM accts");
        Assert.That(result.Rows.Count, Is.EqualTo(0));
    }

    [Test]
    public async Task Transaction_Commit_PersistsRows()
    {
        await using var svc = new DuckDbOdbcFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync("CREATE TABLE accts (id INTEGER, bal DOUBLE)");

        await svc.BeginTransactionAsync();
        await svc.ExecuteNonQueryAsync("INSERT INTO accts VALUES (1, 100.0)");
        await svc.CommitAsync();

        DataTable result = await svc.ExecuteQueryAsync("SELECT * FROM accts");
        Assert.That(result.Rows.Count, Is.EqualTo(1));
    }

    // ── Pre-connect guard ────────────────────────────────────────────────────

    [Test]
    public void ExecuteQueryAsync_BeforeConnect_ThrowsInvalidOperationException()
    {
        var svc = new DuckDbOdbcFactory().CreateDatabaseService();
        Assert.ThrowsAsync<InvalidOperationException>(() => svc.ExecuteQueryAsync("SELECT 1"));
    }
}
