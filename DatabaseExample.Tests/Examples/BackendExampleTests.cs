using DatabaseLib;
using DatabaseExample.Examples;
using NUnit.Framework;

namespace DatabaseExample.Tests.Examples;

[TestFixture]
[Category("Integration")]
public class BackendExampleTests
{
    [Test]
    public async Task RunAsync_SqliteInMemory_InsertsThreeRows()
    {
        await using var svc = new SqliteFactory().CreateDatabaseService();
        await svc.ConnectAsync("Data Source=:memory:;Version=3;");

        await BackendExample.RunAsync(svc, "test");

        var count = await svc.ExecuteScalarAsync("SELECT COUNT(*) FROM products");
        Assert.That(Convert.ToInt64(count), Is.EqualTo(3));
    }
}
