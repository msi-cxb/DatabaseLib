using System.Data;

namespace DatabaseLib;

/// <summary>
/// Provides async database access returning DataTable/DataSet results.
/// One instance per connection. Not thread-safe — concurrent callers must each
/// create their own instance via <see cref="IDatabaseFactory"/>.
/// </summary>
public interface IDatabaseService : IAsyncDisposable
{
    /// <summary>
    /// Returns the database type identifier (e.g., "SQLite", "PostgreSQL", "DuckDB").
    /// </summary>
    string DatabaseType { get; }

    /// <summary>
    /// Opens a connection to the database using the provided connection string.
    /// </summary>
    /// <param name="connectionString">Backend-specific ADO.NET connection string.</param>
    /// <exception cref="DatabaseConnectionException">Thrown if the connection cannot be established.</exception>
    Task ConnectAsync(string connectionString);

    /// <summary>Returns true if the connection is currently open.</summary>
    bool IsOpen();

    /// <summary>Closes the connection and releases resources.</summary>
    Task CloseAsync();

    /// <summary>
    /// Executes a parameterized SQL query and returns results as a DataTable.
    /// Returns an empty DataTable (with column schema) if no rows match.
    /// </summary>
    /// <param name="sql">Parameterized SQL string using @name placeholders.</param>
    /// <param name="parameters">Optional named parameters. Values may be null (mapped to DBNull).</param>
    /// <returns>DataTable with column names and types matching the query result schema.</returns>
    /// <exception cref="DatabaseQueryException">Thrown on SQL execution error.</exception>
    Task<DataTable> ExecuteQueryAsync(string sql, Dictionary<string, object?>? parameters = null);

    /// <summary>
    /// Executes a parameterized INSERT, UPDATE, or DELETE statement.
    /// </summary>
    /// <param name="sql">Parameterized SQL string using @name placeholders.</param>
    /// <param name="parameters">Optional named parameters. Values may be null (mapped to DBNull).</param>
    /// <returns>Number of rows affected.</returns>
    /// <exception cref="DatabaseQueryException">Thrown on SQL execution error.</exception>
    Task<int> ExecuteNonQueryAsync(string sql, Dictionary<string, object?>? parameters = null);

    /// <summary>
    /// Executes a query and returns the value of the first column of the first row.
    /// Returns null if no rows are returned.
    /// </summary>
    /// <param name="sql">Parameterized SQL string using @name placeholders.</param>
    /// <param name="parameters">Optional named parameters. Values may be null (mapped to DBNull).</param>
    /// <exception cref="DatabaseQueryException">Thrown on SQL execution error.</exception>
    Task<object?> ExecuteScalarAsync(string sql, Dictionary<string, object?>? parameters = null);

    /// <summary>
    /// Reads an entire database table and returns it as a DataTable.
    /// The returned DataTable's TableName property is set to <paramref name="tableName"/>.
    /// </summary>
    /// <param name="tableName">Name of the table to read.</param>
    /// <exception cref="DatabaseQueryException">Thrown if the table does not exist or cannot be read.</exception>
    Task<DataTable> ReadTableAsync(string tableName);

    /// <summary>
    /// Writes pending changes in <paramref name="table"/> back to the database.
    /// The DataTable must have been obtained from <see cref="ReadTableAsync"/> or have
    /// its TableName set to an existing table name.
    /// Inserts, updates, and deletes from <see cref="DataTable.GetChanges()"/> are applied.
    /// </summary>
    /// <param name="table">DataTable with pending changes to write back.</param>
    /// <exception cref="DatabaseWriteException">Thrown if any write operation fails.</exception>
    Task WriteTableAsync(DataTable table);

    /// <summary>
    /// Begins a database transaction. Only one transaction may be active at a time.
    /// Use <see cref="CommitAsync"/> or <see cref="RollbackAsync"/> to complete it.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown if a transaction is already active.</exception>
    Task BeginTransactionAsync();

    /// <summary>Commits the active transaction.</summary>
    /// <exception cref="InvalidOperationException">Thrown if no transaction is active.</exception>
    Task CommitAsync();

    /// <summary>
    /// Rolls back the active transaction.
    /// Silently succeeds if no transaction is active.
    /// </summary>
    Task RollbackAsync();
}
