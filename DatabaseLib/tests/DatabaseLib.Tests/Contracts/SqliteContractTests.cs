using NUnit.Framework;

namespace DatabaseLib.Tests.Contracts;

[TestFixture]
public class SqliteContractTests : IDatabaseServiceContractTests
{
    private string _dbPath = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"contract_sqlite_{Guid.NewGuid():N}.sqlite");
    }

    [TearDown]
    public void TearDown()
    {
        if (File.Exists(_dbPath)) File.Delete(_dbPath);
    }

    protected override IDatabaseFactory CreateFactory() => new SqliteFactory();

    protected override string BadConnectionString =>
        @"Data Source=Z:\nonexistent\path\that\will\fail\db.sqlite;Version=3;";

    protected override string ValidConnectionString =>
        $"Data Source={_dbPath};Version=3;";

    // ── LoadExtensionAsync ───────────────────────────────────────────────────

    [Test]
    public void LoadExtensionAsync_BeforeConnect_ThrowsInvalidOperationException()
    {
        var svc = (SqliteService)CreateFactory().CreateDatabaseService();
        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            () => svc.LoadExtensionAsync("any"),
            "LoadExtensionAsync before ConnectAsync must throw InvalidOperationException.");
        Assert.That(ex!.Message, Does.Contain("Connection is not open"));
    }
}
