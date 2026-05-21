using DatabaseExample.Examples;
using NUnit.Framework;

namespace DatabaseExample.Tests.Examples;

/// <summary>
/// Verifies that file-based backends leave their database files on disk after the example runs.
/// </summary>
[TestFixture]
[Category("Integration")]
public class FilePersistenceTests
{
    private string? _tempSqlite;
    private string? _tempDuckDb;

    [SetUp]
    public void SetUp()
    {
        _tempSqlite = Path.Combine(Path.GetTempPath(), $"test_{Guid.NewGuid():N}.sqlite");
        _tempDuckDb = Path.Combine(Path.GetTempPath(), $"test_{Guid.NewGuid():N}.duckdb");
    }

    [TearDown]
    public void TearDown()
    {
        if (_tempSqlite is not null && File.Exists(_tempSqlite)) File.Delete(_tempSqlite);
        if (_tempDuckDb is not null && File.Exists(_tempDuckDb)) File.Delete(_tempDuckDb);
    }

    [Test]
    public async Task SqliteExample_FileBasedConnection_FileExistsAfterRun()
    {
        var connStr = $"Data Source={_tempSqlite};Version=3;";
        await new SqliteExample().RunAsync(connStr);

        Assert.That(File.Exists(_tempSqlite), Is.True, "SQLite database file should persist after run");
        Assert.That(new FileInfo(_tempSqlite!).Length, Is.GreaterThan(0), "SQLite file should be non-empty");
    }

    [Test]
    public async Task DuckDbExample_FileBasedConnection_FileExistsAfterRun()
    {
        var connStr = $"Data Source={_tempDuckDb}";
        await new DuckDbExample().RunAsync(connStr);

        Assert.That(File.Exists(_tempDuckDb), Is.True, "DuckDB database file should persist after run");
        Assert.That(new FileInfo(_tempDuckDb!).Length, Is.GreaterThan(0), "DuckDB file should be non-empty");
    }
}
