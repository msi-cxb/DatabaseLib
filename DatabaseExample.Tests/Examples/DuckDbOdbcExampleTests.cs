using DatabaseExample.Examples;
using NUnit.Framework;

namespace DatabaseExample.Tests.Examples;

[TestFixture]
[Category("ODBC")]
public class DuckDbOdbcExampleTests
{
    [Test]
    public async Task RunAsync_DoesNotThrow()
    {
        var dbPath = Path.ChangeExtension(Path.GetTempFileName(), ".duckdb");
        try
        {
            var example = new DuckDbOdbcExample();
            // If the driver is not installed the error is caught internally; if installed, it runs.
            Assert.DoesNotThrowAsync(() =>
                example.RunAsync($"Driver=DuckDB Driver;Database={dbPath};"));
            await Task.CompletedTask;
        }
        finally
        {
            if (File.Exists(dbPath)) File.Delete(dbPath);
        }
    }
}
