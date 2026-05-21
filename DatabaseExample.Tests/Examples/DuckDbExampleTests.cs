using DatabaseExample.Examples;
using NUnit.Framework;

namespace DatabaseExample.Tests.Examples;

[TestFixture]
[Category("Integration")]
public class DuckDbExampleTests
{
    [Test]
    public async Task RunAsync_InMemory_CompletesWithoutException()
    {
        var example = new DuckDbExample();
        Assert.DoesNotThrowAsync(() =>
            example.RunAsync("Data Source=:memory:"));
        await Task.CompletedTask;
    }
}
