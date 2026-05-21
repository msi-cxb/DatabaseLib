using System.Data;
using NUnit.Framework;

namespace DatabaseLib.Tests.Integration;

[TestFixture]
[Category("Integration")]
public class SqliteIntegrationTests
{
    private string _dbPath = string.Empty;
    private string _connectionString = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"dblib_test_{Guid.NewGuid():N}.sqlite");
        _connectionString = $"Data Source={_dbPath};Version=3;";
    }

    [TearDown]
    public void TearDown()
    {
        if (File.Exists(_dbPath)) File.Delete(_dbPath);
    }

    // ── Connection ───────────────────────────────────────────────────────────

    [Test]
    public async Task ConnectAsync_ValidPath_Succeeds()
    {
        await using var svc = new SqliteFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        Assert.That(svc.IsOpen(), Is.True);
    }

    [Test]
    public async Task ConnectAsync_InvalidPath_ThrowsDatabaseConnectionException()
    {
        await using var svc = new SqliteFactory().CreateDatabaseService();
        var badCs = @"Data Source=Z:\nonexistent\path\that\will\fail\db.sqlite;Version=3;";
        Assert.ThrowsAsync<DatabaseConnectionException>(() => svc.ConnectAsync(badCs));
    }

    // ── ExecuteQueryAsync ────────────────────────────────────────────────────

    [Test]
    public async Task ExecuteQueryAsync_SelectOne_ReturnsOneRowOneColumn()
    {
        await using var svc = new SqliteFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);

        DataTable result = await svc.ExecuteQueryAsync("SELECT 1 AS v");

        Assert.That(result.Rows.Count, Is.EqualTo(1));
        Assert.That(result.Columns["v"], Is.Not.Null);
    }

    [Test]
    public async Task ExecuteQueryAsync_WithParameter_ReturnsFilteredRows()
    {
        await using var svc = new SqliteFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);

        await svc.ExecuteNonQueryAsync(
            "CREATE TABLE items (id INTEGER, name TEXT)");
        await svc.ExecuteNonQueryAsync(
            "INSERT INTO items VALUES (1, 'alpha'), (2, 'beta'), (3, 'gamma')");

        DataTable result = await svc.ExecuteQueryAsync(
            "SELECT * FROM items WHERE id > @minId",
            new Dictionary<string, object?> { ["@minId"] = 1 });

        Assert.That(result.Rows.Count, Is.EqualTo(2));
    }

    [Test]
    public async Task ExecuteQueryAsync_EmptyResult_ReturnsEmptyDataTableWithSchema()
    {
        await using var svc = new SqliteFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);

        await svc.ExecuteNonQueryAsync("CREATE TABLE empty_tbl (id INTEGER, val TEXT)");

        DataTable result = await svc.ExecuteQueryAsync("SELECT * FROM empty_tbl WHERE 1=0");

        Assert.That(result.Rows.Count, Is.EqualTo(0));
        Assert.That(result.Columns.Count, Is.EqualTo(2));
    }

    // ── DatabaseType ─────────────────────────────────────────────────────────

    [Test]
    public void DatabaseType_ReturnsSQLite()
    {
        var svc = new SqliteFactory().CreateDatabaseService();
        Assert.That(svc.DatabaseType, Is.EqualTo("SQLite"));
    }

    // ── Pre-connect guards ───────────────────────────────────────────────────

    [Test]
    public void ExecuteQueryAsync_BeforeConnect_ThrowsInvalidOperationException()
    {
        var svc = new SqliteFactory().CreateDatabaseService();
        Assert.ThrowsAsync<InvalidOperationException>(() => svc.ExecuteQueryAsync("SELECT 1"));
    }

    // ── ReadTableAsync / WriteTableAsync ─────────────────────────────────────

    [Test]
    public async Task ReadTableAsync_KnownTable_ReturnsCorrectRowAndColumnCount()
    {
        await using var svc = new SqliteFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync("CREATE TABLE products (id INTEGER PRIMARY KEY, name TEXT, price REAL)");
        await svc.ExecuteNonQueryAsync("INSERT INTO products VALUES (1,'apple',0.5),(2,'banana',0.3),(3,'cherry',1.2)");

        DataTable dt = await svc.ReadTableAsync("products");

        Assert.That(dt.Rows.Count, Is.EqualTo(3));
        Assert.That(dt.Columns.Count, Is.EqualTo(3));
        Assert.That(dt.TableName, Is.EqualTo("products"));
    }

    [Test]
    public async Task WriteTableAsync_AddRow_PersistsInsert()
    {
        await using var svc = new SqliteFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync("CREATE TABLE products (id INTEGER PRIMARY KEY, name TEXT, price REAL)");
        await svc.ExecuteNonQueryAsync("INSERT INTO products VALUES (1,'apple',0.5)");

        DataTable dt = await svc.ReadTableAsync("products");
        DataRow newRow = dt.NewRow();
        newRow["id"] = 2; newRow["name"] = "banana"; newRow["price"] = 0.3;
        dt.Rows.Add(newRow);
        await svc.WriteTableAsync(dt);

        DataTable result = await svc.ReadTableAsync("products");
        Assert.That(result.Rows.Count, Is.EqualTo(2));
    }

    [Test]
    public async Task WriteTableAsync_ModifyRow_PersistsUpdate()
    {
        await using var svc = new SqliteFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync("CREATE TABLE products (id INTEGER PRIMARY KEY, name TEXT, price REAL)");
        await svc.ExecuteNonQueryAsync("INSERT INTO products VALUES (1,'apple',0.5)");

        DataTable dt = await svc.ReadTableAsync("products");
        dt.Rows[0]["price"] = 9.99;
        await svc.WriteTableAsync(dt);

        DataTable result = await svc.ReadTableAsync("products");
        Assert.That(Convert.ToDouble(result.Rows[0]["price"]), Is.EqualTo(9.99).Within(0.001));
    }

    [Test]
    public async Task WriteTableAsync_DeleteRow_PersistsDeletion()
    {
        await using var svc = new SqliteFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync("CREATE TABLE products (id INTEGER PRIMARY KEY, name TEXT, price REAL)");
        await svc.ExecuteNonQueryAsync("INSERT INTO products VALUES (1,'apple',0.5),(2,'banana',0.3)");

        DataTable dt = await svc.ReadTableAsync("products");
        dt.Rows[0].Delete();
        await svc.WriteTableAsync(dt);

        DataTable result = await svc.ReadTableAsync("products");
        Assert.That(result.Rows.Count, Is.EqualTo(1));
    }

    [Test]
    public async Task WriteTableAsync_NonExistentTable_ThrowsDatabaseWriteException()
    {
        await using var svc = new SqliteFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);

        var dt = new DataTable("no_such_table_xyz");
        dt.Columns.Add("id", typeof(int));
        dt.Rows.Add(dt.NewRow());

        Assert.ThrowsAsync<DatabaseWriteException>(() => svc.WriteTableAsync(dt));
    }

    // ── Transactions ─────────────────────────────────────────────────────────

    [Test]
    public async Task Transaction_Rollback_LeavesNoRows()
    {
        await using var svc = new SqliteFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync("CREATE TABLE accts (id INTEGER PRIMARY KEY, bal REAL)");

        await svc.BeginTransactionAsync();
        await svc.ExecuteNonQueryAsync("INSERT INTO accts VALUES (1, 100.0)");
        await svc.RollbackAsync();

        DataTable result = await svc.ExecuteQueryAsync("SELECT * FROM accts");
        Assert.That(result.Rows.Count, Is.EqualTo(0));
    }

    [Test]
    public async Task Transaction_Commit_PersistsRows()
    {
        await using var svc = new SqliteFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync("CREATE TABLE accts (id INTEGER PRIMARY KEY, bal REAL)");

        await svc.BeginTransactionAsync();
        await svc.ExecuteNonQueryAsync("INSERT INTO accts VALUES (1, 100.0)");
        await svc.CommitAsync();

        DataTable result = await svc.ExecuteQueryAsync("SELECT * FROM accts");
        Assert.That(result.Rows.Count, Is.EqualTo(1));
    }

    [Test]
    public async Task Transaction_BeginTwice_ThrowsInvalidOperationException()
    {
        await using var svc = new SqliteFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);

        await svc.BeginTransactionAsync();
        Assert.ThrowsAsync<InvalidOperationException>(() => svc.BeginTransactionAsync());
    }

    [Test]
    public async Task Transaction_AbandonedOnDisposeAsync_IsRolledBack()
    {
        // Insert initial row outside transaction, then update it inside a tx,
        // dispose without committing — original value must survive.
        await svc_setup();

        await using var svc = new SqliteFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.BeginTransactionAsync();
        await svc.ExecuteNonQueryAsync("INSERT INTO accts VALUES (2, 999.0)");
        // Dispose without commit — triggers RollbackAsync then CloseAsync.
        await svc.DisposeAsync();

        await using var verify = new SqliteFactory().CreateDatabaseService();
        await verify.ConnectAsync(_connectionString);
        DataTable result = await verify.ExecuteQueryAsync("SELECT * FROM accts WHERE id = 2");
        Assert.That(result.Rows.Count, Is.EqualTo(0));

        async Task svc_setup()
        {
            await using var setup = new SqliteFactory().CreateDatabaseService();
            await setup.ConnectAsync(_connectionString);
            await setup.ExecuteNonQueryAsync("CREATE TABLE accts (id INTEGER PRIMARY KEY, bal REAL)");
        }
    }
}
