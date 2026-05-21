using System.Data;
using NUnit.Framework;

namespace DatabaseLib.Tests.Integration;

[TestFixture]
[Category("Integration")]
public class DuckDbIntegrationTests
{
    private string _connectionString = "Data Source=:memory:";

    // ── Connection ───────────────────────────────────────────────────────────

    [Test]
    public async Task ConnectAsync_InMemory_Succeeds()
    {
        await using var svc = new DuckDbFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        Assert.That(svc.IsOpen(), Is.True);
    }

    [Test]
    public async Task ConnectAsync_BadConnectionString_ThrowsDatabaseConnectionException()
    {
        await using var svc = new DuckDbFactory().CreateDatabaseService();
        var bad = @"Data Source=Z:\nonexistent\deeply\nested\folder\db.duckdb";
        Assert.ThrowsAsync<DatabaseConnectionException>(() => svc.ConnectAsync(bad));
    }

    // ── DatabaseType ─────────────────────────────────────────────────────────

    [Test]
    public void DatabaseType_ReturnsDuckDB()
    {
        var svc = new DuckDbFactory().CreateDatabaseService();
        Assert.That(svc.DatabaseType, Is.EqualTo("DuckDB"));
    }

    // ── ExecuteQueryAsync ────────────────────────────────────────────────────

    [Test]
    public async Task ExecuteQueryAsync_SelectOne_ReturnsOneRowOneColumn()
    {
        await using var svc = new DuckDbFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);

        DataTable result = await svc.ExecuteQueryAsync("SELECT 1 AS v");

