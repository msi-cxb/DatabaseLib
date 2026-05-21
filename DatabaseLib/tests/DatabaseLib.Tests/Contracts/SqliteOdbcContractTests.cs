using NUnit.Framework;

namespace DatabaseLib.Tests.Contracts;

[TestFixture]
[Category("ODBC")]
public class SqliteOdbcContractTests : IDatabaseServiceContractTests
{
    private string _dbPath = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"contract_odbc_sqlite_{Guid.NewGuid():N}.sqlite");
    }

    [TearDown]
    public void TearDown()
    {
        if (File.Exists(_dbPath)) File.Delete(_dbPath);
    }

    protected override IDatabaseFactory CreateFactory() => new SqliteOdbcFactory();

    protected override string BadConnectionString =>
        "Driver=NonExistentOdbcDriverXYZ;Database=test;";

    protected override string ValidConnectionString =>
        $"Driver=SQLite3 ODBC Driver;NoWCHAR=1;Database={_dbPath};";
}
