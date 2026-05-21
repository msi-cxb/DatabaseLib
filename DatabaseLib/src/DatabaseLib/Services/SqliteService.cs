using System.Data;
using System.Data.SQLite;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using DatabaseLib.Internal;
using DatabaseLib.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DatabaseLib;

/// <summary>
/// SQLite3 database service using the native System.Data.SQLite driver.
/// One instance per connection. Not thread-safe.
/// </summary>
public sealed class SqliteService : IDatabaseService
{
    private readonly ILogger _logger;
    private SQLiteConnection? _connection;
    private SQLiteTransaction? _transaction;

    internal SqliteService(ILogger? logger = null)
    {
        _logger = logger ?? NullLogger.Instance;
    }

    /// <inheritdoc/>
    public string DatabaseType => "SQLite";

    /// <inheritdoc/>
    public async Task ConnectAsync(string connectionString)
    {
        try
        {
            _connection = new SQLiteConnection(connectionString);
            await Task.Run(() => _connection.Open()).ConfigureAwait(false);
            _logger.ConnectionOpened(DatabaseType, CredentialRedactor.Redact(connectionString));
        }
        catch (Exception ex)
        {
            _logger.ConnectionFailed(DatabaseType, CredentialRedactor.Redact(connectionString), ex);
            _connection = null;
            throw new DatabaseConnectionException(
                DatabaseType,
                $"[{DatabaseType}] -> Failed to open connection -> Verify the connection string and that the path is accessible. ({ex.Message})",
                ex);
        }
    }

    /// <inheritdoc/>
    public bool IsOpen() =>
        _connection?.State == ConnectionState.Open;

    /// <inheritdoc/>
    public async Task CloseAsync()
    {
        if (_connection is not null)
        {
            await Task.Run(() => _connection.Close()).ConfigureAwait(false);
            _logger.ConnectionClosed(DatabaseType);
        }
    }

    /// <inheritdoc/>
    public async Task<DataTable> ExecuteQueryAsync(string sql, Dictionary<string, object?>? parameters = null)
    {
        GuardConnected();
        long ts = Stopwatch.GetTimestamp();
        try
        {
            var dt = await Task.Run(() =>
            {
                using var cmd = BuildCommand(sql, parameters);
                using var reader = cmd.ExecuteReader();
                var result = new DataTable();
                result.Load(reader);
                return result;
            }).ConfigureAwait(false);
            _logger.QueryExecuted(DatabaseType, sql, dt.Rows.Count,
                Stopwatch.GetElapsedTime(ts).TotalMilliseconds, parameters?.Count ?? 0);
            return dt;
        }
        catch (DatabaseLibException) { throw; }
        catch (Exception ex)
        {
            _logger.QueryFailed(DatabaseType, sql, parameters?.Count ?? 0, ex);
            throw new DatabaseQueryException(
                DatabaseType,
                $"[{DatabaseType}] -> Query failed -> Check the SQL syntax and parameter names. ({ex.Message})",
                ex);
        }
    }

    /// <inheritdoc/>
    public async Task<int> ExecuteNonQueryAsync(string sql, Dictionary<string, object?>? parameters = null)
    {
        GuardConnected();
        long ts = Stopwatch.GetTimestamp();
        try
        {
            int rows = await Task.Run(() =>
            {
                using var cmd = BuildCommand(sql, parameters);
                return cmd.ExecuteNonQuery();
            }).ConfigureAwait(false);
            _logger.NonQueryExecuted(DatabaseType, sql, rows, Stopwatch.GetElapsedTime(ts).TotalMilliseconds);
            return rows;
        }
        catch (DatabaseLibException) { throw; }
        catch (Exception ex)
        {
            _logger.NonQueryFailed(DatabaseType, sql, ex);
            throw new DatabaseQueryException(
                DatabaseType,
                $"[{DatabaseType}] -> Non-query failed -> Check the SQL syntax and parameter names. ({ex.Message})",
                ex);
        }
    }

    /// <inheritdoc/>
    public async Task<object?> ExecuteScalarAsync(string sql, Dictionary<string, object?>? parameters = null)
    {
        GuardConnected();
        long ts = Stopwatch.GetTimestamp();
        try
        {
            object? value = await Task.Run(() =>
            {
                using var cmd = BuildCommand(sql, parameters);
                var result = cmd.ExecuteScalar();
                return result == DBNull.Value ? null : result;
            }).ConfigureAwait(false);
            _logger.ScalarExecuted(DatabaseType, sql, Stopwatch.GetElapsedTime(ts).TotalMilliseconds);
            return value;
        }
        catch (DatabaseLibException) { throw; }
        catch (Exception ex)
        {
            _logger.ScalarFailed(DatabaseType, sql, ex);
            throw new DatabaseQueryException(
                DatabaseType,
                $"[{DatabaseType}] -> Scalar query failed -> Check the SQL syntax and parameter names. ({ex.Message})",
                ex);
        }
    }

