using DatabaseLib.Tests.TestExtensions;

namespace DatabaseLib.Tests.Integration;

[TestFixture]
[Category("Integration")]
public class SqliteExtensionTests
{
    private const string InMemoryCs = "Data Source=:memory:;Version=3;";

    // ── US1: Security invariant ───────────────────────────────────────────────

    [Test]
    public async Task LoadExtensionAsync_AfterFailedLoad_ExtensionLoadingDisabled()
    {
        await using var svc = new SqliteFactory().CreateDatabaseService();
        await svc.ConnectAsync(InMemoryCs);
        var sqliteSvc = (SqliteService)svc;

        Assert.ThrowsAsync<DatabaseExtensionException>(
            () => sqliteSvc.LoadExtensionAsync(@"C:\nonexistent_xyz\fake_xyz.dll"));

        var ex = Assert.ThrowsAsync<DatabaseQueryException>(
            () => svc.ExecuteScalarAsync("SELECT load_extension('anything')"));
        Assert.That(ex!.Message,
            Does.Contain("not authorized").IgnoreCase
                .Or.Contain("disabled").IgnoreCase);
    }

    // ── US2: Self-contained extension-loading coverage ────────────────────────

    [Test]
    public async Task LoadExtensionAsync_TestLib_FunctionAvailable()
    {
        string testLibPath = TestExtensionFixture.ExtractTestLib();
        try
        {
            await using var svc = new SqliteFactory().CreateDatabaseService();
            await svc.ConnectAsync(InMemoryCs);
            var sqliteSvc = (SqliteService)svc;

            await sqliteSvc.LoadExtensionAsync(testLibPath);

            object? result = await svc.ExecuteScalarAsync("SELECT testlib_version()");
            Assert.That(result?.ToString(), Is.EqualTo("testlib-1.0"));
        }
        finally
        {
            TestExtensionFixture.Cleanup(testLibPath);
        }
    }

    [Test]
    public async Task LoadExtensionAsync_FileNotFound_ThrowsDatabaseExtensionException()
    {
        await using var svc = new SqliteFactory().CreateDatabaseService();
        await svc.ConnectAsync(InMemoryCs);
        var sqliteSvc = (SqliteService)svc;

        const string badPath = @"C:\nonexistent_xyz\fake_xyz.dll";
        var ex = Assert.ThrowsAsync<DatabaseExtensionException>(
            () => sqliteSvc.LoadExtensionAsync(badPath));
        Assert.That(ex!.Message, Does.Contain(badPath));
    }

    [Test]
    public async Task LoadExtensionAsync_NullPath_ThrowsArgumentNullException()
    {
        await using var svc = new SqliteFactory().CreateDatabaseService();
        await svc.ConnectAsync(InMemoryCs);
        var sqliteSvc = (SqliteService)svc;

        Assert.ThrowsAsync<ArgumentNullException>(
            () => sqliteSvc.LoadExtensionAsync(null!));
    }

    [Test]
    public void LoadExtensionAsync_NotConnected_ThrowsInvalidOperationException()
    {
        var svc = new SqliteFactory().CreateDatabaseService();
        var sqliteSvc = (SqliteService)svc;

        Assert.ThrowsAsync<InvalidOperationException>(
            () => sqliteSvc.LoadExtensionAsync("any"));
    }

    // ── EnableSqlExtensionLoadingAsync ────────────────────────────────────────

    [Test]
    public async Task EnableSqlExtensionLoadingAsync_True_AllowsSqlLevelLoad()
    {
        string testLibPath = TestExtensionFixture.ExtractTestLib();
        try
        {
            await using var svc = new SqliteFactory().CreateDatabaseService();
            await svc.ConnectAsync(InMemoryCs);
            var sqliteSvc = (SqliteService)svc;

            await sqliteSvc.EnableSqlExtensionLoadingAsync(true);

            // load_extension() SQL function should now work directly
            await svc.ExecuteScalarAsync($"SELECT load_extension('{testLibPath.Replace("\\", "\\\\")}')");
            object? result = await svc.ExecuteScalarAsync("SELECT testlib_version()");
            Assert.That(result?.ToString(), Is.EqualTo("testlib-1.0"));
        }
        finally
        {
            TestExtensionFixture.Cleanup(testLibPath);
        }
    }

    [Test]
    public async Task EnableSqlExtensionLoadingAsync_False_DisablesSqlLevelLoad()
    {
        await using var svc = new SqliteFactory().CreateDatabaseService();
        await svc.ConnectAsync(InMemoryCs);
        var sqliteSvc = (SqliteService)svc;

        await sqliteSvc.EnableSqlExtensionLoadingAsync(true);
        await sqliteSvc.EnableSqlExtensionLoadingAsync(false);

        var ex = Assert.ThrowsAsync<DatabaseQueryException>(
            () => svc.ExecuteScalarAsync("SELECT load_extension('anything')"));
        Assert.That(ex!.Message,
            Does.Contain("not authorized").IgnoreCase
                .Or.Contain("disabled").IgnoreCase);
    }

    [Test]
    public void EnableSqlExtensionLoadingAsync_NotConnected_ThrowsInvalidOperationException()
    {
        var svc = new SqliteFactory().CreateDatabaseService();
        var sqliteSvc = (SqliteService)svc;

        Assert.ThrowsAsync<InvalidOperationException>(
            () => sqliteSvc.EnableSqlExtensionLoadingAsync(true));
    }
}
