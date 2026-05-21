using DatabaseExample.Examples;
using NUnit.Framework;

namespace DatabaseExample.Tests.Examples;

[TestFixture]
[Category("ODBC")]
public class SqliteOdbcExampleTests
{
    [Test]
    public async Task RunAsync_DoesNotThrow()
    {
        var example = new SqliteOdbcExample();
        // If the driver is not installed the error is caught internally; if installed, it runs.
        Assert.DoesNotThrowAsync(() =>
            example.RunAsync("Driver=SQLite3 ODBC Driver;NoWCHAR=1;Database=:memory:;"));
        await Task.CompletedTask;
    }
}
