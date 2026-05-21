using System.Data;
using NUnit.Framework;

namespace DatabaseLib.Tests.Unit;

/// <summary>
/// Unit tests for <see cref="DatabaseManager"/> using an in-memory SQLite backend.
/// Verifies that all proxy methods delegate correctly to the underlying service.
/// </summary>
[TestFixture]
public class DatabaseManagerTests
{
    private DatabaseManager _mgr = null!;

    [SetUp]
    public async Task SetUp()
    {
        _mgr = new DatabaseManager(new SqliteFactory());
        await _mgr.ConnectAsync("Data Source=:memory:;Version=3;");
        await _mgr.ExecuteNonQueryAsync(
            "CREATE TABLE t (id INTEGER PRIMARY KEY, val TEXT)");
    }

    [TearDown]
    public async Task TearDown()
    {
        await _mgr.DisposeAsync();
    }

    [Test]
    public void DatabaseType_ReturnsSQLite()
    {
        Assert.That(_mgr.DatabaseType, Is.EqualTo("SQLite"));
    }

    [Test]
    public void IsOpen_AfterConnect_ReturnsTrue()
    {
        Assert.That(_mgr.IsOpen(), Is.True);
    }

    [Test]
    public async Task CloseAsync_ClosesConnection()
    {
        await _mgr.CloseAsync();
        Assert.That(_mgr.IsOpen(), Is.False);
    }

    [Test]
    public async Task ExecuteNonQueryAsync_ReturnsRowsAffected()
    {
        int rows = await _mgr.ExecuteNonQueryAsync(
            "INSERT INTO t VALUES (@id, @val)",
            new Dictionary<string, object?> { ["@id"] = 1, ["@val"] = "x" });
        Assert.That(rows, Is.EqualTo(1));
    }

    [Test]
    public async Task ExecuteQueryAsync_ReturnsDataTable()
    {
        await _mgr.ExecuteNonQueryAsync("INSERT INTO t VALUES (1,'a')");
        DataTable dt = await _mgr.ExecuteQueryAsync("SELECT * FROM t");
        Assert.That(dt.Rows.Count, Is.EqualTo(1));
    }

    [Test]
    public async Task ExecuteScalarAsync_ReturnsFirstCell()
    {
        await _mgr.ExecuteNonQueryAsync("INSERT INTO t VALUES (1,'hello')");
        object? result = await _mgr.ExecuteScalarAsync("SELECT val FROM t WHERE id=1");
        Assert.That(Convert.ToString(result), Is.EqualTo("hello"));
    }

    [Test]
    public async Task ReadTableAsync_WriteTableAsync_RoundTrip()
    {
        await _mgr.ExecuteNonQueryAsync("INSERT INTO t VALUES (1,'alpha')");
        DataTable dt = await _mgr.ReadTableAsync("t");

        DataRow row = dt.NewRow();
        row["id"]  = 2;
        row["val"] = "beta";
        dt.Rows.Add(row);
        await _mgr.WriteTableAsync(dt);

        DataTable after = await _mgr.ExecuteQueryAsync("SELECT COUNT(*) AS n FROM t");
        Assert.That(Convert.ToInt64(after.Rows[0]["n"]), Is.EqualTo(2));
    }

    [Test]
    public async Task BeginTransactionAsync_Rollback_LeavesNoRows()
    {
        await _mgr.BeginTransactionAsync();
        await _mgr.ExecuteNonQueryAsync("INSERT INTO t VALUES (1,'x')");
        await _mgr.RollbackAsync();

        DataTable dt = await _mgr.ExecuteQueryAsync("SELECT COUNT(*) AS n FROM t");
        Assert.That(Convert.ToInt64(dt.Rows[0]["n"]), Is.EqualTo(0));
    }

    [Test]
    public async Task BeginTransactionAsync_Commit_PersistsRows()
    {
        await _mgr.BeginTransactionAsync();
        await _mgr.ExecuteNonQueryAsync("INSERT INTO t VALUES (1,'x')");
        await _mgr.CommitAsync();

        DataTable dt = await _mgr.ExecuteQueryAsync("SELECT COUNT(*) AS n FROM t");
        Assert.That(Convert.ToInt64(dt.Rows[0]["n"]), Is.EqualTo(1));
    }
}
