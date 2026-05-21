using System.Data;
using NUnit.Framework;

namespace DatabaseLib.Tests.Contracts;

/// <summary>
/// Abstract base class for contract tests that every <see cref="IDatabaseService"/> implementation must satisfy.
/// Subclass this once per factory (one per backend) and implement <see cref="CreateFactory"/>.
/// </summary>
[TestFixture]
public abstract class IDatabaseServiceContractTests
{
    /// <summary>Returns the factory under test. Called once per test.</summary>
    protected abstract IDatabaseFactory CreateFactory();

    /// <summary>
    /// Returns a connection string that is guaranteed to fail (bad path / unreachable host).
    /// </summary>
    protected abstract string BadConnectionString { get; }

    /// <summary>
    /// Returns a valid connection string for the backend under test.
    /// </summary>
    protected abstract string ValidConnectionString { get; }

    // ── Compile-time contract ────────────────────────────────────────────────

    [Test]
    public void IDatabaseService_HasRequiredMethods()
    {
        // Verifies that the interface contract compiles correctly by referencing all methods.
        // If any method is missing from IDatabaseService, this test will fail to compile.
        IDatabaseService? svc = null;

        // All method references — compile-time check only
        _ = (Func<string, Task>)(cs => svc!.ConnectAsync(cs));
        _ = (Func<bool>)(() => svc!.IsOpen());
        _ = (Func<Task>)(() => svc!.CloseAsync());
        _ = (Func<string, Dictionary<string, object?>?, Task<DataTable>>)((sql, p) => svc!.ExecuteQueryAsync(sql, p));
        _ = (Func<string, Dictionary<string, object?>?, Task<int>>)((sql, p) => svc!.ExecuteNonQueryAsync(sql, p));
        _ = (Func<string, Dictionary<string, object?>?, Task<object?>>)((sql, p) => svc!.ExecuteScalarAsync(sql, p));
        _ = (Func<string, Task<DataTable>>)(t => svc!.ReadTableAsync(t));
        _ = (Func<DataTable, Task>)(dt => svc!.WriteTableAsync(dt));
        _ = (Func<Task>)(() => svc!.BeginTransactionAsync());
        _ = (Func<Task>)(() => svc!.CommitAsync());
        _ = (Func<Task>)(() => svc!.RollbackAsync());

        Assert.Pass("All IDatabaseService methods are present on the interface.");
    }

    [Test]
    public void IDatabaseFactory_CreateDatabaseService_ReturnsNewInstance()
    {
        var factory = CreateFactory();
        var svc1 = factory.CreateDatabaseService();
        var svc2 = factory.CreateDatabaseService();
        Assert.That(svc1, Is.Not.SameAs(svc2), "Factory must return a new instance on each call.");
    }

    // ── Connection contract ──────────────────────────────────────────────────

    [Test]
    public async Task ConnectAsync_BadConnectionString_ThrowsDatabaseConnectionException()
    {
        await using var svc = CreateFactory().CreateDatabaseService();
        Assert.ThrowsAsync<DatabaseConnectionException>(
            () => svc.ConnectAsync(BadConnectionString),
            "ConnectAsync with a bad connection string must throw DatabaseConnectionException.");
    }

    [Test]
    public void IsOpen_BeforeConnect_ReturnsFalse()
    {
        var svc = CreateFactory().CreateDatabaseService();
        Assert.That(svc.IsOpen(), Is.False, "IsOpen must return false before ConnectAsync is called.");
    }

    // ── Pre-connect guard contract ───────────────────────────────────────────

    [Test]
    public void ExecuteQueryAsync_BeforeConnect_ThrowsInvalidOperationException()
    {
        var svc = CreateFactory().CreateDatabaseService();
        Assert.ThrowsAsync<InvalidOperationException>(
            () => svc.ExecuteQueryAsync("SELECT 1"),
            "ExecuteQueryAsync before ConnectAsync must throw InvalidOperationException.");
    }

    [Test]
    public void ExecuteNonQueryAsync_BeforeConnect_ThrowsInvalidOperationException()
    {
        var svc = CreateFactory().CreateDatabaseService();
        Assert.ThrowsAsync<InvalidOperationException>(
            () => svc.ExecuteNonQueryAsync("SELECT 1"),
            "ExecuteNonQueryAsync before ConnectAsync must throw InvalidOperationException.");
    }

    [Test]
    public void ExecuteScalarAsync_BeforeConnect_ThrowsInvalidOperationException()
    {
        var svc = CreateFactory().CreateDatabaseService();
        Assert.ThrowsAsync<InvalidOperationException>(
            () => svc.ExecuteScalarAsync("SELECT 1"),
            "ExecuteScalarAsync before ConnectAsync must throw InvalidOperationException.");
    }

    // ── Transaction contract ─────────────────────────────────────────────────

    [Test]
    public async Task BeginTransactionAsync_WhenAlreadyInTransaction_ThrowsInvalidOperationException()
    {
        await using var svc = CreateFactory().CreateDatabaseService();
        await svc.ConnectAsync(ValidConnectionString);
        await svc.BeginTransactionAsync();

        Assert.ThrowsAsync<InvalidOperationException>(
            () => svc.BeginTransactionAsync(),
            "BeginTransactionAsync while a transaction is active must throw InvalidOperationException.");
    }

    [Test]
    public async Task DatabaseType_ReturnsNonEmptyString()
    {
        await using var svc = CreateFactory().CreateDatabaseService();
        Assert.That(svc.DatabaseType, Is.Not.Null.And.Not.Empty, "DatabaseType must return a non-empty identifier.");
    }
}
