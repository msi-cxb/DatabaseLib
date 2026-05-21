using DatabaseExample.Examples;
using NUnit.Framework;

namespace DatabaseExample.Tests.Examples;

[TestFixture]
[Category("Integration")]
public class PostgreSqlExampleTests
{
    [Test]
    public async Task RunAsync_UnavailableServer_DoesNotThrow()
    {
        var example = new PostgreSqlExample();
        // Pass a deliberately unreachable connection string; error must be caught internally.
        Assert.DoesNotThrowAsync(() =>
            example.RunAsync("Host=127.0.0.1;Port=19999;Database=x;Username=x;Password=x;"));
        await Task.CompletedTask;
    }
}
