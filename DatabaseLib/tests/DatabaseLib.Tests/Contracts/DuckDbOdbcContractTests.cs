using NUnit.Framework;

namespace DatabaseLib.Tests.Contracts;

[TestFixture]
[Category("ODBC")]
public class DuckDbOdbcContractTests : IDatabaseServiceContractTests
{
    private string _dbPath = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"contract_odbc_duckdb_{Guid.NewGuid():N}.duckdb");
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var f in Directory.GetFiles(Path.GetTempPath(), $"{Path.GetFileNameWithoutExtension(_dbPath)}*"))
            try { File.Delete(f); } catch { /* best-effort */ }
    }

    protected override IDatabaseFactory CreateFactory() => new DuckDbOdbcFactory();

    protected override string BadConnectionString =>
        "Driver=NonExistentOdbcDriverXYZ;Database=test;";

    protected override string ValidConnectionString =>
        $"Driver=DuckDB Driver;Database={_dbPath};";
}
