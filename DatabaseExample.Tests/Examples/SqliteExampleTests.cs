using DatabaseExample.Examples;
using NUnit.Framework;

namespace DatabaseExample.Tests.Examples;

[TestFixture]
[Category("Integration")]
public class SqliteExampleTests
{
    [Test]
    public async Task RunAsync_InMemory_CompletesWithoutException()
    {
        var example = new SqliteExample();
        Assert.DoesNotThrowAsync(() =>
            example.RunAsync("Data Source=:memory:;Version=3;"));
        await Task.CompletedTask;
    }

    [Test]
    public async Task RunAsync_BadConnectionString_DoesNotThrow()
    {
        var example = new SqliteExample();
        // Bad path on Windows — should be caught internally.
        Assert.DoesNotThrowAsync(() =>
            example.RunAsync(@"Data Source=Z:\nonexistent\bad.sqlite;Version=3;"));
        await Task.CompletedTask;
    }
}