    /// <inheritdoc/>
    public async Task<DataTable> ReadTableAsync(string tableName)
    {
        GuardConnected();
        long ts = Stopwatch.GetTimestamp();
        try
        {
            var dt = await Task.Run(() =>
            {
                using var cmd = BuildCommand($"SELECT * FROM {tableName}", null);
                using var reader = cmd.ExecuteReader();
                var result = new DataTable(tableName);
                result.Load(reader);
                return result;
            }).ConfigureAwait(false);
            _logger.TableRead(DatabaseType, tableName, dt.Rows.Count,
                Stopwatch.GetElapsedTime(ts).TotalMilliseconds);
            return dt;
        }
        catch (DatabaseLibException) { throw; }
        catch (Exception ex)
        {
            _logger.TableReadFailed(DatabaseType, tableName, ex);
            throw new DatabaseQueryException(
                DatabaseType,
                $"[{DatabaseType}] -> Failed to read table '{tableName}' -> Confirm the table exists in the database. ({ex.Message})",
                ex);
        }
    }

    /// <inheritdoc/>
    public async Task WriteTableAsync(DataTable table)
    {
        GuardConnected();
        long ts = Stopwatch.GetTimestamp();
        try
        {
            await Task.Run(() =>
            {
                using var adapter = new SQLiteDataAdapter($"SELECT * FROM {table.TableName}", _connection);
                using var builder = new SQLiteCommandBuilder(adapter);

                // If no external transaction is active, wrap in a local one.
                // Without this, SQLiteDataAdapter auto-commits after every row (one fsync per INSERT).
                if (_transaction is not null)
                {
                    adapter.SelectCommand!.Transaction = _transaction;
                    adapter.Update(table);
                    table.AcceptChanges();
                }
                else
                {
                    using var tx = _connection!.BeginTransaction();
                    adapter.SelectCommand!.Transaction = tx;
                    adapter.Update(table);
                    tx.Commit();
                    table.AcceptChanges();
                }
            }).ConfigureAwait(false);
            _logger.TableWritten(DatabaseType, table.TableName, Stopwatch.GetElapsedTime(ts).TotalMilliseconds);
        }
        catch (DatabaseLibException) { throw; }
        catch (Exception ex)
        {
            _logger.TableWriteFailed(DatabaseType, table.TableName, ex);
            throw new DatabaseWriteException(
                DatabaseType,
                $"[{DatabaseType}] -> Failed to write table '{table.TableName}' -> Ensure the table exists and the DataTable schema matches. ({ex.Message})",
                ex);
        }
    }

    /// <inheritdoc/>
    public async Task BeginTransactionAsync()
    {
        GuardConnected();
        if (_transaction is not null)
            throw new InvalidOperationException($"[{DatabaseType}] A transaction is already active. Call CommitAsync or RollbackAsync first.");

        _transaction = await Task.Run(() =>
            _connection!.BeginTransaction()).ConfigureAwait(false);
        _logger.TransactionStarted(DatabaseType);
    }

    /// <inheritdoc/>
    public async Task CommitAsync()
    {
        if (_transaction is null)
            throw new InvalidOperationException($"[{DatabaseType}] No active transaction to commit.");

        await Task.Run(() => _transaction.Commit()).ConfigureAwait(false);
        _transaction = null;
        _logger.TransactionCommitted(DatabaseType);
    }

