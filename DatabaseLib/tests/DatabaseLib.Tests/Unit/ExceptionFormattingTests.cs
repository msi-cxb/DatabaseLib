using NUnit.Framework;

namespace DatabaseLib.Tests.Unit;

[TestFixture]
public class ExceptionFormattingTests
{
    private const string DbType = "TestDB";
    private const string ExpectedPattern = "[TestDB] → something went wrong → check your config";

    [Test]
    public void DatabaseLibException_MessageFollowsFormat()
    {
        var ex = new DatabaseLibException(DbType, ExpectedPattern);
        Assert.That(ex.Message, Does.StartWith($"[{DbType}] →"));
        Assert.That(ex.Message, Does.Contain(" → "));
        Assert.That(ex.DatabaseType, Is.EqualTo(DbType));
    }

    [Test]
    public void DatabaseConnectionException_MessageFollowsFormat()
    {
        var msg = "[SQLite] → Cannot open file /no/such/path.db → Verify the file path exists and is accessible.";
        var inner = new Exception("file not found");
        var ex = new DatabaseConnectionException("SQLite", msg, inner);

        Assert.That(ex.Message, Does.StartWith("[SQLite] →"));
        Assert.That(ex.Message, Does.Contain(" → "));
        Assert.That(ex.DatabaseType, Is.EqualTo("SQLite"));
        Assert.That(ex.InnerException, Is.SameAs(inner));
    }

    [Test]
    public void DatabaseQueryException_MessageFollowsFormat()
    {
        var msg = "[PostgreSQL] → Relation 'orders' does not exist → Confirm the table exists in the database.";
        var ex = new DatabaseQueryException("PostgreSQL", msg);

        Assert.That(ex.Message, Does.StartWith("[PostgreSQL] →"));
        Assert.That(ex.Message, Does.Contain(" → "));
        Assert.That(ex.DatabaseType, Is.EqualTo("PostgreSQL"));
    }

    [Test]
    public void DatabaseWriteException_MessageFollowsFormat()
    {
        var msg = "[DuckDB] → Failed to update table 'sales' → Ensure the table exists and columns match.";
        var ex = new DatabaseWriteException("DuckDB", msg);

        Assert.That(ex.Message, Does.StartWith("[DuckDB] →"));
        Assert.That(ex.Message, Does.Contain(" → "));
        Assert.That(ex.DatabaseType, Is.EqualTo("DuckDB"));
    }

    [Test]
    public void AllExceptionTypes_InheritFromDatabaseLibException()
    {
        var conn = new DatabaseConnectionException("X", "[X] → a → b");
        var query = new DatabaseQueryException("X", "[X] → a → b");
        var write = new DatabaseWriteException("X", "[X] → a → b");

        Assert.That(conn, Is.InstanceOf<DatabaseLibException>());
        Assert.That(query, Is.InstanceOf<DatabaseLibException>());
        Assert.That(write, Is.InstanceOf<DatabaseLibException>());
    }

    [Test]
    public void ExceptionMessage_ContainsThreeSegmentsWithArrow()
    {
        var msg = "[SQLite] → Table 'foo' not found → Check the table name.";
        var ex = new DatabaseLibException("SQLite", msg);
        var segments = ex.Message.Split(" → ");
        Assert.That(segments.Length, Is.EqualTo(3), "Message must have exactly 3 segments separated by ' → '");
    }
}
