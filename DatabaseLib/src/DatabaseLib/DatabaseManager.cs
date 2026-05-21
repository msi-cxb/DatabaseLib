using System.Data;

namespace DatabaseLib;

/// <summary>
/// Convenience wrapper around <see cref="IDatabaseService"/>.
/// Creates and holds a service instance from the provided factory, proxying all calls.
/// Disposes the underlying service (rolling back any active transaction and closing the connection)
/// when disposed via <see cref="DisposeAsync"/>.
/// </summary>
public sealed class DatabaseManager : IAsyncDisposable
{
    private readonly IDatabaseService _service;

    /// <summary>
    /// Initializes a new <see cref="DatabaseManager"/> using the given factory.
    /// </summary>
    /// <param name="factory">The factory to create the underlying service.</param>
    public DatabaseManager(IDatabaseFactory factory)
    {
        _service = factory.CreateDatabaseService();
    }

    /// <summary>Returns the database type identifier (e.g., "SQLite", "PostgreSQL", "DuckDB").</summary>
    public string DatabaseType => _service.DatabaseType;

    /// <summary>Opens a connection to the database.</summary>
    /// <param name="connectionString">Backend-specific ADO.NET connection string.</param>
    /// <exception cref="DatabaseConnectionException">Thrown if the connection cannot be established.</exception>
    public Task ConnectAsync(string connectionString) =>
        _service.ConnectAsync(connectionString);

    /// <summary>Returns true if the connection is currently open.</summary>
    public bool IsOpen() => _service.IsOpen();

    /// <summary>Closes the connection and releases resources.</summary>
    public Task CloseAsync() => _service.CloseAsync();

    /// <summary>Executes a parameterized query and returns results as a DataTable.</summary>
    /// <param name="sql">Parameterized SQL string using @name placeholders.</param>
    /// <param name="parameters">Optional named parameters.</param>
    /// <exception cref="DatabaseQueryException">Thrown on SQL execution error.</exception>
    public Task<DataTable> ExecuteQueryAsync(string sql, Dictionary<string, object?>? parameters = null) =>
        _service.ExecuteQueryAsync(sql, parameters);

    /// <summary>Executes a parameterized INSERT, UPDATE, or DELETE statement.</summary>
    /// <param name="sql">Parameterized SQL string using @name placeholders.</param>
    /// <param name="parameters">Optional named parameters.</param>
    /// <returns>Number of rows affected.</returns>
    /// <exception cref="DatabaseQueryException">Thrown on SQL execution error.</exception>
    public Task<int> ExecuteNonQueryAsync(string sql, Dictionary<string, object?>? parameters = null) =>
        _service.ExecuteNonQueryAsync(sql, parameters);

    /// <summary>Executes a query and returns the first column of the first row, or null.</summary>
    /// <param name="sql">Parameterized SQL string using @name placeholders.</param>
    /// <param name="parameters">Optional named parameters.</param>
    /// <exception cref="DatabaseQueryException">Thrown on SQL execution error.</exception>
    public Task<object?> ExecuteScalarAsync(string sql, Dictionary<string, object?>? parameters = null) =>
        _service.ExecuteScalarAsync(sql, parameters);

    /// <summary>Reads an entire database table and returns it as a DataTable.</summary>
    /// <param name="tableName">Name of the table to read.</param>
    /// <exception cref="DatabaseQueryException">Thrown if the table does not exist.</exception>
    public Task<DataTable> ReadTableAsync(string tableName) =>
        _service.ReadTableAsync(tableName);

    /// <summary>Writes pending DataTable changes back to the database.</summary>
    /// <param name="table">DataTable with pending changes (must have TableName set).</param>
    /// <exception cref="DatabaseWriteException">Thrown if any write operation fails.</exception>
    public Task WriteTableAsync(DataTable table) =>
        _service.WriteTableAsync(table);

    /// <summary>Begins a database transaction. Only one may be active at a time.</summary>
    /// <exception cref="InvalidOperationException">Thrown if a transaction is already active.</exception>
    public Task BeginTransactionAsync() => _service.BeginTransactionAsync();

    /// <summary>Commits the active transaction.</summary>
    /// <exception cref="InvalidOperationException">Thrown if no transaction is active.</exception>
    public Task CommitAsync() => _service.CommitAsync();

    /// <summary>Rolls back the active transaction. Silently succeeds if no transaction is active.</summary>
    public Task RollbackAsync() => _service.RollbackAsync();

    /// <summary>
    /// Disposes the underlying service (rolls back any active transaction and closes the connection).
    /// </summary>
    public ValueTask DisposeAsync() => _service.DisposeAsync();
}