    /// <inheritdoc/>
    public async Task RollbackAsync()
    {
        if (_transaction is null) return;

        await Task.Run(() => _transaction.Rollback()).ConfigureAwait(false);
        _transaction = null;
        _logger.TransactionRolledBack(DatabaseType);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_transaction is not null)
            _logger.TransactionRolledBackOnDispose(DatabaseType);
        await RollbackAsync().ConfigureAwait(false);
        await CloseAsync().ConfigureAwait(false);
        _connection?.Dispose();
        _connection = null;
        _logger.ConnectionDisposed(DatabaseType);
    }

    /// <summary>
    /// Enables SQLite extension loading on the active connection and loads the extension at
    /// <paramref name="extensionPath"/>. Safe to call multiple times; each call loads an
    /// independent extension and all previously loaded extensions remain active.
    /// </summary>
    /// <param name="extensionPath">
    /// Absolute or relative path to the extension binary. Omitting the platform file extension
    /// (e.g., <c>myext</c> instead of <c>myext.dll</c>) is supported; SQLite appends the
    /// platform default when no period appears in the filename portion of the path.
    /// </param>
    /// <remarks>
    /// Extensions are connection-scoped and do not survive
    /// <see cref="CloseAsync"/>/<see cref="ConnectAsync"/> cycles.
    /// Extension loading is enabled only for the duration of the load call; the SQL-level
    /// <c>load_extension()</c> function is disabled immediately after to prevent untrusted
    /// SQL from loading arbitrary native code.
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="extensionPath"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Thrown if the connection is not open.</exception>
    /// <exception cref="DatabaseExtensionException">
    /// Thrown if the extension cannot be loaded (file not found, not a valid SQLite extension, etc.).
    /// </exception>
    /// <summary>
    /// Enables or disables the SQL-level <c>load_extension()</c> function for this connection.
    /// When enabled, SQL statements can call <c>load_extension('path')</c> directly.
    /// </summary>
    /// <remarks>
    /// By default DatabaseLib keeps the SQL-level function disabled between <see cref="LoadExtensionAsync"/>
    /// calls. Enabling it permanently accepts the security risk that any SQL executed on this
    /// connection can load arbitrary native code.
    /// </remarks>
    /// <param name="enable"><see langword="true"/> to enable; <see langword="false"/> to disable.</param>
    /// <exception cref="InvalidOperationException">Thrown if the connection is not open.</exception>
    public Task EnableSqlExtensionLoadingAsync(bool enable)
    {
        GuardConnected();
        sqlite3_enable_load_extension(GetNativeHandle(_connection!), enable ? 1 : 0);
        return Task.CompletedTask;
    }

    public async Task LoadExtensionAsync(string extensionPath)
    {
        ArgumentNullException.ThrowIfNull(extensionPath);
        GuardConnected();
        long ts = Stopwatch.GetTimestamp();
        try
        {
            await Task.Run(() =>
            {
                _connection!.EnableExtensions(true);
                try { _connection.LoadExtension(extensionPath); }
                finally { _connection.EnableExtensions(false); }
            }).ConfigureAwait(false);
            _logger.ExtensionLoaded(DatabaseType, extensionPath, Stopwatch.GetElapsedTime(ts).TotalMilliseconds);
        }
        catch (DatabaseLibException) { throw; }
        catch (Exception ex)
        {
            _logger.ExtensionLoadFailed(DatabaseType, extensionPath, ex);
            throw new DatabaseExtensionException(
                DatabaseType,
                $"[{DatabaseType}] -> Failed to load extension '{extensionPath}' -> Check the path and that the file is a valid SQLite extension. ({ex.Message})",
                ex);
        }
    }

    private void GuardConnected()
    {
        if (!IsOpen())
            throw new InvalidOperationException(
                $"[{DatabaseType}] Connection is not open. Call ConnectAsync before executing queries.");
    }

    private SQLiteCommand BuildCommand(string sql, Dictionary<string, object?>? parameters)
    {
        var cmd = _connection!.CreateCommand();
        cmd.CommandText = sql;
        if (_transaction is not null) cmd.Transaction = _transaction;
        if (parameters is not null)
        {
            foreach (var (key, value) in parameters)
                cmd.Parameters.AddWithValue(key, value ?? DBNull.Value);
        }
        return cmd;
    }

    // ── Native extension-loading helpers ─────────────────────────────────────

    [DllImport("e_sqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_enable_load_extension(IntPtr db, int onoff);

    // SQLiteConnection._sql (SQLite3) ._sql (SQLiteConnectionHandle : CriticalHandle) .handle (IntPtr)
    private static readonly FieldInfo s_sqlite3Field =
        typeof(SQLiteConnection).GetField("_sql", BindingFlags.NonPublic | BindingFlags.Instance)!;
    private static readonly FieldInfo s_handleField =
        typeof(CriticalHandle).GetField("handle", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static IntPtr GetNativeHandle(SQLiteConnection conn)
    {
        var sqlite3 = s_sqlite3Field.GetValue(conn)!;
        var critHandle = sqlite3.GetType()
            .GetField("_sql", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(sqlite3)!;
        return (IntPtr)s_handleField.GetValue(critHandle)!;
    }
}
