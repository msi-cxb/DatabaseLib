using System.Data;
using NUnit.Framework;

namespace DatabaseLib.Tests.Integration;

[TestFixture]
[Category("Integration")]
public class PostgreSqlIntegrationTests
{
    private string _connectionString = string.Empty;
    private string _tablePrefix = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _connectionString = Environment.GetEnvironmentVariable("POSTGRES_CONN_STR")
            ?? "Host=localhost;Port=5432;Database=testdb;Username=postgres;Password=test;";
        _tablePrefix = $"t_{Guid.NewGuid():N}"[..16];
    }

    // ── Connection ───────────────────────────────────────────────────────────

    [Test]
    public async Task ConnectAsync_ValidConnectionString_Succeeds()
    {
        await using var svc = new PostgreSqlFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        Assert.That(svc.IsOpen(), Is.True);
    }

    [Test]
    public async Task ConnectAsync_BadConnectionString_ThrowsDatabaseConnectionException()
    {
        await using var svc = new PostgreSqlFactory().CreateDatabaseService();
        var bad = "Host=127.0.0.1;Port=9;Database=no;Username=no;Password=no;Timeout=1;Command Timeout=1;";
        Assert.ThrowsAsync<DatabaseConnectionException>(() => svc.ConnectAsync(bad));
    }

    // ── DatabaseType ─────────────────────────────────────────────────────────

    [Test]
    public void DatabaseType_ReturnsPostgreSQL()
    {
        var svc = new PostgreSqlFactory().CreateDatabaseService();
        Assert.That(svc.DatabaseType, Is.EqualTo("PostgreSQL"));
    }

    // ── ExecuteQueryAsync ────────────────────────────────────────────────────

    [Test]
    public async Task ExecuteQueryAsync_SelectOne_ReturnsOneRowOneColumn()
    {
        await using var svc = new PostgreSqlFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);

        DataTable result = await svc.ExecuteQueryAsync("SELECT 1 AS v");

        Assert.That(result.Rows.Count, Is.EqualTo(1));
        Assert.That(result.Columns["v"], Is.Not.Null);
    }

    [Test]
    public async Task ExecuteQueryAsync_WithParameter_ReturnsFilteredRows()
    {
        var tbl = _tablePrefix;
        await using var svc = new PostgreSqlFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);

        await svc.ExecuteNonQueryAsync($"CREATE TABLE {tbl} (id INT, name TEXT)");
        try
        {
            await svc.ExecuteNonQueryAsync($"INSERT INTO {tbl} VALUES (1,'a'),(2,'b'),(3,'c')");

            DataTable result = await svc.ExecuteQueryAsync(
                $"SELECT * FROM {tbl} WHERE id > @minId",
                new Dictionary<string, object?> { ["@minId"] = 1 });

            Assert.That(result.Rows.Count, Is.EqualTo(2));
        }
        finally
        {
            await svc.ExecuteNonQueryAsync($"DROP TABLE IF EXISTS {tbl}");
        }
    }

    [Test]
    public async Task ExecuteQueryAsync_EmptyResult_ReturnsEmptyDataTableWithSchema()
    {
        var tbl = _tablePrefix + "e";
        await using var svc = new PostgreSqlFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);

        await svc.ExecuteNonQueryAsync($"CREATE TABLE {tbl} (id INT, val TEXT)");
        try
        {
            DataTable result = await svc.ExecuteQueryAsync($"SELECT * FROM {tbl} WHERE 1=0");
            Assert.That(result.Rows.Count, Is.EqualTo(0));
            Assert.That(result.Columns.Count, Is.EqualTo(2));
        }
        finally
        {
            await svc.ExecuteNonQueryAsync($"DROP TABLE IF EXISTS {tbl}");
        }
    }

    // ── Pre-connect guards ───────────────────────────────────────────────────

    [Test]
    public void ExecuteQueryAsync_BeforeConnect_ThrowsInvalidOperationException()
    {
        var svc = new PostgreSqlFactory().CreateDatabaseService();
        Assert.ThrowsAsync<InvalidOperationException>(() => svc.ExecuteQueryAsync("SELECT 1"));
    }

    // ── ReadTableAsync / WriteTableAsync ─────────────────────────────────────

    [Test]
    public async Task ReadTableAsync_KnownTable_ReturnsCorrectRowAndColumnCount()
    {
        var tbl = _tablePrefix + "r";
        await using var svc = new PostgreSqlFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync($"CREATE TABLE {tbl} (id INT PRIMARY KEY, name TEXT, price DOUBLE PRECISION)");
        try
        {
            await svc.ExecuteNonQueryAsync($"INSERT INTO {tbl} VALUES (1,'apple',0.5),(2,'banana',0.3),(3,'cherry',1.2)");
            DataTable dt = await svc.ReadTableAsync(tbl);
            Assert.That(dt.Rows.Count, Is.EqualTo(3));
            Assert.That(dt.Columns.Count, Is.EqualTo(3));
            Assert.That(dt.TableName, Is.EqualTo(tbl));
        }
        finally { await svc.ExecuteNonQueryAsync($"DROP TABLE IF EXISTS {tbl}"); }
    }

    [Test]
    public async Task WriteTableAsync_AddRow_PersistsInsert()
    {
        var tbl = _tablePrefix + "i";
        await using var svc = new PostgreSqlFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync($"CREATE TABLE {tbl} (id INT PRIMARY KEY, name TEXT)");
        try
        {
            await svc.ExecuteNonQueryAsync($"INSERT INTO {tbl} VALUES (1,'apple')");
            DataTable dt = await svc.ReadTableAsync(tbl);
            DataRow newRow = dt.NewRow();
            newRow["id"] = 2; newRow["name"] = "banana";
            dt.Rows.Add(newRow);
            await svc.WriteTableAsync(dt);

            DataTable result = await svc.ReadTableAsync(tbl);
            Assert.That(result.Rows.Count, Is.EqualTo(2));
        }
        finally { await svc.ExecuteNonQueryAsync($"DROP TABLE IF EXISTS {tbl}"); }
    }

    [Test]
    public async Task WriteTableAsync_ModifyRow_PersistsUpdate()
    {
        var tbl = _tablePrefix + "u";
        await using var svc = new PostgreSqlFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync($"CREATE TABLE {tbl} (id INT PRIMARY KEY, name TEXT)");
        try
        {
            await svc.ExecuteNonQueryAsync($"INSERT INTO {tbl} VALUES (1,'apple')");
            DataTable dt = await svc.ReadTableAsync(tbl);
            dt.Rows[0]["name"] = "updated";
            await svc.WriteTableAsync(dt);

            DataTable result = await svc.ReadTableAsync(tbl);
            Assert.That(result.Rows[0]["name"].ToString(), Is.EqualTo("updated"));
        }
        finally { await svc.ExecuteNonQueryAsync($"DROP TABLE IF EXISTS {tbl}"); }
    }

    [Test]
    public async Task WriteTableAsync_DeleteRow_PersistsDeletion()
    {
        var tbl = _tablePrefix + "d";
        await using var svc = new PostgreSqlFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync($"CREATE TABLE {tbl} (id INT PRIMARY KEY, name TEXT)");
        try
        {
            await svc.ExecuteNonQueryAsync($"INSERT INTO {tbl} VALUES (1,'apple'),(2,'banana')");
            DataTable dt = await svc.ReadTableAsync(tbl);
            dt.Rows[0].Delete();
            await svc.WriteTableAsync(dt);

            DataTable result = await svc.ReadTableAsync(tbl);
            Assert.That(result.Rows.Count, Is.EqualTo(1));
        }
        finally { await svc.ExecuteNonQueryAsync($"DROP TABLE IF EXISTS {tbl}"); }
    }

    [Test]
    public async Task WriteTableAsync_NonExistentTable_ThrowsDatabaseWriteException()
    {
        await using var svc = new PostgreSqlFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);

        var dt = new DataTable("no_such_table_xyz");
        dt.Columns.Add("id", typeof(int));
        dt.Rows.Add(dt.NewRow());

        Assert.ThrowsAsync<DatabaseWriteException>(() => svc.WriteTableAsync(dt));
    }

    // ── Binary COPY (WriteTableAsync inserts) ────────────────────────────────

    [Test]
    public async Task WriteTableAsync_AddMultipleRows_AllPersistedViaCopy()
    {
        var tbl = _tablePrefix + "cp";
        await using var svc = new PostgreSqlFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync($"CREATE TABLE {tbl} (id INT PRIMARY KEY, val TEXT)");
        try
        {
            DataTable dt = await svc.ReadTableAsync(tbl);
            for (int i = 1; i <= 500; i++)
            {
                var r = dt.NewRow(); r["id"] = i; r["val"] = $"item_{i}"; dt.Rows.Add(r);
            }
            await svc.WriteTableAsync(dt);

            var count = await svc.ExecuteScalarAsync($"SELECT COUNT(*) FROM {tbl}");
            Assert.That(Convert.ToInt64(count), Is.EqualTo(500));
        }
        finally { await svc.ExecuteNonQueryAsync($"DROP TABLE IF EXISTS {tbl}"); }
    }

    [Test]
    public async Task WriteTableAsync_AllSupportedColumnTypes_CopiedCorrectly()
    {
        var tbl = _tablePrefix + "ty";
        await using var svc = new PostgreSqlFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync($"""
            CREATE TABLE {tbl} (
                id   INT PRIMARY KEY,
                i32  INT,
                i64  BIGINT,
                dbl  DOUBLE PRECISION,
                txt  TEXT,
                bl   BOOLEAN,
                dt   DATE
            )
            """);
        try
        {
            DataTable schema = await svc.ExecuteQueryAsync($"SELECT * FROM {tbl} WHERE 1=0");
            schema.TableName = tbl;

            var row = schema.NewRow();
            row["id"]  = 1;
            row["i32"] = (int)42;
            row["i64"] = (long)9_000_000_000L;
            row["dbl"] = (double)3.14;
            row["txt"] = "hello";
            row["bl"]  = true;
            row["dt"]  = new DateTime(2024, 6, 15); // Npgsql maps DATE → DateTime in DataTable
            schema.Rows.Add(row);

            await svc.WriteTableAsync(schema);

            DataTable result = await svc.ReadTableAsync(tbl);
            Assert.That(result.Rows.Count, Is.EqualTo(1));
            var r0 = result.Rows[0];
            Assert.That(Convert.ToInt32(r0["i32"]),  Is.EqualTo(42));
            Assert.That(Convert.ToInt64(r0["i64"]),  Is.EqualTo(9_000_000_000L));
            Assert.That(Convert.ToDouble(r0["dbl"]), Is.EqualTo(3.14).Within(0.0001));
            Assert.That(Convert.ToString(r0["txt"]), Is.EqualTo("hello"));
            Assert.That(Convert.ToBoolean(r0["bl"]), Is.True);
        }
        finally { await svc.ExecuteNonQueryAsync($"DROP TABLE IF EXISTS {tbl}"); }
    }

    [Test]
    public async Task WriteTableAsync_NullableColumn_CopiedAsNull()
    {
        var tbl = _tablePrefix + "nl";
        await using var svc = new PostgreSqlFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync($"CREATE TABLE {tbl} (id INT PRIMARY KEY, val TEXT)");
        try
        {
            DataTable dt = await svc.ReadTableAsync(tbl);
            var row = dt.NewRow(); row["id"] = 1; row["val"] = DBNull.Value; dt.Rows.Add(row);
            await svc.WriteTableAsync(dt);

            DataTable result = await svc.ReadTableAsync(tbl);
            Assert.That(result.Rows.Count, Is.EqualTo(1));
            Assert.That(result.Rows[0]["val"], Is.EqualTo(DBNull.Value));
        }
        finally { await svc.ExecuteNonQueryAsync($"DROP TABLE IF EXISTS {tbl}"); }
    }

    [Test]
    public async Task WriteTableAsync_AddInsideTransaction_CommitPersists()
    {
        var tbl = _tablePrefix + "tc";
        await using var svc = new PostgreSqlFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync($"CREATE TABLE {tbl} (id INT PRIMARY KEY, name TEXT)");
        try
        {
            // COPY participates in PostgreSQL transactions (unlike DuckDB's appender).
            DataTable dt = await svc.ReadTableAsync(tbl);
            var row = dt.NewRow(); row["id"] = 1; row["name"] = "alice"; dt.Rows.Add(row);

            await svc.BeginTransactionAsync();
            await svc.WriteTableAsync(dt);
            await svc.CommitAsync();

            DataTable result = await svc.ReadTableAsync(tbl);
            Assert.That(result.Rows.Count, Is.EqualTo(1));
            Assert.That(result.Rows[0]["name"].ToString(), Is.EqualTo("alice"));
        }
        finally { await svc.ExecuteNonQueryAsync($"DROP TABLE IF EXISTS {tbl}"); }
    }

    [Test]
    public async Task WriteTableAsync_AddInsideTransaction_RollbackRemovesRows()
    {
        var tbl = _tablePrefix + "tr";
        await using var svc = new PostgreSqlFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync($"CREATE TABLE {tbl} (id INT PRIMARY KEY, name TEXT)");
        try
        {
            DataTable dt = await svc.ReadTableAsync(tbl);
            var row = dt.NewRow(); row["id"] = 1; row["name"] = "bob"; dt.Rows.Add(row);

            await svc.BeginTransactionAsync();
            await svc.WriteTableAsync(dt);
            await svc.RollbackAsync();

            DataTable result = await svc.ReadTableAsync(tbl);
            Assert.That(result.Rows.Count, Is.EqualTo(0));
        }
        finally { await svc.ExecuteNonQueryAsync($"DROP TABLE IF EXISTS {tbl}"); }
    }

    // ── Transactions ─────────────────────────────────────────────────────────

    [Test]
    public async Task Transaction_Rollback_LeavesNoRows()
    {
        var tbl = _tablePrefix + "tx1";
        await using var svc = new PostgreSqlFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync($"CREATE TABLE {tbl} (id INT PRIMARY KEY, bal DOUBLE PRECISION)");
        try
        {
            await svc.BeginTransactionAsync();
            await svc.ExecuteNonQueryAsync($"INSERT INTO {tbl} VALUES (1, 100.0)");
            await svc.RollbackAsync();

            DataTable result = await svc.ExecuteQueryAsync($"SELECT * FROM {tbl}");
            Assert.That(result.Rows.Count, Is.EqualTo(0));
        }
        finally { await svc.ExecuteNonQueryAsync($"DROP TABLE IF EXISTS {tbl}"); }
    }

    [Test]
    public async Task Transaction_Commit_PersistsRows()
    {
        var tbl = _tablePrefix + "tx2";
        await using var svc = new PostgreSqlFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);
        await svc.ExecuteNonQueryAsync($"CREATE TABLE {tbl} (id INT PRIMARY KEY, bal DOUBLE PRECISION)");
        try
        {
            await svc.BeginTransactionAsync();
            await svc.ExecuteNonQueryAsync($"INSERT INTO {tbl} VALUES (1, 100.0)");
            await svc.CommitAsync();

            DataTable result = await svc.ExecuteQueryAsync($"SELECT * FROM {tbl}");
            Assert.That(result.Rows.Count, Is.EqualTo(1));
        }
        finally { await svc.ExecuteNonQueryAsync($"DROP TABLE IF EXISTS {tbl}"); }
    }

    [Test]
    public async Task Transaction_BeginTwice_ThrowsInvalidOperationException()
    {
        await using var svc = new PostgreSqlFactory().CreateDatabaseService();
        await svc.ConnectAsync(_connectionString);

        await svc.BeginTransactionAsync();
        Assert.ThrowsAsync<InvalidOperationException>(() => svc.BeginTransactionAsync());
    }

    [Test]
    public async Task Transaction_AbandonedOnDisposeAsync_IsRolledBack()
    {
        var tbl = _tablePrefix + "tx3";
        await using var setup = new PostgreSqlFactory().CreateDatabaseService();
        await setup.ConnectAsync(_connectionString);
        await setup.ExecuteNonQueryAsync($"CREATE TABLE {tbl} (id INT PRIMARY KEY, bal DOUBLE PRECISION)");

        try
        {
            await using var svc = new PostgreSqlFactory().CreateDatabaseService();
            await svc.ConnectAsync(_connectionString);
            await svc.BeginTransactionAsync();
            await svc.ExecuteNonQueryAsync($"INSERT INTO {tbl} VALUES (1, 999.0)");
            // Dispose without commit — triggers RollbackAsync.
            await svc.DisposeAsync();

            await using var verify = new PostgreSqlFactory().CreateDatabaseService();
            await verify.ConnectAsync(_connectionString);
            DataTable result = await verify.ExecuteQueryAsync($"SELECT * FROM {tbl} WHERE id = 1");
            Assert.That(result.Rows.Count, Is.EqualTo(0));
        }
        finally { await setup.ExecuteNonQueryAsync($"DROP TABLE IF EXISTS {tbl}"); }
    }
}
