using System.Data;
using NUnit.Framework;

namespace DatabaseLib.Tests.Integration;

/// <summary>
/// Validates that every code example in quickstart.md compiles and runs correctly.
/// One test per numbered quickstart section.
/// </summary>
[TestFixture]
[Category("Integration")]
public class QuickstartValidationTests
{
    // ── Section 3: Connect and query (basic) ────────────────────────────────

    [Test]
    public async Task Quickstart_Section3_ConnectAndQuery()
    {
        IDatabaseFactory factory = new SqliteFactory();

        await using IDatabaseService db = factory.CreateDatabaseService();
        await db.ConnectAsync("Data Source=:memory:;Version=3;");

        await db.ExecuteNonQueryAsync(
            "CREATE TABLE customers (id INTEGER, name TEXT, age INTEGER)");
        await db.ExecuteNonQueryAsync(
            "INSERT INTO customers VALUES (1,'Alice',35),(2,'Bob',25),(3,'Carol',40)");

        DataTable results = await db.ExecuteQueryAsync(
            "SELECT id, name, age FROM customers WHERE age > @minAge",
            new Dictionary<string, object?> { ["@minAge"] = 30 });

        Assert.That(results.Rows.Count, Is.EqualTo(2));
        Assert.That(results.Columns["id"],   Is.Not.Null);
        Assert.That(results.Columns["name"], Is.Not.Null);
        Assert.That(results.Columns["age"],  Is.Not.Null);
    }

    // ── Section 4: Read and write a full table ───────────────────────────────

    [Test]
    public async Task Quickstart_Section4_ReadWriteTable()
    {
        IDatabaseFactory factory = new SqliteFactory();
        string connectionString = "Data Source=:memory:;Version=3;";

        await using IDatabaseService db = factory.CreateDatabaseService();
        await db.ConnectAsync(connectionString);

        await db.ExecuteNonQueryAsync(
            "CREATE TABLE orders (id INTEGER PRIMARY KEY, customer_id INTEGER, total REAL)");
        await db.ExecuteNonQueryAsync(
            "INSERT INTO orders VALUES (1,10,50.00),(2,11,75.00),(3,12,100.00)");

        DataTable orders = await db.ReadTableAsync("orders");

        Assert.That(orders.Rows.Count, Is.EqualTo(3));

        DataRow newRow = orders.NewRow();
        newRow["id"]          = 4;
        newRow["customer_id"] = 42;
        newRow["total"]       = 99.99;
        orders.Rows.Add(newRow);

        orders.Rows[0]["total"] = 150.00;
        orders.Rows[1].Delete();

        await db.WriteTableAsync(orders);

        DataTable after = await db.ExecuteQueryAsync("SELECT COUNT(*) AS cnt FROM orders");
        Assert.That(Convert.ToInt64(after.Rows[0]["cnt"]), Is.EqualTo(3)); // 3 original - 1 delete + 1 insert
    }

    // ── Section 5: Transactions ──────────────────────────────────────────────

    [Test]
    public async Task Quickstart_Section5_Transactions()
    {
        IDatabaseFactory factory = new SqliteFactory();
        string connectionString = "Data Source=:memory:;Version=3;";

        await using IDatabaseService db = factory.CreateDatabaseService();
        await db.ConnectAsync(connectionString);
        await db.ExecuteNonQueryAsync(
            "CREATE TABLE accounts (owner TEXT, balance REAL)");
        await db.ExecuteNonQueryAsync(
            "INSERT INTO accounts VALUES ('Bob', 1000.00)");

        await db.BeginTransactionAsync();
        try
        {
            await db.ExecuteNonQueryAsync(
                "INSERT INTO accounts (owner, balance) VALUES (@owner, @balance)",
                new Dictionary<string, object?> { ["@owner"] = "Alice", ["@balance"] = 500.00 });
            await db.ExecuteNonQueryAsync(
                "UPDATE accounts SET balance = balance - @amount WHERE owner = @owner",
                new Dictionary<string, object?> { ["@amount"] = 100.00, ["@owner"] = "Bob" });
            await db.CommitAsync();
        }
        catch
        {
            await db.RollbackAsync();
            throw;
        }

        DataTable result = await db.ExecuteQueryAsync(
            "SELECT balance FROM accounts WHERE owner = 'Bob'");
        Assert.That(Convert.ToDouble(result.Rows[0]["balance"]), Is.EqualTo(900.00));
    }

    // ── Section 6: Switch backends ───────────────────────────────────────────

    [Test]
    public async Task Quickstart_Section6_BackendSwitch_SQLite()
    {
        IDatabaseFactory factory = new SqliteFactory();

        await using IDatabaseService db = factory.CreateDatabaseService();
        await db.ConnectAsync("Data Source=:memory:;Version=3;");
        await db.ExecuteNonQueryAsync("CREATE TABLE products (id INTEGER, name TEXT)");
        await db.ExecuteNonQueryAsync("INSERT INTO products VALUES (1,'Widget')");

        DataTable result = await db.ExecuteQueryAsync("SELECT * FROM products");
        Assert.That(result.Rows.Count, Is.EqualTo(1));
    }

    [Test]
    public async Task Quickstart_Section6_BackendSwitch_DuckDB()
    {
        IDatabaseFactory factory = new DuckDbFactory();

        await using IDatabaseService db = factory.CreateDatabaseService();
        await db.ConnectAsync("Data Source=:memory:");
        await db.ExecuteNonQueryAsync("CREATE TABLE products (id INTEGER, name TEXT)");
        await db.ExecuteNonQueryAsync("INSERT INTO products VALUES (1,'Widget')");

        DataTable result = await db.ExecuteQueryAsync("SELECT * FROM products");
        Assert.That(result.Rows.Count, Is.EqualTo(1));
    }

    // ── Section 8: Error handling ────────────────────────────────────────────

    [Test]
    public async Task Quickstart_Section8_ErrorHandling_ConnectionException()
    {
        IDatabaseFactory factory = new SqliteFactory();
        await using IDatabaseService db = factory.CreateDatabaseService();

        var ex = Assert.ThrowsAsync<DatabaseConnectionException>(
            () => db.ConnectAsync(@"Data Source=Z:\nonexistent\bad.sqlite;Version=3;"));

        Assert.That(ex, Is.Not.Null);
        Assert.That(ex!.Message, Does.Contain("->"));
        Assert.That(ex.DatabaseType, Is.EqualTo("SQLite"));
    }
}