        Assert.That(result.Rows.Count, Is.EqualTo(1));
        Assert.That(result.Columns["v"], Is.Not.Null);
    }

    [Test]
    public async Task ExecuteQueryAsync_WithParameter_ReturnsFilteredRows()
    {
        await using var svc = new DuckDbFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);

        await svc.ExecuteNonQueryAsync("CREATE TABLE items (id INTEGER, name VARCHAR)");
        await svc.ExecuteNonQueryAsync("INSERT INTO items VALUES (1,'a'),(2,'b'),(3,'c')");

        DataTable result = await svc.ExecuteQueryAsync(
            "SELECT * FROM items WHERE id > @minId",
            new Dictionary<string, object?> { ["@minId"] = 1 });

        Assert.That(result.Rows.Count, Is.EqualTo(2));
    }

    [Test]
    public async Task ExecuteQueryAsync_EmptyResult_ReturnsEmptyDataTableWithSchema()
    {
        await using var svc = new DuckDbFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);

        await svc.ExecuteNonQueryAsync("CREATE TABLE empty_tbl (id INTEGER, val VARCHAR)");

        DataTable result = await svc.ExecuteQueryAsync("SELECT * FROM empty_tbl WHERE 1=0");

        Assert.That(result.Rows.Count, Is.EqualTo(0));
        Assert.That(result.Columns.Count, Is.EqualTo(2));
    }

    // ── Pre-connect guards ───────────────────────────────────────────────────

    [Test]
    public void ExecuteQueryAsync_BeforeConnect_ThrowsInvalidOperationException()
    {
        var svc = new DuckDbFactory().CreateDatabaseService();
        Assert.ThrowsAsync<InvalidOperationException>(() => svc.ExecuteQueryAsync("SELECT 1"));
    }

    // ── ReadTableAsync / WriteTableAsync ─────────────────────────────────────

    [Test]
    public async Task ReadTableAsync_KnownTable_ReturnsCorrectRowAndColumnCount()
    {
        await using var svc = new DuckDbFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync("CREATE TABLE products (id INTEGER PRIMARY KEY, name VARCHAR, price DOUBLE)");
        await svc.ExecuteNonQueryAsync("INSERT INTO products VALUES (1,'apple',0.5),(2,'banana',0.3),(3,'cherry',1.2)");

        DataTable dt = await svc.ReadTableAsync("products");

        Assert.That(dt.Rows.Count, Is.EqualTo(3));
        Assert.That(dt.Columns.Count, Is.EqualTo(3));
        Assert.That(dt.TableName, Is.EqualTo("products"));
    }

    [Test]
    public async Task WriteTableAsync_AddRow_PersistsInsert()
    {
        await using var svc = new DuckDbFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync("CREATE TABLE products (id INTEGER PRIMARY KEY, name VARCHAR, price DOUBLE)");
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
        await using var svc = new DuckDbFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync("CREATE TABLE products (id INTEGER PRIMARY KEY, name VARCHAR, price DOUBLE)");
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
        await using var svc = new DuckDbFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync("CREATE TABLE products (id INTEGER PRIMARY KEY, name VARCHAR, price DOUBLE)");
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
        await using var svc = new DuckDbFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);

        var dt = new DataTable("no_such_table_xyz");
        dt.Columns.Add("id", typeof(int));
        dt.Rows.Add(dt.NewRow());

        Assert.ThrowsAsync<DatabaseWriteException>(() => svc.WriteTableAsync(dt));
    }

    // ── Appender (WriteTableAsync inserts) ───────────────────────────────────

    [Test]
    public async Task WriteTableAsync_AddMultipleRows_AllPersistedViaAppender()
    {
        await using var svc = new DuckDbFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync("CREATE TABLE t (id INTEGER PRIMARY KEY, val VARCHAR)");

        DataTable dt = await svc.ReadTableAsync("t");
        for (int i = 1; i <= 500; i++)
        {
            var r = dt.NewRow(); r["id"] = i; r["val"] = $"item_{i}"; dt.Rows.Add(r);
        }
        await svc.WriteTableAsync(dt);

        var count = await svc.ExecuteScalarAsync("SELECT COUNT(*) FROM t");
        Assert.That(Convert.ToInt64(count), Is.EqualTo(500));
    }

    [Test]
    public async Task WriteTableAsync_AllSupportedColumnTypes_AppendedCorrectly()
    {
        await using var svc = new DuckDbFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync("""
            CREATE TABLE typed (
                id      INTEGER PRIMARY KEY,
                i32     INTEGER,
                i64     BIGINT,
                flt     FLOAT,
                dbl     DOUBLE,
                dec     DECIMAL(10,2),
                txt     VARCHAR,
                bl      BOOLEAN,
                dt      DATE
            )
            """);

        DataTable schema = await svc.ExecuteQueryAsync("SELECT * FROM typed WHERE 1=0");
        schema.TableName = "typed";

        var row = schema.NewRow();
        row["id"]  = 1;
        row["i32"] = (int)42;
        row["i64"] = (long)9_000_000_000L;
        row["flt"] = (float)1.5f;
        row["dbl"] = (double)3.14;
        row["dec"] = (decimal)99.99m;
        row["txt"] = "hello";
        row["bl"]  = true;
        row["dt"]  = new DateOnly(2024, 6, 15);
        schema.Rows.Add(row);

        await svc.WriteTableAsync(schema);

        DataTable result = await svc.ReadTableAsync("typed");
        Assert.That(result.Rows.Count, Is.EqualTo(1));
        var r0 = result.Rows[0];
        Assert.That(Convert.ToInt32(r0["i32"]),  Is.EqualTo(42));
        Assert.That(Convert.ToInt64(r0["i64"]),  Is.EqualTo(9_000_000_000L));
        Assert.That(Convert.ToDouble(r0["dbl"]), Is.EqualTo(3.14).Within(0.0001));
        Assert.That(Convert.ToString(r0["txt"]), Is.EqualTo("hello"));
        Assert.That(Convert.ToBoolean(r0["bl"]), Is.True);
    }

    [Test]
    public async Task WriteTableAsync_NullableColumn_AppendedAsNull()
    {
        await using var svc = new DuckDbFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync("CREATE TABLE nullable_t (id INTEGER PRIMARY KEY, val VARCHAR)");

        DataTable dt = await svc.ReadTableAsync("nullable_t");
        var row = dt.NewRow(); row["id"] = 1; row["val"] = DBNull.Value; dt.Rows.Add(row);
        await svc.WriteTableAsync(dt);

        DataTable result = await svc.ReadTableAsync("nullable_t");
        Assert.That(result.Rows.Count, Is.EqualTo(1));
        Assert.That(result.Rows[0]["val"], Is.EqualTo(DBNull.Value));
    }

    [Test]
    public async Task WriteTableAsync_AddInsideTransaction_FallsBackToInsertRow()
    {
        await using var svc = new DuckDbFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync("CREATE TABLE tx_t (id INTEGER PRIMARY KEY, name VARCHAR)");

        // Load an empty table to get a typed schema, then add rows while a transaction is active.
        DataTable dt = await svc.ReadTableAsync("tx_t");
        var row = dt.NewRow(); row["id"] = 1; row["name"] = "alice"; dt.Rows.Add(row);

        await svc.BeginTransactionAsync();
        await svc.WriteTableAsync(dt);   // must route through InsertRow, not AppendRows
        await svc.CommitAsync();

        DataTable result = await svc.ReadTableAsync("tx_t");
        Assert.That(result.Rows.Count, Is.EqualTo(1));
        Assert.That(result.Rows[0]["name"].ToString(), Is.EqualTo("alice"));
    }

    [Test]
    public async Task WriteTableAsync_AddInsideTransaction_RollbackRemovesRows()
    {
        await using var svc = new DuckDbFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync("CREATE TABLE tx_rb (id INTEGER PRIMARY KEY, name VARCHAR)");

        DataTable dt = await svc.ReadTableAsync("tx_rb");
        var row = dt.NewRow(); row["id"] = 1; row["name"] = "bob"; dt.Rows.Add(row);

        await svc.BeginTransactionAsync();
        await svc.WriteTableAsync(dt);
        await svc.RollbackAsync();

        DataTable result = await svc.ReadTableAsync("tx_rb");
        Assert.That(result.Rows.Count, Is.EqualTo(0));
    }

    // ── Transactions ─────────────────────────────────────────────────────────

    [Test]
    public async Task Transaction_Rollback_LeavesNoRows()
    {
        await using var svc = new DuckDbFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync("CREATE TABLE accts (id INTEGER PRIMARY KEY, bal DOUBLE)");

        await svc.BeginTransactionAsync();
        await svc.ExecuteNonQueryAsync("INSERT INTO accts VALUES (1, 100.0)");
        await svc.RollbackAsync();

        DataTable result = await svc.ExecuteQueryAsync("SELECT * FROM accts");
        Assert.That(result.Rows.Count, Is.EqualTo(0));
    }

    [Test]
    public async Task Transaction_Commit_PersistsRows()
    {
        await using var svc = new DuckDbFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync("CREATE TABLE accts (id INTEGER PRIMARY KEY, bal DOUBLE)");

        await svc.BeginTransactionAsync();
        await svc.ExecuteNonQueryAsync("INSERT INTO accts VALUES (1, 100.0)");
        await svc.CommitAsync();

        DataTable result = await svc.ExecuteQueryAsync("SELECT * FROM accts");
        Assert.That(result.Rows.Count, Is.EqualTo(1));
    }

    [Test]
    public async Task Transaction_BeginTwice_ThrowsInvalidOperationException()
    {
        await using var svc = new DuckDbFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);

        await svc.BeginTransactionAsync();
        Assert.ThrowsAsync<InvalidOperationException>(() => svc.BeginTransactionAsync());
    }

    [Test]
    public async Task Transaction_AbandonedOnDisposeAsync_IsRolledBack()
    {
        // Use a temp file so a second connection can verify the state after dispose.
        var dbPath = Path.Combine(Path.GetTempPath(), $"duckdb_tx_{Guid.NewGuid():N}.duckdb");
        var cs = $"Data Source={dbPath}";
        try
        {
            await using (var setup = new DuckDbFactory().CreateDatabaseService())
            {
                await setup.ConnectAsync(cs);
                await setup.ExecuteNonQueryAsync("CREATE TABLE accts (id INTEGER PRIMARY KEY, bal DOUBLE)");
            }

            await using (var svc = new DuckDbFactory().CreateDatabaseService())
            {
                await svc.ConnectAsync(cs);
                await svc.BeginTransactionAsync();
                await svc.ExecuteNonQueryAsync("INSERT INTO accts VALUES (1, 999.0)");
                // Dispose without commit — triggers RollbackAsync.
            }

            await using var verify = new DuckDbFactory().CreateDatabaseService();
            await verify.ConnectAsync(cs);
            DataTable result = await verify.ExecuteQueryAsync("SELECT * FROM accts WHERE id = 1");
            Assert.That(result.Rows.Count, Is.EqualTo(0));
        }
        finally
        {
            foreach (var f in Directory.GetFiles(Path.GetTempPath(), $"{Path.GetFileNameWithoutExtension(dbPath)}*"))
                File.Delete(f);
        }
    }
}
